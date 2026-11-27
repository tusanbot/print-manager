using System.Globalization;
using System.Windows;
using Microsoft.Win32;
using PrintManager.Core.Printing;
using PrintManager.Documents.Pdf;

namespace PrintManager.Desktop;

public partial class PrintJobPreparationWindow : Window
{
    private readonly PdfDocumentInspector _inspector = new();
    private string? _documentPath;
    private int _pageCount;

    public PrintJobPreparationWindow()
    {
        InitializeComponent();
    }

    private async void ChoosePdf_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "انتخاب سند PDF برای چاپ",
            Filter = "فایل PDF|*.pdf",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            IsEnabled = false;
            StatusText.Text = "در حال خواندن مشخصات PDF…";
            var document = await _inspector.InspectAsync(dialog.FileName);
            _documentPath = document.SourcePath;
            _pageCount = document.PageCount;
            PathText.Text = document.SourcePath;
            DocumentInfo.Text = $"نام: {document.FileName}    |    تعداد صفحات: {_pageCount:N0}    |    حجم: {document.SizeBytes:N0} بایت";
            StatusText.Text = "سند خوانده شد. تنظیمات را بررسی و سفارش را اعتبارسنجی کنید.";
        }
        catch (Exception ex)
        {
            _documentPath = null;
            _pageCount = 0;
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
        if (string.IsNullOrWhiteSpace(_documentPath))
        {
            MessageBox.Show(this, "ابتدا یک فایل PDF انتخاب کنید.", "سندی انتخاب نشده", MessageBoxButton.OK, MessageBoxImage.Information);
            return;
        }

        try
        {
            var layout = new PrintLayoutOptions
            {
                PaperSize = PaperCombo.SelectedIndex switch
                {
                    0 => PaperSize.A4,
                    1 => PaperSize.Letter,
                    2 => PaperSize.Legal,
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
                    0 => PagesPerSheet.One,
                    1 => PagesPerSheet.Two,
                    2 => PagesPerSheet.Four,
                    3 => PagesPerSheet.Six,
                    4 => PagesPerSheet.Nine,
                    5 => PagesPerSheet.Sixteen,
                    _ => throw new InvalidOperationException("تعداد صفحات در هر برگ معتبر نیست.")
                },
                Copies = ReadInt(CopiesText.Text, "تعداد نسخه"),
                MarginTopMm = ReadDouble(TopMarginText.Text, "حاشیه بالا"),
                MarginRightMm = ReadDouble(RightMarginText.Text, "حاشیه راست"),
                MarginBottomMm = ReadDouble(BottomMarginText.Text, "حاشیه پایین"),
                MarginLeftMm = ReadDouble(LeftMarginText.Text, "حاشیه چپ")
            };

            var request = new PrintJobRequest
            {
                DocumentPath = _documentPath,
                DocumentPageCount = _pageCount,
                Layout = layout
            };
            var pages = request.Validate();
            StatusText.Text = $"اعتبارسنجی موفق: {pages.Count} صفحه، {layout.Copies} نسخه، کاغذ {layout.PaperSize}، {layout.PagesPerSheet} صفحه در هر برگ. ارسال به چاپگر هنوز انجام نشده است.";
            MessageBox.Show(this, StatusText.Text, "سفارش چاپ آماده است", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            StatusText.Text = "تنظیمات سفارش معتبر نیست.";
            MessageBox.Show(this, ex.Message, "خطا در اعتبارسنجی سفارش", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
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

    private void Close_Click(object sender, RoutedEventArgs e) => Close();
}