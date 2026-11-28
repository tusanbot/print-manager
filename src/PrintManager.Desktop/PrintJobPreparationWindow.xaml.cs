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
    private string? _documentPath;
    private int _pageCount;
    private string? _temporaryPdfPath;
    private readonly ImageDocumentInspector _imageInspector = new();
    private readonly ImagePdfConverter _imagePdfConverter = new();
    private readonly PdfDocumentEditor _pdfEditor = new();
    private readonly ObservableCollection<PreviewPageItem> _previewPages = new();
    private string? _reorderedPdfPath;

    public PrintJobPreparationWindow()
    {
        InitializeComponent();
        PreviewPagesList.ItemsSource = _previewPages;
        Closed += (_, _) => { DeleteTemporaryPdf(); DeleteReorderedPdf(); };
    }

    private async void ChoosePdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "انتخاب سند PDF برای چاپ",
            Filter = "اسناد قابل چاپ|*.pdf;*.jpg;*.jpeg;*.png|PDF|*.pdf|تصاویر|*.jpg;*.jpeg;*.png",
            CheckFileExists = true,
            Multiselect = true
        };
        if (dialog.ShowDialog(this) != true) return;

        var selectedPaths = dialog.FileNames;
        var hasPdf = selectedPaths.Any(path => string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase));
        if (hasPdf && (selectedPaths.Length != 1 || !string.Equals(Path.GetExtension(selectedPaths[0]), ".pdf", StringComparison.OrdinalIgnoreCase)))
        {
            MessageBox.Show(this, "فایل PDF را جداگانه انتخاب کنید؛ برای تصاویر می‌توانید چند فایل را هم‌زمان انتخاب کنید.", "انتخاب فایل نامعتبر", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        try
        {
            IsEnabled = false;
            StatusText.Text = "در حال خواندن مشخصات PDF…";
            string pdfPath;
            if (hasPdf)
            {
                pdfPath = selectedPaths[0];
            }
            else
            {
                var images = new List<ImageDocument>();
                for (var index = 0; index < selectedPaths.Length; index++)
                    images.Add(await _imageInspector.InspectAsync(selectedPaths[index], index));

                var temporaryDirectory = Path.Combine(Path.GetTempPath(), "PrintManager", "PrintJobs");
                Directory.CreateDirectory(temporaryDirectory);
                _temporaryPdfPath = Path.Combine(temporaryDirectory, $"images-{Guid.NewGuid():N}.pdf");
                _imagePdfConverter.ConvertToPdf(images, _temporaryPdfPath);
                pdfPath = _temporaryPdfPath;
            }

            var document = await _inspector.InspectAsync(pdfPath);
            _documentPath = document.SourcePath;
            _pageCount = document.PageCount;
            _previewPages.Clear();
            for (var page = 1; page <= _pageCount; page++) _previewPages.Add(new PreviewPageItem(page));
            PreviewPagesList.SelectedIndex = 0;
            PageSelectionText.Text = string.Empty;
            PathText.Text = document.SourcePath;
            DocumentInfo.Text = $"نام: {document.FileName}    |    تعداد صفحات: {_pageCount:N0}    |    حجم: {document.SizeBytes:N0} بایت";
            StatusText.Text = hasPdf
                ? "فایل PDF آماده چاپ است."
                : $"تعداد {selectedPaths.Length} تصویر به یک PDF موقت تبدیل شد؛ فایل‌های اصلی بدون تغییر باقی ماندند.";
            if (!hasPdf) DocumentInfo.Text += "    |    منبع: تصاویر انتخاب‌شده";
        }
        catch (Exception ex)
        {
            _documentPath = null;
            _pageCount = 0;
            _previewPages.Clear();
            PagePreviewImage.Source = null;
            DeleteTemporaryPdf();
            DeleteReorderedPdf();
            PageSelectionText.Text = string.Empty;
            PathText.Text = string.Empty;
            DocumentInfo.Text = string.Empty;
            StatusText.Text = "خواندن سند ناموفق بود.";
            MessageBox.Show(this, ex.Message, "خطا در خواندن PDF", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsEnabled = true;
        }
    }


    private void PreviewPagesList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (PreviewPagesList.SelectedItem is not PreviewPageItem page || string.IsNullOrWhiteSpace(_documentPath)) return;
        try
        {
            using var pdf = PdfDocument.Load(_documentPath);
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
            PreviewPageLabel.Text = $"صفحه در ترتیب چاپ: {PreviewPagesList.SelectedIndex + 1} | صفحه اصلی سند: {page.SourcePageNumber}";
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

            var paper = request.Layout.PaperSize switch
            {
                PrintManager.Core.Printing.PaperSize.A4 => (Width: 210d, Height: 297d),
                PrintManager.Core.Printing.PaperSize.Letter => (Width: 215.9d, Height: 279.4d),
                PrintManager.Core.Printing.PaperSize.Legal => (Width: 215.9d, Height: 355.6d),
                _ => throw new InvalidOperationException("اندازه کاغذ معتبر نیست.")
            };
            var paperWidthMm = request.Layout.Orientation == PageOrientation.Landscape ? paper.Height : paper.Width;
            var paperHeightMm = request.Layout.Orientation == PageOrientation.Landscape ? paper.Width : paper.Height;
            const int previewWidth = 840;
            const int outerPadding = 24;
            var previewHeight = Math.Max(1, (int)Math.Round(previewWidth * paperHeightMm / paperWidthMm));
            var pixelsPerMm = (double)previewWidth / paperWidthMm;
            var marginLeft = request.Layout.MarginLeftMm * pixelsPerMm;
            var marginRight = request.Layout.MarginRightMm * pixelsPerMm;
            var marginTop = request.Layout.MarginTopMm * pixelsPerMm;
            var marginBottom = request.Layout.MarginBottomMm * pixelsPerMm;
            var contentWidth = previewWidth - marginLeft - marginRight;
            var contentHeight = previewHeight - marginTop - marginBottom;
            if (contentWidth <= 0 || contentHeight <= 0)
                throw new InvalidOperationException("حاشیه‌های انتخاب‌شده تمام فضای کاغذ را می‌پوشانند.");

            var perSheet = (int)request.Layout.PagesPerSheet;
            var columns = perSheet == 2 && request.Layout.Orientation == PageOrientation.Portrait
                ? 1
                : (int)Math.Ceiling(Math.Sqrt(perSheet));
            var rows = (int)Math.Ceiling((double)perSheet / columns);
            var cellWidth = contentWidth / columns;
            var cellHeight = contentHeight / rows;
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
                    var row = slot / columns;
                    var column = slot % columns;
                    var cell = new System.Drawing.RectangleF(
                        contentRect.Left + (float)(column * cellWidth),
                        contentRect.Top + (float)(row * cellHeight),
                        (float)cellWidth,
                        (float)cellHeight);
                    var sourceSize = pdf.PageSizes[slot];
                    var fitScale = Math.Min(cell.Width / sourceSize.Width, cell.Height / sourceSize.Height);
                    var drawScale = request.Layout.ScaleMode == PageScaleMode.ActualSize
                        ? pixelsPerMm * 25.4d / 72d
                        : fitScale;
                    var drawWidth = sourceSize.Width * drawScale;
                    var drawHeight = sourceSize.Height * drawScale;
                    if (drawWidth > cell.Width || drawHeight > cell.Height)
                        throw new InvalidOperationException($"صفحه {slot + 1} در حالت انتخاب‌شده داخل سلول پیش‌نمایش جا نمی‌شود. از حالت جای‌گیری یا کاغذ بزرگ‌تر/تعداد صفحات کمتر در هر برگ استفاده کنید.");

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
        if (index < 0 || target < 0 || target >= _previewPages.Count) return;
        var selected = _previewPages[index];
        _previewPages.Move(index, target);
        PreviewPagesList.SelectedItem = selected;
        StatusText.Text = "ترتیب صفحه تغییر کرد؛ ترتیب جدید هنگام چاپ اعمال می‌شود.";
    }


    private IReadOnlyList<int> ReadSelectedPages(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return _previewPages.Select(page => page.SourcePageNumber).ToArray();

        var selectedPositions = new SortedSet<int>();
        foreach (var token in text.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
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

    private PrintJobRequest BuildRequest()
    {
        if (string.IsNullOrWhiteSpace(_documentPath))
            throw new InvalidOperationException("ابتدا یک فایل PDF انتخاب کنید.");

        var layout = new PrintLayoutOptions
        {
            PaperSize = PaperCombo.SelectedIndex switch
            {
                0 => PrintManager.Core.Printing.PaperSize.A4,
                1 => PrintManager.Core.Printing.PaperSize.Letter,
                2 => PrintManager.Core.Printing.PaperSize.Legal,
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

        return new PrintJobRequest
        {
            DocumentPath = _documentPath,
            DocumentPageCount = _pageCount,
            SelectedPages = ReadSelectedPages(PageSelectionText.Text),
            Layout = layout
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
            PrintManager.Core.Printing.PaperSize.A4 => new System.Drawing.Printing.PaperSize("A4", 827, 1169),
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

    private sealed class PreviewPageItem(int sourcePageNumber)
    {
        public int SourcePageNumber { get; } = sourcePageNumber;
        public string DisplayName => $"صفحه {SourcePageNumber}";
    }

    private void DeleteTemporaryPdf()
    {
        if (_temporaryPdfPath is null) return;
        try { if (File.Exists(_temporaryPdfPath)) File.Delete(_temporaryPdfPath); }
        catch (IOException) { /* Temporary files can be cleaned up on the next application start. */ }
        catch (UnauthorizedAccessException) { /* Do not block closing the print window. */ }
        _temporaryPdfPath = null;
    }

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}
