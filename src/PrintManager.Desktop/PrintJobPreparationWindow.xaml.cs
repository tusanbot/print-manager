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

        return selectedPositions.Select(position => _previewPages[position - 1].SourcePageNumber).ToArray();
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
        try
        {
            var request = BuildRequest();
            request.Validate();
            EnsureSupportedLayout(request.Layout);

            var printPath = CreateSelectedPdf(request.SelectedPages!);
            using var pdfDocument = PdfDocument.Load(printPath);
            using var printDocument = pdfDocument.CreatePrintDocument();
            ConfigurePrintDocument(printDocument, request.Layout);

            using var dialog = new System.Windows.Forms.PrintDialog
            {
                Document = printDocument,
                UseEXDialog = true,
                AllowPrintToFile = true,
                AllowSelection = false,
                AllowSomePages = false
            };

            printDocument.PrinterSettings.MinimumPage = 1;
            printDocument.PrinterSettings.MaximumPage = request.SelectedPages!.Count;

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            {
                StatusText.Text = "چاپ لغو شد؛ سند تغییری نکرده است.";
                return;
            }

            printDocument.PrinterSettings.PrintRange = System.Drawing.Printing.PrintRange.AllPages;
            printDocument.PrinterSettings.Copies = checked((short)request.Layout.Copies);

            IsEnabled = false;
            StatusText.Text = "در حال ارسال سند به صف چاپ ویندوز…";
            printDocument.Print();
            StatusText.Text = $"سفارش چاپ برای «{printDocument.PrinterSettings.PrinterName}» به صف چاپ ویندوز ارسال شد.";
            MessageBox.Show(this, StatusText.Text, "ارسال به چاپگر انجام شد", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = "ارسال سفارش به چاپگر ناموفق بود.";
            MessageBox.Show(this, ex.Message, "خطا در چاپ", MessageBoxButton.OK, MessageBoxImage.Error);
        }
        finally
        {
            IsEnabled = true;
        }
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

    private static void EnsureSupportedLayout(PrintLayoutOptions layout)
    {
        if (layout.PagesPerSheet != PrintManager.Core.Printing.PagesPerSheet.One)
            throw new NotSupportedException("چاپ چندصفحه‌ای در هر برگ هنوز پشتیبانی نمی‌شود. گزینهٔ «۱ صفحه در هر برگ» را انتخاب کنید.");
        if (layout.ScaleMode != PageScaleMode.Fit)
            throw new NotSupportedException("چاپ در اندازهٔ واقعی هنوز پشتیبانی نمی‌شود. گزینهٔ «جای‌گیری در صفحه» را انتخاب کنید.");
    }

    private static void ConfigurePrintDocument(PrintDocument document, PrintLayoutOptions layout)
    {
        document.DefaultPageSettings.Landscape = layout.Orientation == PageOrientation.Landscape;
        document.DefaultPageSettings.PaperSize = layout.PaperSize switch
        {
            PrintManager.Core.Printing.PaperSize.A4 => new System.Drawing.Printing.PaperSize("A4", 827, 1169),
            PrintManager.Core.Printing.PaperSize.Letter => new System.Drawing.Printing.PaperSize("Letter", 850, 1100),
            PrintManager.Core.Printing.PaperSize.Legal => new System.Drawing.Printing.PaperSize("Legal", 850, 1400),
            _ => throw new InvalidOperationException("اندازه کاغذ معتبر نیست.")
        };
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
