using System.Globalization;
using System.IO;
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

    public PrintJobPreparationWindow()
    {
        InitializeComponent();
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
            FromPageText.Text = "1";
            ToPageText.Text = _pageCount.ToString(CultureInfo.InvariantCulture);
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
            DeleteTemporaryPdf();
            FromPageText.Text = "1";
            ToPageText.Text = "1";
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

            using var pdfDocument = PdfDocument.Load(request.DocumentPath);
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
            printDocument.PrinterSettings.MaximumPage = _pageCount;
            printDocument.PrinterSettings.FromPage = request.SelectedPages!.First();
            printDocument.PrinterSettings.ToPage = request.SelectedPages!.Last();

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            {
                StatusText.Text = "چاپ لغو شد؛ سند تغییری نکرده است.";
                return;
            }

            var fromPage = request.SelectedPages!.First();
            var toPage = request.SelectedPages!.Last();
            if (fromPage < 1 || toPage < fromPage || toPage > _pageCount)
                throw new InvalidOperationException("محدوده صفحات انتخاب‌شده معتبر نیست.");

            printDocument.PrinterSettings.PrintRange = System.Drawing.Printing.PrintRange.SomePages;
            printDocument.PrinterSettings.FromPage = fromPage;
            printDocument.PrinterSettings.ToPage = toPage;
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
            SelectedPages = ReadPageRange(FromPageText.Text, ToPageText.Text),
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

    private IReadOnlyList<int> ReadPageRange(string fromText, string toText)
    {
        var from = ReadInt(fromText, "از صفحه");
        var to = ReadInt(toText, "تا صفحه");
        if (from < 1 || to < from || to > _pageCount)
            throw new ArgumentOutOfRangeException(nameof(fromText), $"محدوده صفحات باید بین ۱ و {_pageCount} و با ترتیب صحیح باشد.");
        return Enumerable.Range(from, to - from + 1).ToArray();
    }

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
