using System.Globalization;
using System.IO;
using System.Collections.ObjectModel;
using System.Windows.Media.Imaging;
using System.Drawing.Printing;
using System.Windows;
using Microsoft.Win32;
using PdfiumViewer.Core;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using MessageBox = System.Windows.MessageBox;
using PrintManager.Core.Printing;
using PrintManager.Documents.Pdf;
using PrintManager.Documents.Images;

namespace PrintManager.Desktop;

public partial class PrintJobPreparationWindow : Window
{
    private readonly PdfDocumentInspector _inspector = new();
    private readonly PrintPresetStore _presetStore = new();
    private readonly List<PrintPreset> _availablePresets = new();
    private PdfDocument? _previewDocument;
    private string? _documentPath;
    private int _pageCount;
    private readonly List<string> _temporaryPdfPaths = new();
    private System.Windows.Point _dragStartPoint;
    private readonly ImageDocumentInspector _imageInspector = new();
    private readonly ImagePdfConverter _imagePdfConverter = new();
    private readonly PdfDocumentEditor _pdfEditor = new();
    private readonly ObservableCollection<PreviewPageItem> _previewPages = new();
    private readonly ObservableCollection<PreviewPageItem> _visiblePages = new();
    private readonly ObservableCollection<PrintFileItem> _printFiles = new();
    private string? _reorderedPdfPath;

    public PrintJobPreparationWindow()
    {
        InitializeComponent();
        FilesList.ItemsSource = _printFiles;
        PreviewPagesList.ItemsSource = _visiblePages;
        LoadPrintPresets();
        Closed += (_, _) => { DisposePreviewDocument(); DeleteTemporaryPdf(); DeleteReorderedPdf(); };
    }

