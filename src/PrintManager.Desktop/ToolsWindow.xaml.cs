using System.Globalization;
using System.IO;
using System.Windows;
using Microsoft.Win32;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using MessageBox = System.Windows.MessageBox;
using PrintManager.Documents.Files;
using PrintManager.Documents.Images;

namespace PrintManager.Desktop;

public partial class ToolsWindow : Window
{
    private readonly BatchRenameService _renamer = new();
    private readonly ImageProcessingService _imageProcessor = new();
    private readonly List<string> _renamePaths = [];
    private readonly List<string> _imagePaths = [];
    private IReadOnlyList<RenamePreview> _renamePreview = [];

    public ToolsWindow() => InitializeComponent();

    private void ChooseRenameFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "انتخاب فایل برای تغییر نام", Multiselect = true, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        _renamePaths.Clear();
        _renamePaths.AddRange(dialog.FileNames);
        RenameList.ItemsSource = _renamePaths.Select(Path.GetFileName).ToArray();
        _renamePreview = [];
        RenameStatus.Text = $"{_renamePaths.Count} فایل انتخاب شد.";
    }

    private BatchRenameOptions ReadRenameOptions() => new()
    {
        Pattern = RenamePattern.Text, Prefix = RenamePrefix.Text, Suffix = RenameSuffix.Text,
        StartNumber = ReadInt(RenameStart.Text, "شماره شروع"),
        NumberDigits = ReadInt(RenameDigits.Text, "تعداد رقم"),
        PreserveExtension = PreserveExtension.IsChecked == true
    };

    private void PreviewRename_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            _renamePreview = _renamer.Preview(_renamePaths, ReadRenameOptions());
            RenameList.ItemsSource = _renamePreview.Select(item => $"{Path.GetFileName(item.SourcePath)}   ←   {Path.GetFileName(item.TargetPath)}").ToArray();
            RenameStatus.Text = $"پیش‌نمایش آماده است؛ {_renamePreview.Count} نام بررسی شد و تداخلی وجود ندارد.";
        }
        catch (Exception ex) { RenameStatus.Text = ex.Message; }
    }

    private void ApplyRename_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            var options = ReadRenameOptions();
            _renamePreview = _renamer.Preview(_renamePaths, options);
            if (MessageBox.Show(this, $"نام {_renamePreview.Count} فایل تغییر کند؟", "تأیید تغییر نام", MessageBoxButton.YesNo, MessageBoxImage.Question) != MessageBoxResult.Yes) return;
            _renamer.Rename(_renamePaths, options);
            _renamePaths.Clear();
            _renamePaths.AddRange(_renamePreview.Select(item => item.TargetPath));
            RenameList.ItemsSource = _renamePaths.Select(Path.GetFileName).ToArray();
            RenameStatus.Text = "تغییر نام گروهی با موفقیت انجام شد.";
            _renamePreview = [];
        }
        catch (Exception ex) { RenameStatus.Text = ex.Message; }
    }

    private void IdCardSize_Click(object sender, RoutedEventArgs e) { OutputWidthText.Text = "85.6"; OutputHeightText.Text = "54"; }
    private void Photo34Size_Click(object sender, RoutedEventArgs e) { OutputWidthText.Text = "30"; OutputHeightText.Text = "40"; }
    private void Photo46Size_Click(object sender, RoutedEventArgs e) { OutputWidthText.Text = "40"; OutputHeightText.Text = "60"; }

    private void ChooseImages_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "انتخاب تصاویر", Filter = "تصاویر|*.jpg;*.jpeg;*.png", Multiselect = true, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        _imagePaths.Clear();
        _imagePaths.AddRange(dialog.FileNames);
        ImageFilesList.ItemsSource = _imagePaths.Select(Path.GetFileName).ToArray();
        ImageStatus.Text = $"{_imagePaths.Count} تصویر انتخاب شد.";
    }

    private ImageProcessingOptions ReadImageOptions(int index)
    {
        var crop = ParseNumbers(CropText.Text, 4, "برش");
        var corners = ParsePerspective(PerspectiveText.Text);
        var mask = ParseNumbers(MaskText.Text, 4, "ماسک");
        var watermark = WatermarkText.Text.Replace("{date-shamsi}", GetPersianDate(), StringComparison.Ordinal);
        return new ImageProcessingOptions
        {
            Crop = crop is null ? null : new NormalizedRectangle(crop[0], crop[1], crop[2], crop[3]),
            PerspectiveCorners = corners,
            RotationDegrees = ReadDouble(RotationText.Text, "چرخش"),
            Brightness = BrightnessSlider.Value,
            Contrast = ContrastSlider.Value,
            Sharpness = SharpnessSlider.Value,
            CleanScan = CleanScanCheck.IsChecked == true,
            CleanScanThreshold = checked((byte)ReadInt(ThresholdText.Text, "آستانه")),
            OutputWidthMm = ReadNullableDouble(OutputWidthText.Text, "عرض"),
            OutputHeightMm = ReadNullableDouble(OutputHeightText.Text, "ارتفاع"),
            WatermarkText = string.IsNullOrWhiteSpace(watermark) ? null : watermark,
            PageNumberFormat = string.IsNullOrWhiteSpace(PageNumberFormat.Text) ? null : PageNumberFormat.Text,
            PageNumber = checked(ReadInt(PageNumberText.Text, "شماره صفحه") + index),
            PageNumberPlacement = (ImageOverlayPlacement)PageNumberPlacementCombo.SelectedIndex,
            PageNumberBackground = (ImageOverlayBackground)PageNumberBackgroundCombo.SelectedIndex,
            PageNumberColor = PageNumberColorText.Text,
            PageNumberBackgroundColor = PageNumberBgColorText.Text,
            PageNumberFontSize = ReadDouble(PageNumberFontText.Text, "اندازه فونت شماره"),
            WatermarkPlacement = (ImageOverlayPlacement)WatermarkPlacementCombo.SelectedIndex,
            WatermarkColor = WatermarkColorText.Text,
            WatermarkFontSize = ReadDouble(WatermarkFontText.Text, "اندازه واترمارک"),
            Masks = mask is null ? [] : [new ImageMask(mask[0], mask[1], mask[2], mask[3], MaskColorText.Text)],
            CopiesPerSheet = ReadInt(CopiesPerSheetText.Text, "تعداد نسخه"),
            GapMm = ReadDouble(GapText.Text, "فاصله"),
            DrawCropMarks = CropMarksCheck.IsChecked == true
        };
    }

    private void ProcessImages_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_imagePaths.Count == 0) throw new InvalidOperationException("ابتدا تصویر انتخاب کنید.");
            var directory = Path.Combine(Path.GetDirectoryName(_imagePaths[0])!, "PrintManager-Edited");
            Directory.CreateDirectory(directory);
            for (var index = 0; index < _imagePaths.Count; index++)
            {
                var source = _imagePaths[index];
                var output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(source)}-edited.png");
                if (File.Exists(output)) output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(source)}-edited-{Guid.NewGuid():N}.png");
                _imageProcessor.Process(source, output, ReadImageOptions(index));
            }
            ImageStatus.Text = $"پردازش {_imagePaths.Count} تصویر انجام شد. خروجی در پوشه PrintManager-Edited ذخیره شد.";
        }
        catch (Exception ex) { ImageStatus.Text = ex.Message; MessageBox.Show(this, ex.Message, "خطا در پردازش تصویر", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void CreateContactSheet_Click(object sender, RoutedEventArgs e)
    {
        string? editedPath = null;
        try
        {
            if (_imagePaths.Count == 0) throw new InvalidOperationException("ابتدا یک تصویر انتخاب کنید.");
            var directory = Path.GetDirectoryName(_imagePaths[0])!;
            editedPath = Path.Combine(Path.GetTempPath(), "PrintManager", "contact-" + Guid.NewGuid().ToString("N") + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(editedPath)!);
            _imageProcessor.Process(_imagePaths[0], editedPath, ReadImageOptions(0));
            var output = Path.Combine(directory, Path.GetFileNameWithoutExtension(_imagePaths[0]) + "-A4-multiple.pdf");
            if (File.Exists(output)) output = Path.Combine(directory, Path.GetFileNameWithoutExtension(output) + "-" + Guid.NewGuid().ToString("N")[..6] + ".pdf");
            _imageProcessor.CreateA4ContactSheet(editedPath, output, ReadInt(CopiesPerSheetText.Text, "تعداد نسخه"),
                ReadDouble(GapText.Text, "فاصله"), CropMarksCheck.IsChecked == true);
            ImageStatus.Text = $"برگ A4 آماده شد: {output}";
        }
        catch (Exception ex) { ImageStatus.Text = ex.Message; MessageBox.Show(this, ex.Message, "ساخت برگ چندتایی", MessageBoxButton.OK, MessageBoxImage.Warning); }
        finally { if (editedPath is not null && File.Exists(editedPath)) File.Delete(editedPath); }
    }

    private static double[]? ParseNumbers(string text, int count, string field)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var values = text.Split(',', StringSplitOptions.TrimEntries).Select(value => ReadDouble(value, field)).ToArray();
        if (values.Length != count) throw new FormatException($"برای «{field}» باید دقیقاً {count} عدد وارد کنید.");
        return values;
    }

    private static IReadOnlyList<NormalizedPoint>? ParsePerspective(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        var points = text.Split(';', StringSplitOptions.TrimEntries).Select(part =>
        {
            var values = ParseNumbers(part, 2, "نقطه پرسپکتیو")!;
            return new NormalizedPoint(values[0], values[1]);
        }).ToArray();
        if (points.Length != 4) throw new FormatException("چهار نقطه را به ترتیب بالا-چپ، بالا-راست، پایین-راست و پایین-چپ وارد کنید.");
        return points;
    }

    private static string GetPersianDate()
    {
        var calendar = new PersianCalendar();
        var now = DateTime.Now;
        return $"{calendar.GetYear(now):0000}/{calendar.GetMonth(now):00}/{calendar.GetDayOfMonth(now):00}";
    }

    private static int ReadInt(string text, string field) =>
        int.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value)
            ? value : throw new FormatException($"«{field}» باید عدد صحیح باشد.");

    private static double ReadDouble(string text, string field) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out var value) && double.IsFinite(value)
            ? value : throw new FormatException($"«{field}» باید عدد معتبر باشد.");

    private static double? ReadNullableDouble(string text, string field) =>
        string.IsNullOrWhiteSpace(text) ? null : ReadDouble(text, field);
}