    private void PrintSetting_Changed(object sender, RoutedEventArgs e) => UpdatePrintEstimate();
    private void PrintSetting_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) => UpdatePrintEstimate();

    private void OpenTools_Click(object sender, RoutedEventArgs e)
    {
        var window = new ToolsWindow { Owner = this };
        window.ShowDialog();
    }

    private void LoadPrintPresets()
    {
        _availablePresets.Clear();
        _availablePresets.AddRange(new[]
        {
            new PrintPreset("کپی مدارک", new PrintLayoutOptions { PaperSize = PrintManager.Core.Printing.PaperSize.A4, ScaleMode = PageScaleMode.Fit, PagesPerSheet = PrintManager.Core.Printing.PagesPerSheet.One }),
            new PrintPreset("جزوه دانشجویی", new PrintLayoutOptions { PaperSize = PrintManager.Core.Printing.PaperSize.A4, ScaleMode = PageScaleMode.Fit, PagesPerSheet = PrintManager.Core.Printing.PagesPerSheet.Two }, true),
            new PrintPreset("عکس پرسنلی", new PrintLayoutOptions { PaperSize = PrintManager.Core.Printing.PaperSize.A4, ScaleMode = PageScaleMode.Fit, PagesPerSheet = PrintManager.Core.Printing.PagesPerSheet.Sixteen })
        });
        _availablePresets.AddRange(_presetStore.Load().Where(saved => !_availablePresets.Any(existing => string.Equals(existing.Name, saved.Name, StringComparison.OrdinalIgnoreCase))));
        PresetCombo.Items.Clear();
        foreach (var preset in _availablePresets) PresetCombo.Items.Add(preset.Name);
        if (PresetCombo.Items.Count > 0) PresetCombo.SelectedIndex = 0;
    }

    private void PresetCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PresetCombo.SelectedIndex < 0 || PresetCombo.SelectedIndex >= _availablePresets.Count) return;
        var preset = _availablePresets[PresetCombo.SelectedIndex];
        PaperCombo.SelectedIndex = preset.Layout.PaperSize switch
        {
            PrintManager.Core.Printing.PaperSize.A3 => 0,
            PrintManager.Core.Printing.PaperSize.A4 => 1,
            PrintManager.Core.Printing.PaperSize.A5 => 2,
            PrintManager.Core.Printing.PaperSize.Letter => 3,
            PrintManager.Core.Printing.PaperSize.Legal => 4,
            _ => 1
        };
        OrientationCombo.SelectedIndex = (int)preset.Layout.Orientation;
        ScaleCombo.SelectedIndex = (int)preset.Layout.ScaleMode;
        PagesPerSheetCombo.SelectedIndex = preset.Layout.PagesPerSheet switch
        {
            PrintManager.Core.Printing.PagesPerSheet.One => 0,
            PrintManager.Core.Printing.PagesPerSheet.Two => 1,
            PrintManager.Core.Printing.PagesPerSheet.Four => 2,
            PrintManager.Core.Printing.PagesPerSheet.Six => 3,
            PrintManager.Core.Printing.PagesPerSheet.Nine => 4,
            _ => 5
        };
        CopiesText.Text = preset.Layout.Copies.ToString(CultureInfo.InvariantCulture);
        TopMarginText.Text = preset.Layout.MarginTopMm.ToString(CultureInfo.InvariantCulture);
        RightMarginText.Text = preset.Layout.MarginRightMm.ToString(CultureInfo.InvariantCulture);
        BottomMarginText.Text = preset.Layout.MarginBottomMm.ToString(CultureInfo.InvariantCulture);
        LeftMarginText.Text = preset.Layout.MarginLeftMm.ToString(CultureInfo.InvariantCulture);
        ManualDuplexCheck.IsChecked = preset.Duplex;
        UpdateSelectedPagesInfo();
    }

    private void SavePreset_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var layout = BuildLayoutOptions();
            var name = PresetNameText.Text.Trim();
            if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("برای پروفایل نام وارد کنید.");
            var preset = new PrintPreset(name, layout, ManualDuplexCheck.IsChecked == true);
            _presetStore.Save(preset);
            LoadPrintPresets();
            PresetCombo.SelectedItem = name;
            StatusText.Text = $"پروفایل «{name}» ذخیره شد.";
        }
        catch (Exception ex) { MessageBox.Show(this, ex.Message, "ذخیره پروفایل", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private async void ChoosePdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "انتخاب فایل‌های قابل چاپ",
            Filter = "همه فایل‌های پشتیبانی‌شده|*.pdf;*.jpg;*.jpeg;*.png|اسناد PDF|*.pdf|تصاویر|*.jpg;*.jpeg;*.png",
            CheckFileExists = true,
            Multiselect = true
        };
        if (dialog.ShowDialog(this) != true) return;

        var selectedPaths = dialog.FileNames;
        try
        {
            IsEnabled = false;
            StatusText.Text = "در حال بررسی فایل‌ها و آماده‌سازی صف چاپ…";
            DisposePreviewDocument();
            DeleteTemporaryPdf();
            DeleteReorderedPdf();

            var temporaryDirectory = Path.Combine(Path.GetTempPath(), "PrintManager", "PrintJobs");
            Directory.CreateDirectory(temporaryDirectory);
            var pieces = new List<string>();
            var fileDetails = new List<(string Path, string Name, long Size, int PageCount, string Icon)>();
            var resolutionWarnings = new List<string>();
            var imageIndex = 0;

            foreach (var path in selectedPaths)
            {
                var extension = Path.GetExtension(path).ToLowerInvariant();
                if (extension == ".pdf")
                {
                    var document = await _inspector.InspectAsync(path);
                    pieces.Add(document.SourcePath);
                    fileDetails.Add((path, document.FileName, new FileInfo(path).Length, document.PageCount, "📄"));
                }
                else if (extension is ".jpg" or ".jpeg" or ".png")
                {
                    var image = await _imageInspector.InspectAsync(path, imageIndex++);
                    var fitScale = Math.Min(210d / image.WidthPixels, 297d / image.HeightPixels);
                    var effectiveDpi = 25.4d / fitScale;
                    if (effectiveDpi < 150) resolutionWarnings.Add($"{image.FileName}: حدود {effectiveDpi:N0} DPI");
                    var imagePdf = Path.Combine(temporaryDirectory, $"image-{Guid.NewGuid():N}.pdf");
                    _imagePdfConverter.ConvertToPdf([image], imagePdf);
                    _temporaryPdfPaths.Add(imagePdf);
                    pieces.Add(imagePdf);
                    fileDetails.Add((path, Path.GetFileName(path), new FileInfo(path).Length, 1,
                        extension == ".png" ? "🖼️" : "📷"));
                }
                else
                {
                    throw new NotSupportedException($"فرمت «{extension}» در این نسخه پشتیبانی نمی‌شود.");
                }
            }

            if (pieces.Count == 0)
                throw new InvalidOperationException("هیچ فایل معتبری برای چاپ انتخاب نشده است.");

            string pdfPath;
            if (pieces.Count == 1)
            {
                pdfPath = pieces[0];
            }
            else
            {
                pdfPath = Path.Combine(temporaryDirectory, $"print-job-{Guid.NewGuid():N}.pdf");
                _pdfEditor.Merge(pieces, pdfPath);
                _temporaryPdfPaths.Add(pdfPath);
            }

            var combined = await _inspector.InspectAsync(pdfPath);
            _documentPath = combined.SourcePath;
            _pageCount = combined.PageCount;
            _previewDocument = PdfDocument.Load(_documentPath);
            if (_previewDocument.PageCount != _pageCount)
                throw new InvalidDataException("تعداد صفحات سند پس از بازخوانی با مشخصات اولیه یکسان نیست.");
            _previewPages.Clear();
            _visiblePages.Clear();
            _printFiles.Clear();
            var combinedPageNumber = 1;
            foreach (var detail in fileDetails)
            {
                var file = new PrintFileItem(detail.Path, detail.Name, detail.Size, detail.PageCount, detail.Icon);
                for (var localPage = 1; localPage <= detail.PageCount; localPage++)
                {
                    var page = new PreviewPageItem(combinedPageNumber++, localPage, file);
                    file.Pages.Add(page);
                    _previewPages.Add(page);
                }
                _printFiles.Add(file);
            }

            FilesList.SelectedIndex = 0;
            PageSelectionText.Text = string.Empty;
            DocumentInfo.Text = $"مجموع فایل‌ها: {_printFiles.Count:N0}  |  مجموع صفحات: {_pageCount:N0}" +
                (resolutionWarnings.Count == 0 ? "" : "\nهشدار کیفیت پایین: " + string.Join("، ", resolutionWarnings));
            StatusText.Text = "فایل‌ها وارد صف شدند. ترتیب صفحات را بررسی کنید و سپس مستقیماً چاپ بگیرید.";
            UpdateSelectedPagesInfo();
            UpdatePrintEstimate();
        }
        catch (Exception ex)
        {
            DisposePreviewDocument();
            _documentPath = null;
            _pageCount = 0;
            _previewPages.Clear();
            _visiblePages.Clear();
            _printFiles.Clear();
            FilesList.Items.Refresh();
            PreviewPagesList.Items.Refresh();
            PagePreviewImage.Source = null;
            DeleteTemporaryPdf();
            DeleteReorderedPdf();
            PageSelectionText.Text = string.Empty;
            DocumentInfo.Text = string.Empty;
            StatusText.Text = "ورود فایل‌ها ناموفق بود.";
            MessageBox.Show(this, ex.Message, "خطا در ورود فایل", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsEnabled = true;
        }
    }


    private void PreviewPagesList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PreviewPagesList.SelectedItem is not PreviewPageItem page || string.IsNullOrWhiteSpace(_documentPath)) return;
        PageOrderText.Text = (PreviewPagesList.SelectedIndex + 1).ToString(CultureInfo.InvariantCulture);
        try
        {
            var pdf = _previewDocument ?? throw new InvalidOperationException("سند برای پیش‌نمایش باز نیست.");
            var size = pdf.PageSizes[page.SourcePageNumber - 1];
            const int maxWidth = 900;
            const int maxHeight = 650;
            var scale = Math.Min((double)maxWidth / size.Width, (double)maxHeight / size.Height);
            var width = Math.Max(1, (int)Math.Round(size.Width * scale));
            var height = Math.Max(1, (int)Math.Round(size.Height * scale));
            using var rendered = pdf.Render(page.SourcePageNumber - 1, width, height, 96f, 96f, false);
            using var stream = new MemoryStream();
            rendered.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            PagePreviewImage.Source = bitmap;
            PreviewPageLabel.Text = $"{page.File.FileName} | صفحه {page.FilePageNumber}";
        }
        catch (Exception ex)
        {
            PagePreviewImage.Source = null;
            PreviewPageLabel.Text = $"پیش‌نمایش در دسترس نیست: {ex.Message}";
        }
    }


    private void PreviewPrintLayout_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var request = BuildRequest();
            request.Validate();
            if (ManualDuplexCheck.IsChecked == true && request.Layout.PagesPerSheet != PrintManager.Core.Printing.PagesPerSheet.One)
                throw new NotSupportedException("پیش‌نمایش چاپ دوروی دستی فقط با ۱ صفحه در هر برگ پشتیبانی می‌شود.");

            var selectedPath = CreateSelectedPdf(request.SelectedPages!);
            using var pdf = PdfDocument.Load(selectedPath);
            if (pdf.PageCount == 0) throw new InvalidOperationException("سند انتخاب‌شده صفحه‌ای برای پیش‌نمایش ندارد.");
            var firstPageSize = pdf.PageSizes[0];
            var sheetLayout = PrintSheetLayoutCalculator.Calculate(request.Layout, firstPageSize.Width, firstPageSize.Height);
            const int previewWidth = 840;
            const int outerPadding = 24;
            var pixelsPerMm = (double)previewWidth / sheetLayout.PaperWidthMm;
            var previewHeight = Math.Max(1, (int)Math.Round(sheetLayout.PaperHeightMm * pixelsPerMm));
            var marginLeft = request.Layout.MarginLeftMm * pixelsPerMm;
            var marginRight = request.Layout.MarginRightMm * pixelsPerMm;
            var marginTop = request.Layout.MarginTopMm * pixelsPerMm;
            var marginBottom = request.Layout.MarginBottomMm * pixelsPerMm;
            var contentWidth = previewWidth - marginLeft - marginRight;
            var contentHeight = previewHeight - marginTop - marginBottom;
            var perSheet = (int)request.Layout.PagesPerSheet;
            using var sheet = new System.Drawing.Bitmap(previewWidth + outerPadding * 2, previewHeight + outerPadding * 2);
            using (var graphics = System.Drawing.Graphics.FromImage(sheet))
            {
                graphics.Clear(System.Drawing.Color.FromArgb(232, 237, 244));
                var pageRect = new System.Drawing.Rectangle(outerPadding, outerPadding, previewWidth, previewHeight);
                graphics.FillRectangle(System.Drawing.Brushes.White, pageRect);
                graphics.DrawRectangle(System.Drawing.Pens.Gray, pageRect);
                var contentRect = new System.Drawing.RectangleF(
                    outerPadding + (float)marginLeft,
                    outerPadding + (float)marginTop,
                    (float)contentWidth,
                    (float)contentHeight);
                using var marginPen = new System.Drawing.Pen(System.Drawing.Color.DarkOrange, 2) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
                graphics.DrawRectangle(marginPen, contentRect.X, contentRect.Y, contentRect.Width, contentRect.Height);

                for (var slot = 0; slot < perSheet && slot < pdf.PageCount; slot++)
                {
                    var sourceSize = pdf.PageSizes[slot];
                    var pageLayout = PrintSheetLayoutCalculator.Calculate(request.Layout, sourceSize.Width, sourceSize.Height);
                    var cellLayout = pageLayout.Cells[slot];
                    var cell = new System.Drawing.RectangleF(
                        contentRect.Left + (float)(cellLayout.LeftMm - sheetLayout.ContentLeftMm) * (float)pixelsPerMm,
                        contentRect.Top + (float)(cellLayout.TopMm - sheetLayout.ContentTopMm) * (float)pixelsPerMm,
                        (float)cellLayout.WidthMm * (float)pixelsPerMm,
                        (float)cellLayout.HeightMm * (float)pixelsPerMm);
                    var drawWidth = cellLayout.RenderedWidthMm * pixelsPerMm;
                    var drawHeight = cellLayout.RenderedHeightMm * pixelsPerMm;
                    var drawScale = drawWidth / sourceSize.Width;
                    var renderWidth = Math.Clamp((int)Math.Ceiling(sourceSize.Width * drawScale), 1, 4000);
                    var renderHeight = Math.Clamp((int)Math.Ceiling(sourceSize.Height * drawScale), 1, 4000);
                    using var pageImage = pdf.Render(slot, renderWidth, renderHeight, 96f, 96f, false);
                    var destination = new System.Drawing.RectangleF(
                        cell.Left + (cell.Width - (float)drawWidth) / 2,
                        cell.Top + (cell.Height - (float)drawHeight) / 2,
                        (float)drawWidth,
                        (float)drawHeight);
                    graphics.DrawImage(pageImage, destination);
                    graphics.DrawRectangle(System.Drawing.Pens.LightGray, destination.X, destination.Y, destination.Width, destination.Height);
                }
            }

            using var stream = new MemoryStream();
            sheet.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            stream.Position = 0;
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = stream;
            bitmap.EndInit();
            bitmap.Freeze();
            PagePreviewImage.Source = bitmap;
            var shown = Math.Min(perSheet, pdf.PageCount);
            PreviewPageLabel.Text = $"پیش‌نمایش برگ اول | {shown} صفحه از {pdf.PageCount} صفحه | خط‌چین نارنجی: محدوده حاشیه‌ها";
            StatusText.Text = "پیش‌نمایش چیدمان برگ اول آماده شد. محدوده غیرقابل‌چاپ فیزیکی چاپگر در این پیش‌نمایش لحاظ نشده است.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "ساخت پیش‌نمایش چیدمان چاپ ناموفق بود.";
            MessageBox.Show(this, ex.Message, "خطا در پیش‌نمایش چاپ", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void MovePreviewPageUp_Click(object sender, RoutedEventArgs e) => MovePreviewPage(-1);
    private void MovePreviewPageDown_Click(object sender, RoutedEventArgs e) => MovePreviewPage(1);

    private void MovePreviewPage(int offset)
    {
        var index = PreviewPagesList.SelectedIndex;
        var target = index + offset;
        if (index < 0 || target < 0 || target >= _visiblePages.Count) return;
        var selected = _visiblePages[index];
        var globalIndex = _previewPages.IndexOf(selected);
        var globalTarget = _previewPages.IndexOf(_visiblePages[target]);
        if (globalIndex < 0 || globalTarget < 0) return;
        _previewPages.Move(globalIndex, globalTarget);
        RefreshPageOrderLabels();
        PreviewPagesList.SelectedItem = selected;
        StatusText.Text = "ترتیب چاپ تغییر کرد؛ این ترتیب هنگام ارسال به چاپگر اعمال می‌شود.";
    }

    private void ApplyPageOrder_Click(object sender, RoutedEventArgs e)
    {
        if (PreviewPagesList.SelectedItem is not PreviewPageItem selected) return;
        if (!int.TryParse(PageOrderText.Text, NumberStyles.None, CultureInfo.InvariantCulture, out var requested) ||
            requested < 1 || requested > _visiblePages.Count)
        {
            MessageBox.Show(this, $"شماره ترتیب باید بین ۱ و {_visiblePages.Count} باشد.", "شماره ترتیب نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }
        var target = _visiblePages[requested - 1];
        _previewPages.Move(_previewPages.IndexOf(selected), _previewPages.IndexOf(target));
        RefreshPageOrderLabels();
        PreviewPagesList.SelectedItem = selected;
        StatusText.Text = $"صفحه به جایگاه {requested} منتقل شد.";
    }

    private void RefreshPageOrderLabels()
    {
        for (var index = 0; index < _previewPages.Count; index++)
            _previewPages[index].OrderNumber = index + 1;
        _visiblePages.Clear();
        if (FilesList.SelectedItem is PrintFileItem selectedFile)
            foreach (var page in _previewPages.Where(page => ReferenceEquals(page.File, selectedFile)))
                _visiblePages.Add(page);
        PreviewPagesList.Items.Refresh();
        UpdateSelectedPagesInfo();
    }

    private void PreviewPagesList_PreviewMouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e) =>
        _dragStartPoint = e.GetPosition(PreviewPagesList);

    private void PreviewPagesList_PreviewMouseMove(object sender, System.Windows.Input.MouseEventArgs e)
    {
        if (e.LeftButton != System.Windows.Input.MouseButtonState.Pressed) return;
        var position = e.GetPosition(PreviewPagesList);
        var delta = position - _dragStartPoint;
        if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance &&
            Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
        if (PreviewPagesList.SelectedItem is PreviewPageItem item)
            System.Windows.DragDrop.DoDragDrop(PreviewPagesList, item, System.Windows.DragDropEffects.Move);
    }

    private void PreviewPagesList_DragOver(object sender, System.Windows.DragEventArgs e)
    {
        e.Effects = e.Data.GetDataPresent(typeof(PreviewPageItem))
            ? System.Windows.DragDropEffects.Move
            : System.Windows.DragDropEffects.None;
        e.Handled = true;
    }

    private void PreviewPagesList_Drop(object sender, System.Windows.DragEventArgs e)
    {
        if (!e.Data.GetDataPresent(typeof(PreviewPageItem)) ||
            e.Data.GetData(typeof(PreviewPageItem)) is not PreviewPageItem dragged) return;
        var target = e.OriginalSource as System.Windows.DependencyObject;
        while (target is not null && target is not System.Windows.Controls.ListBoxItem)
            target = System.Windows.Media.VisualTreeHelper.GetParent(target);
        var targetIndex = target is System.Windows.Controls.ListBoxItem listItem
            ? PreviewPagesList.ItemContainerGenerator.IndexFromContainer(listItem)
            : _visiblePages.Count - 1;
        var sourceIndex = _previewPages.IndexOf(dragged);
        if (sourceIndex < 0 || targetIndex < 0 || targetIndex >= _visiblePages.Count) return;
        var globalTargetIndex = _previewPages.IndexOf(_visiblePages[targetIndex]);
        if (globalTargetIndex < 0 || sourceIndex == globalTargetIndex) return;
        _previewPages.Move(sourceIndex, globalTargetIndex);
        RefreshPageOrderLabels();
        PreviewPagesList.SelectedItem = dragged;
        StatusText.Text = "صفحه با کشیدن و رها کردن جابه‌جا شد.";
    }

    private void PageSelectionText_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e) { UpdateSelectedPagesInfo(); UpdatePrintEstimate(); }

    private void ParityCombo_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        UpdateSelectedPagesInfo();
        UpdatePrintEstimate();
    }

    private void UpdatePrintEstimate()
    {
        if (EstimateText is null) return;
        try
        {
            if (_previewPages.Count == 0) { EstimateText.Text = "برآورد: هنوز فایلی انتخاب نشده"; return; }
            var count = ReadSelectedPages(PageSelectionText.Text).Count;
            var perSheet = PagesPerSheetCombo.SelectedIndex switch
            {
                1 => PrintManager.Core.Printing.PagesPerSheet.Two,
                2 => PrintManager.Core.Printing.PagesPerSheet.Four,
                3 => PrintManager.Core.Printing.PagesPerSheet.Six,
                4 => PrintManager.Core.Printing.PagesPerSheet.Nine,
                5 => PrintManager.Core.Printing.PagesPerSheet.Sixteen,
                _ => PrintManager.Core.Printing.PagesPerSheet.One
            };
            var estimate = PrintJobEstimator.Calculate(count, perSheet,
                ReadInt(CopiesText.Text, "تعداد نسخه"), ManualDuplexCheck.IsChecked == true);
            EstimateText.Text = $"برآورد: {estimate.TotalSheets:N0} برگ | {estimate.TotalImpressions:N0} روی چاپ | {estimate.SelectedPages:N0} صفحه انتخاب‌شده";
        }
        catch { EstimateText.Text = "برآورد: تنظیمات یا انتخاب صفحات نیاز به بررسی دارد."; }
    }

    private void UpdateSelectedPagesInfo()
    {
        if (SelectedPagesInfo is null) return;
        if (_previewPages.Count == 0)
        {
            SelectedPagesInfo.Text = "صفحات انتخاب‌شده: ۰";
            return;
        }
        try
        {
            var count = ReadSelectedPages(PageSelectionText.Text).Count;
            SelectedPagesInfo.Text = $"انتخاب‌شده: {count:N0} از {_previewPages.Count:N0} صفحه";
        }
        catch
        {
            SelectedPagesInfo.Text = "محدوده انتخاب صفحه نامعتبر است";
        }
    }


    private IReadOnlyList<int> ReadSelectedPages(string text)
    {
        var selectedPositions = new SortedSet<int>();
        if (string.IsNullOrWhiteSpace(text))
        {
            for (var position = 1; position <= _previewPages.Count; position++)
                selectedPositions.Add(position);
        }
        foreach (var token in (text ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var parts = token.Split('-', StringSplitOptions.TrimEntries);
            if (parts.Length is < 1 or > 2 ||
                !int.TryParse(parts[0], NumberStyles.None, CultureInfo.InvariantCulture, out var start))
                throw new FormatException($"شماره یا محدوده صفحه نامعتبر است: {token}");

            var end = start;
            if (parts.Length == 2 &&
                !int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out end))
                throw new FormatException($"شماره یا محدوده صفحه نامعتبر است: {token}");
            if (start < 1 || end < start || end > _previewPages.Count)
                throw new ArgumentOutOfRangeException(nameof(text), $"شماره صفحات باید بین ۱ و {_previewPages.Count} باشد و محدوده‌ها صعودی باشند.");

            for (var page = start; page <= end; page++)
                if (!selectedPositions.Add(page))
                    throw new ArgumentException($"صفحه {page} بیش از یک بار انتخاب شده است.");
        }

        if (selectedPositions.Count == 0)
            throw new ArgumentException("حداقل یک صفحه برای چاپ انتخاب کنید.");

        var selected = selectedPositions
            .Where(position => _previewPages[position - 1].IsEnabledForPrint)
            .Where(position => ParityCombo.SelectedIndex switch
            {
                1 => position % 2 == 1,
                2 => position % 2 == 0,
                _ => true
            })
            .Select(position => _previewPages[position - 1].SourcePageNumber)
            .ToArray();
        if (selected.Length == 0)
            throw new ArgumentException("با فیلتر فرد/زوج انتخاب‌شده، هیچ صفحه‌ای برای چاپ باقی نمانده است.");
        return selected;
    }

    private string CreateSelectedPdf(IReadOnlyList<int> selectedSourcePages)
    {
        if (_documentPath is null) throw new InvalidOperationException("ابتدا یک سند انتخاب کنید.");
        var isIdentity = selectedSourcePages.SequenceEqual(Enumerable.Range(1, _pageCount));
        if (isIdentity) return _documentPath;

        DeleteReorderedPdf();
        var directory = Path.Combine(Path.GetTempPath(), "PrintManager", "PrintJobs");
        Directory.CreateDirectory(directory);
        _reorderedPdfPath = Path.Combine(directory, $"selection-{Guid.NewGuid():N}.pdf");
        _pdfEditor.ExtractPages(_documentPath, selectedSourcePages, _reorderedPdfPath);
        return _reorderedPdfPath;
    }

    private void DeleteReorderedPdf()
    {
        if (_reorderedPdfPath is null) return;
        try { if (File.Exists(_reorderedPdfPath)) File.Delete(_reorderedPdfPath); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
        _reorderedPdfPath = null;
    }

    private void Validate_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var request = BuildRequest();
            var pages = request.Validate();
            StatusText.Text = $"اعتبارسنجی موفق: {pages.Count} صفحه، {request.Layout.Copies} نسخه، کاغذ {request.Layout.PaperSize}.";
            MessageBox.Show(this, StatusText.Text, "سفارش چاپ معتبر است", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = "تنظیمات سفارش معتبر نیست.";
            MessageBox.Show(this, ex.Message, "خطا در اعتبارسنجی سفارش", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    private void Print_Click(object sender, RoutedEventArgs e)
    {
        string? frontPath = null;
        string? backPath = null;
        try
        {
            var request = BuildRequest();
            request.Validate();
            if (ManualDuplexCheck.IsChecked == true && request.Layout.PagesPerSheet != PrintManager.Core.Printing.PagesPerSheet.One)
                throw new NotSupportedException("برای جلوگیری از جابه‌جایی ترتیب پشت و روی برگه‌ها، چاپ دوروی دستی فعلاً فقط با ۱ صفحه در هر برگ پشتیبانی می‌شود.");
            var selectedPath = CreateSelectedPdf(request.SelectedPages!);

            if (ManualDuplexCheck.IsChecked != true)
            {
                if (PrintPdfToQueue(selectedPath, request.Layout))
                    StatusText.Text = "سفارش چاپ به صف چاپ ویندوز ارسال شد؛ وضعیت چاپ فیزیکی به چاپگر وابسته است.";
                else
                    StatusText.Text = "ارسال چاپ لغو شد.";
                return;
            }

            var frontPages = Enumerable.Range(1, request.SelectedPages!.Count).Where(position => position % 2 == 1).ToArray();
            var backPages = Enumerable.Range(1, request.SelectedPages.Count).Where(position => position % 2 == 0).ToArray();
            if (backPages.Length == 0)
            {
                MessageBox.Show(this, "برای چاپ دوروی دستی حداقل دو صفحه لازم است. فقط روی برگه ارسال می‌شود.", "چاپ دوروی دستی", MessageBoxButton.OK, MessageBoxImage.Information);
                if (PrintPdfToQueue(selectedPath, request.Layout)) StatusText.Text = "روی برگه به صف چاپ ارسال شد؛ صفحه پشتی برای این سفارش وجود نداشت.";
                return;
            }

            var directory = Path.Combine(Path.GetTempPath(), "PrintManager", "PrintJobs");
            Directory.CreateDirectory(directory);
            frontPath = Path.Combine(directory, $"duplex-front-{Guid.NewGuid():N}.pdf");
            backPath = Path.Combine(directory, $"duplex-back-{Guid.NewGuid():N}.pdf");
            _pdfEditor.ExtractPages(selectedPath, frontPages, frontPath);
            var orderedBackPages = BackSideOrderCombo.SelectedIndex == 0 ? backPages.Reverse().ToArray() : backPages;
            _pdfEditor.ExtractPages(selectedPath, orderedBackPages, backPath);

            if (!PrintPdfToQueue(frontPath, request.Layout))
            {
                StatusText.Text = "مرحله چاپ روی برگه‌ها لغو شد؛ هیچ پشت برگه‌ای ارسال نشد.";
                return;
            }

            var feedMessage = BackSideOrderCombo.SelectedIndex == 0 ? "ترتیب پشت‌ها معکوس تنظیم شده است." : "ترتیب پشت‌ها عادی تنظیم شده است.";
            var response = MessageBox.Show(this,
                "مرحله اول به صف چاپ ویندوز ارسال شد. اکنون برگه‌ها را طبق دستورالعمل چاپگر دوباره در سینی قرار دهید. جهت قرارگیری و چرخاندن کاغذ در چاپگرها متفاوت است؛ پیش از ادامه، راهنمای چاپگر را بررسی کنید.\n\n" + feedMessage + "\n\nپس از آماده‌سازی دسته کاغذ، برای چاپ پشت‌ها «بله» را انتخاب کنید.",
                "آماده‌سازی چاپ پشت برگه‌ها", MessageBoxButton.YesNo, MessageBoxImage.Information);
            if (response != MessageBoxResult.Yes)
            {
                StatusText.Text = "فقط روی برگه‌ها به صف چاپ ارسال شد؛ مرحله پشت‌ها به درخواست کاربر انجام نشد.";
                return;
            }
            if (PrintPdfToQueue(backPath, request.Layout))
                StatusText.Text = "هر دو مرحله چاپ دوروی دستی به صف چاپ ویندوز ارسال شدند. تطابق پشت و رو را از یک برگ آزمایشی بررسی کنید.";
            else
                StatusText.Text = "روی برگه‌ها ارسال شد، اما مرحله چاپ پشت‌ها لغو شد؛ سفارش به‌صورت ناقص در صف قرار دارد.";
        }
        catch (Exception ex)
        {
            StatusText.Text = "ارسال سفارش به چاپگر ناموفق بود یا فقط بخشی از سفارش ارسال شد.";
            MessageBox.Show(this, ex.Message, "خطا در چاپ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            TryDeleteFile(frontPath);
            TryDeleteFile(backPath);
        }
    }

    private bool PrintPdfToQueue(string pdfPath, PrintLayoutOptions layout)
    {
        using var pdfDocument = PdfDocument.Load(pdfPath);
        using var printDocument = new PrintDocument();
        ConfigurePrintDocument(printDocument, layout);
        var pageSizes = pdfDocument.PageSizes ?? throw new InvalidOperationException("ابعاد صفحات PDF قابل خواندن نیست.");
        var pageIndex = 0;
        printDocument.PrintPage += (_, e) =>
        {
            var graphics = e.Graphics ?? throw new InvalidOperationException("سطح گرافیکی چاپگر در دسترس نیست.");
            var pagesPerSheet = (int)layout.PagesPerSheet;
            var columns = pagesPerSheet == 2 && !printDocument.DefaultPageSettings.Landscape
                ? 1
                : (int)Math.Ceiling(Math.Sqrt(pagesPerSheet));
            var rows = (int)Math.Ceiling((double)pagesPerSheet / columns);
            var bounds = e.MarginBounds;
            var cellWidth = (double)bounds.Width / columns;
            var cellHeight = (double)bounds.Height / rows;

            for (var slot = 0; slot < pagesPerSheet && pageIndex < pdfDocument.PageCount; slot++, pageIndex++)
            {
                var row = slot / columns;
                var column = slot % columns;
                var target = new System.Drawing.RectangleF(
                    (float)(bounds.Left + column * cellWidth),
                    (float)(bounds.Top + row * cellHeight),
                    (float)cellWidth,
                    (float)cellHeight);
                var sourceSize = pageSizes[pageIndex];
                var renderScale = layout.ScaleMode == PageScaleMode.ActualSize
                    ? Math.Min(graphics.DpiX, graphics.DpiY) / 72d
                    : Math.Min(
                        target.Width * graphics.DpiX / sourceSize.Width,
                        target.Height * graphics.DpiY / sourceSize.Height);
                var renderWidth = Math.Clamp((int)Math.Ceiling(sourceSize.Width * renderScale), 1, 4000);
                var renderHeight = Math.Clamp((int)Math.Ceiling(sourceSize.Height * renderScale), 1, 4000);
                using var pageImage = pdfDocument.Render(pageIndex, renderWidth, renderHeight, graphics.DpiX, graphics.DpiY, false);

                float drawWidth;
                float drawHeight;
                if (layout.ScaleMode == PageScaleMode.ActualSize)
                {
                    // PDF page dimensions are expressed in points (1/72 inch);
                    // PrintPage graphics coordinates use hundredths of an inch.
                    drawWidth = (float)(sourceSize.Width * 100d / 72d);
                    drawHeight = (float)(sourceSize.Height * 100d / 72d);
                    if (drawWidth > target.Width || drawHeight > target.Height)
                        throw new InvalidOperationException(
                            $"صفحه {pageIndex + 1} در اندازه واقعی داخل محدوده چاپ این برگ جا نمی‌شود. از «جای‌گیری در صفحه» یا کاغذ بزرگ‌تر/صفحات کمتر در هر برگ استفاده کنید.");
                }
                else
                {
                    var fitScale = Math.Min(target.Width / pageImage.Width, target.Height / pageImage.Height);
                    drawWidth = pageImage.Width * fitScale;
                    drawHeight = pageImage.Height * fitScale;
                }

                var destination = new RectangleF(
                    target.Left + (target.Width - drawWidth) / 2,
                    target.Top + (target.Height - drawHeight) / 2,
                    drawWidth,
                    drawHeight);
                graphics.DrawImage(pageImage, destination);
            }

            e.HasMorePages = pageIndex < pdfDocument.PageCount;
        };

        using var dialog = new System.Windows.Forms.PrintDialog
        {
            Document = printDocument, UseEXDialog = true, AllowPrintToFile = true, AllowSelection = false, AllowSomePages = false
        };
        printDocument.PrinterSettings.MinimumPage = 1;
        printDocument.PrinterSettings.MaximumPage = (int)Math.Ceiling((double)pdfDocument.PageCount / (int)layout.PagesPerSheet);
        printDocument.PrinterSettings.PrintRange = System.Drawing.Printing.PrintRange.AllPages;
        printDocument.PrinterSettings.Copies = checked((short)layout.Copies);
        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK) return false;
        ConfigureSelectedPrinterSettings(printDocument, layout);
        IsEnabled = false;
        try
        {
            StatusText.Text = $"در حال ارسال چاپ {layout.PagesPerSheet} صفحه در هر برگ به صف «{printDocument.PrinterSettings.PrinterName}»…";
            printDocument.Print();
            return true;
        }
        finally { IsEnabled = true; }
    }

    private static void TryDeleteFile(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try { if (File.Exists(path)) File.Delete(path); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private PrintLayoutOptions BuildLayoutOptions()
    {
        var layout = new PrintLayoutOptions
        {
            PaperSize = PaperCombo.SelectedIndex switch
            {
                0 => PrintManager.Core.Printing.PaperSize.A3,
                1 => PrintManager.Core.Printing.PaperSize.A4,
                2 => PrintManager.Core.Printing.PaperSize.A5,
                3 => PrintManager.Core.Printing.PaperSize.Letter,
                4 => PrintManager.Core.Printing.PaperSize.Legal,
                _ => throw new InvalidOperationException("اندازه کاغذ معتبر نیست.")
            },
            Orientation = OrientationCombo.SelectedIndex switch
            {
                0 => PageOrientation.Portrait,
                1 => PageOrientation.Landscape,
                _ => throw new InvalidOperationException("جهت صفحه معتبر نیست.")
            },
            ScaleMode = ScaleCombo.SelectedIndex switch
            {
                0 => PageScaleMode.Fit,
                1 => PageScaleMode.ActualSize,
                _ => throw new InvalidOperationException("مقیاس چاپ معتبر نیست.")
            },
            PagesPerSheet = PagesPerSheetCombo.SelectedIndex switch
            {
                0 => PrintManager.Core.Printing.PagesPerSheet.One,
                1 => PrintManager.Core.Printing.PagesPerSheet.Two,
                2 => PrintManager.Core.Printing.PagesPerSheet.Four,
                3 => PrintManager.Core.Printing.PagesPerSheet.Six,
                4 => PrintManager.Core.Printing.PagesPerSheet.Nine,
                5 => PrintManager.Core.Printing.PagesPerSheet.Sixteen,
                _ => throw new InvalidOperationException("تعداد صفحات در هر برگ معتبر نیست.")
            },
            Copies = ReadInt(CopiesText.Text, "تعداد نسخه"),
            MarginTopMm = ReadDouble(TopMarginText.Text, "حاشیه بالا"),
            MarginRightMm = ReadDouble(RightMarginText.Text, "حاشیه راست"),
            MarginBottomMm = ReadDouble(BottomMarginText.Text, "حاشیه پایین"),
            MarginLeftMm = ReadDouble(LeftMarginText.Text, "حاشیه چپ")
        };
        layout.Validate();
        return layout;
    }

    private PrintJobRequest BuildRequest()
    {
        if (string.IsNullOrWhiteSpace(_documentPath))
            throw new InvalidOperationException("ابتدا یک فایل قابل چاپ انتخاب کنید.");
        return new PrintJobRequest
        {
            DocumentPath = _documentPath,
            DocumentPageCount = _pageCount,
            SelectedPages = ReadSelectedPages(PageSelectionText.Text),
            Layout = BuildLayoutOptions()
        };
    }

    private static void ConfigurePrintDocument(PrintDocument document, PrintLayoutOptions layout)
    {
        document.DefaultPageSettings.Landscape = layout.Orientation == PageOrientation.Landscape;
        document.DefaultPageSettings.PaperSize = CreateRequestedPaperSize(layout.PaperSize);
        ApplyMargins(document, layout);
    }

    private static void ConfigureSelectedPrinterSettings(PrintDocument document, PrintLayoutOptions layout)
    {
        var requested = CreateRequestedPaperSize(layout.PaperSize);
        System.Drawing.Printing.PaperSize? supported = null;
        foreach (System.Drawing.Printing.PaperSize candidate in document.PrinterSettings.PaperSizes)
        {
            var sameDimensions =
                Math.Abs(candidate.Width - requested.Width) <= 5 && Math.Abs(candidate.Height - requested.Height) <= 5 ||
                Math.Abs(candidate.Width - requested.Height) <= 5 && Math.Abs(candidate.Height - requested.Width) <= 5;
            if (sameDimensions)
            {
                supported = candidate;
                break;
            }
        }

        if (supported is null)
        {
            var available = string.Join("، ", document.PrinterSettings.PaperSizes
                .Cast<System.Drawing.Printing.PaperSize>()
                .Select(size => size.PaperName)
                .Distinct(StringComparer.CurrentCultureIgnoreCase));
            throw new NotSupportedException(
                $"چاپگر «{document.PrinterSettings.PrinterName}» اندازه {requested.PaperName} را در فهرست کاغذهای پشتیبانی‌شده اعلام نکرده است. اندازه‌های اعلام‌شده: {(string.IsNullOrWhiteSpace(available) ? "نامشخص" : available)}");
        }

        document.DefaultPageSettings.PaperSize = supported;
        document.DefaultPageSettings.Landscape = layout.Orientation == PageOrientation.Landscape;
        ApplyMargins(document, layout);

        var printable = document.DefaultPageSettings.PrintableArea;
        if (printable.Width <= 0 || printable.Height <= 0)
            throw new InvalidOperationException("درایور چاپگر محدوده قابل چاپ معتبری گزارش نکرده است.");

        var effectiveWidth = printable.Width - MmToHundredthsOfInch(layout.MarginLeftMm + layout.MarginRightMm);
        var effectiveHeight = printable.Height - MmToHundredthsOfInch(layout.MarginTopMm + layout.MarginBottomMm);
        if (effectiveWidth <= 0 || effectiveHeight <= 0)
            throw new InvalidOperationException("مجموع حاشیه‌های انتخاب‌شده از محدوده قابل چاپ چاپگر بزرگ‌تر است.");
    }

    private static System.Drawing.Printing.PaperSize CreateRequestedPaperSize(PrintManager.Core.Printing.PaperSize paperSize) =>
        paperSize switch
        {
            PrintManager.Core.Printing.PaperSize.A3 => new System.Drawing.Printing.PaperSize("A3", 1169, 1654),
            PrintManager.Core.Printing.PaperSize.A4 => new System.Drawing.Printing.PaperSize("A4", 827, 1169),
            PrintManager.Core.Printing.PaperSize.A5 => new System.Drawing.Printing.PaperSize("A5", 583, 827),
            PrintManager.Core.Printing.PaperSize.Letter => new System.Drawing.Printing.PaperSize("Letter", 850, 1100),
            PrintManager.Core.Printing.PaperSize.Legal => new System.Drawing.Printing.PaperSize("Legal", 850, 1400),
            _ => throw new InvalidOperationException("اندازه کاغذ معتبر نیست.")
        };

    private static void ApplyMargins(PrintDocument document, PrintLayoutOptions layout)
    {
        document.DefaultPageSettings.Margins = new Margins(
            MmToHundredthsOfInch(layout.MarginLeftMm),
            MmToHundredthsOfInch(layout.MarginRightMm),
            MmToHundredthsOfInch(layout.MarginTopMm),
            MmToHundredthsOfInch(layout.MarginBottomMm));
    }

    private static int MmToHundredthsOfInch(double millimetres) =>
        checked((int)Math.Round(millimetres / 25.4 * 100, MidpointRounding.AwayFromZero));

    private static int ReadInt(string text, string field)
    {
        if (!int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value))
            throw new FormatException($"مقدار «{field}» باید عدد صحیح باشد.");
        return value;
    }

    private static double ReadDouble(string text, string field)
    {
        if (!double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value))
            throw new FormatException($"مقدار «{field}» باید عدد باشد؛ برای اعشار از نقطه استفاده کنید.");
        return value;
    }

    private void FilesList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        _visiblePages.Clear();
        if (FilesList.SelectedItem is not PrintFileItem file)
        {
            PreviewPagesList.SelectedIndex = -1;
            PagePreviewImage.Source = null;
            return;
        }
        foreach (var page in _previewPages.Where(page => ReferenceEquals(page.File, file)))
            _visiblePages.Add(page);
        PreviewPagesList.SelectedIndex = _visiblePages.Count == 0 ? -1 : 0;
        UpdateSelectedPagesInfo();
        UpdatePrintEstimate();
    }

    private void RemoveFile_Click(object sender, RoutedEventArgs e)
    {
        if (FilesList.SelectedItem is not PrintFileItem file) return;
        var index = FilesList.SelectedIndex;
        if (MessageBox.Show(this, $"فایل «{file.FileName}» و صفحات آن از صف چاپ حذف شود؟",
            "حذف فایل از صف", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes)
            return;

        _visiblePages.Clear();
        foreach (var page in file.Pages) _previewPages.Remove(page);
        _printFiles.Remove(file);
        PageSelectionText.Text = string.Empty;
        FilesList.SelectedIndex = _printFiles.Count == 0 ? -1 : Math.Min(index, _printFiles.Count - 1);
        DocumentInfo.Text = $"فایل‌های باقی‌مانده: {_printFiles.Count:N0}  |  صفحات قابل مدیریت: {_previewPages.Count:N0}";
        RefreshPageOrderLabels();
        UpdateSelectedPagesInfo();
        UpdatePrintEstimate();
        StatusText.Text = $"فایل «{file.FileName}» از صف چاپ حذف شد؛ فایل اصلی حذف نشده است.";
    }

    private void FileEnabled_Changed(object sender, RoutedEventArgs e)
    {
        PreviewPagesList.Items.Refresh();
        FilesList.Items.Refresh();
        UpdateSelectedPagesInfo();
        UpdatePrintEstimate();
    }

    private void PageEnabled_Changed(object sender, RoutedEventArgs e)
    {
        FilesList.Items.Refresh();
        UpdateSelectedPagesInfo();
        UpdatePrintEstimate();
    }

    private sealed class PrintFileItem(string sourcePath, string fileName, long sizeBytes, int pageCount, string icon)
    {
        public string SourcePath { get; } = sourcePath;
        public string FileName { get; } = fileName;
        public long SizeBytes { get; } = sizeBytes;
        public int PageCount { get; } = pageCount;
        public string Icon { get; } = icon;
        public string Details => Path.GetExtension(FileName).Equals(".pdf", StringComparison.OrdinalIgnoreCase)
            ? $"{FormatFileSize(SizeBytes)}  |  {PageCount:N0} صفحه"
            : FormatFileSize(SizeBytes);
        public List<PreviewPageItem> Pages { get; } = [];
        public bool IsEnabled
        {
            get => Pages.Count == 0 || Pages.Any(page => page.IsEnabledForPrint);
            set { foreach (var page in Pages) page.IsEnabledForPrint = value; }
        }
        private static string FormatFileSize(long bytes) => bytes < 1024
            ? $"{bytes:N0} B"
            : bytes < 1024 * 1024
                ? $"{bytes / 1024d:N1} KB"
                : $"{bytes / (1024d * 1024d):N1} MB";
    }

    private sealed class PreviewPageItem(int sourcePageNumber, int filePageNumber, PrintFileItem file)
    {
        public int SourcePageNumber { get; } = sourcePageNumber;
        public int FilePageNumber { get; } = filePageNumber;
        public PrintFileItem File { get; } = file;
        public int OrderNumber { get; set; } = sourcePageNumber;
        public bool IsEnabledForPrint { get; set; } = true;
        public string DisplayName => $"{File.FileName}  |  صفحه {FilePageNumber}";
    }

    private void DisposePreviewDocument()
    {
        if (_previewDocument is null) return;
        try { _previewDocument.Dispose(); }
        catch (Exception ex) { WritePreviewDisposeFailure(ex); }
        finally { _previewDocument = null; }
    }

    private static void WritePreviewDisposeFailure(Exception exception)
    {
        try
        {
            var directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PrintManager", "Logs");
            Directory.CreateDirectory(directory);
            var path = Path.Combine(directory, "preview-" + DateTime.Now.ToString("yyyyMMdd") + ".log");
            File.AppendAllText(path, "[" + DateTime.Now.ToString("O") + "] " + exception + Environment.NewLine);
        }
        catch { }
    }
    private void DeleteTemporaryPdf()
    {
        foreach (var path in _temporaryPdfPaths)
            TryDeleteFile(path);
        _temporaryPdfPaths.Clear();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
