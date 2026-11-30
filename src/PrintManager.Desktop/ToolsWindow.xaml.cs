using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using OpenFileDialog = Microsoft.Win32.OpenFileDialog;
using MessageBox = System.Windows.MessageBox;
using PrintManager.Documents.Files;
using PrintManager.Documents.Images;
using PrintManager.Documents.Pdf;

namespace PrintManager.Desktop;

public partial class ToolsWindow : Window
{
    private readonly BatchRenameService _renamer = new();
    private readonly ImageProcessingService _imageProcessor = new();
    private readonly PdfOverlayService _pdfOverlay = new();
    private string? _pdfOverlaySource;
    private readonly List<string> _renamePaths = [];
    private readonly List<string> _imagePaths = [];
    private IReadOnlyList<RenamePreview> _renamePreview = [];
    private readonly List<NormalizedPoint> _perspectivePoints = [];

    public ToolsWindow() => InitializeComponent();

    private void ChooseRenameFiles_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog { Title = "انتخاب فایل برای تغییر نام", Multiselect = true, CheckFileExists = true };
        if (dialog.ShowDialog(this) != true) return;
        _renamePaths.Clear();
        _renamePaths.AddRange(dialog.FileNames);
        RenameNewName.Clear();
        RenameList.ItemsSource = _renamePaths.Select(Path.GetFileName).ToArray();
        _renamePreview = [];
        RenameStatus.Text = $"{_renamePaths.Count} فایل انتخاب شد.";
    }

    private BatchRenameOptions ReadRenameOptions()
    {
        var name = RenameNewName.Text.Trim();
        if (string.IsNullOrWhiteSpace(name))
            throw new ArgumentException("نام جدید را وارد کنید.");
        var pattern = _renamePaths.Count > 1 ? name + "-{number}" : name;
        return new BatchRenameOptions
        {
            Pattern = pattern,
            StartNumber = ReadInt(RenameStart.Text, "شماره شروع"),
            NumberDigits = ReadInt(RenameDigits.Text, "تعداد رقم"),
            PreserveExtension = PreserveExtension.IsChecked == true
        };
    }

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
        ProcessedPreviewImage.Source = null;
        ImageFilesList.ItemsSource = _imagePaths.Select(Path.GetFileName).ToArray();
        if (ImageFilesList.Items.Count > 0) ImageFilesList.SelectedIndex = 0;
        ImageStatus.Text = $"{_imagePaths.Count} تصویر انتخاب شد.";
    }

    private void ImageFilesList_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
    {
        if (ImageFilesList.SelectedIndex < 0 || ImageFilesList.SelectedIndex >= _imagePaths.Count) return;
        try
        {
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(_imagePaths[ImageFilesList.SelectedIndex], UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            SourcePreviewImage.Source = bitmap;
            ProcessedPreviewImage.Source = null;
            ClearPerspectivePoints();
            PerspectivePointStatus.Text = "چهار گوشه را روی پیش‌نمایش انتخاب کنید: بالا-چپ، بالا-راست، پایین-راست، پایین-چپ.";
        }
        catch (Exception ex)
        {
            SourcePreviewImage.Source = null;
            PerspectivePointStatus.Text = $"پیش‌نمایش تصویر بارگذاری نشد: {ex.Message}";
        }
    }

    private void PerspectiveOverlayCanvas_MouseLeftButtonDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
    {
        if (SourcePreviewImage.Source is not BitmapSource source ||
            PerspectiveOverlayCanvas.ActualWidth <= 0 || PerspectiveOverlayCanvas.ActualHeight <= 0)
            return;

        if (_perspectivePoints.Count == 4) ClearPerspectivePoints();

        var scale = Math.Min(
            PerspectiveOverlayCanvas.ActualWidth / source.PixelWidth,
            PerspectiveOverlayCanvas.ActualHeight / source.PixelHeight);
        var renderedWidth = source.PixelWidth * scale;
        var renderedHeight = source.PixelHeight * scale;
        var offsetX = (PerspectiveOverlayCanvas.ActualWidth - renderedWidth) / 2;
        var offsetY = (PerspectiveOverlayCanvas.ActualHeight - renderedHeight) / 2;
        var position = e.GetPosition(PerspectiveOverlayCanvas);
        var x = (position.X - offsetX) / renderedWidth;
        var y = (position.Y - offsetY) / renderedHeight;
        if (x is < 0 or > 1 || y is < 0 or > 1)
        {
            PerspectivePointStatus.Text = "نقطه باید روی خود تصویر و داخل محدوده سند باشد.";
            return;
        }

        _perspectivePoints.Add(new NormalizedPoint(x, y));
        DrawPerspectiveMarkers();
        PerspectiveText.Text = string.Join(";", _perspectivePoints.Select(point =>
            $"{point.X.ToString("0.#####", CultureInfo.InvariantCulture)},{point.Y.ToString("0.#####", CultureInfo.InvariantCulture)}"));
        PerspectivePointStatus.Text = _perspectivePoints.Count switch
        {
            1 => "نقطه ۱ از ۴ ثبت شد؛ گوشه بالا-راست را انتخاب کنید.",
            2 => "نقطه ۲ از ۴ ثبت شد؛ گوشه پایین-راست را انتخاب کنید.",
            3 => "نقطه ۳ از ۴ ثبت شد؛ گوشه پایین-چپ را انتخاب کنید.",
            _ => "هر چهار گوشه ثبت شد. با پردازش تصویر، پرسپکتیو اصلاح می‌شود."
        };
        e.Handled = true;
    }

    private void DrawPerspectiveMarkers()
    {
        PerspectiveOverlayCanvas.Children.Clear();
        if (SourcePreviewImage.Source is not BitmapSource source) return;
        var scale = Math.Min(
            PerspectiveOverlayCanvas.ActualWidth / source.PixelWidth,
            PerspectiveOverlayCanvas.ActualHeight / source.PixelHeight);
        var width = source.PixelWidth * scale;
        var height = source.PixelHeight * scale;
        var left = (PerspectiveOverlayCanvas.ActualWidth - width) / 2;
        var top = (PerspectiveOverlayCanvas.ActualHeight - height) / 2;
        var points = _perspectivePoints.Select(point => new System.Windows.Point(
            left + point.X * width, top + point.Y * height)).ToArray();

        if (points.Length > 1)
        {
            var line = new System.Windows.Shapes.Polyline
            {
                Stroke = System.Windows.Media.Brushes.LimeGreen,
                StrokeThickness = 2,
                Points = new PointCollection(points)
            };
            if (points.Length == 4) line.Points.Add(points[0]);
            PerspectiveOverlayCanvas.Children.Add(line);
        }

        for (var index = 0; index < points.Length; index++)
        {
            var marker = new System.Windows.Shapes.Ellipse
            {
                Width = 13,
                Height = 13,
                Fill = System.Windows.Media.Brushes.Yellow,
                Stroke = System.Windows.Media.Brushes.Black,
                StrokeThickness = 1.5,
                ToolTip = $"گوشه {index + 1}"
            };
            Canvas.SetLeft(marker, points[index].X - marker.Width / 2);
            Canvas.SetTop(marker, points[index].Y - marker.Height / 2);
            PerspectiveOverlayCanvas.Children.Add(marker);
        }
    }

    private void ClearPerspectivePoints_Click(object sender, RoutedEventArgs e)
    {
        ClearPerspectivePoints();
        PerspectivePointStatus.Text = "نقاط پاک شدند؛ چهار گوشه را دوباره انتخاب کنید.";
    }

    private void ClearPerspectivePoints()
    {
        _perspectivePoints.Clear();
        PerspectiveOverlayCanvas.Children.Clear();
        PerspectiveText.Clear();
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

    private void PreviewImageChanges_Click(object sender, RoutedEventArgs e)
    {
        string? previewPath = null;
        try
        {
            if (ImageFilesList.SelectedIndex < 0 || ImageFilesList.SelectedIndex >= _imagePaths.Count)
                throw new InvalidOperationException("ابتدا یک تصویر را انتخاب کنید.");
            previewPath = Path.Combine(Path.GetTempPath(), "PrintManager", "Preview", Guid.NewGuid().ToString("N") + ".png");
            Directory.CreateDirectory(Path.GetDirectoryName(previewPath)!);
            _imageProcessor.Process(_imagePaths[ImageFilesList.SelectedIndex], previewPath,
                ReadImageOptions(ImageFilesList.SelectedIndex));
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.UriSource = new Uri(previewPath, UriKind.Absolute);
            bitmap.EndInit();
            bitmap.Freeze();
            ProcessedPreviewImage.Source = bitmap;
            ImageStatus.Text = "پیش‌نمایش تغییرات آماده شد؛ فایل اصلی بدون تغییر است.";
        }
        catch (Exception ex)
        {
            ProcessedPreviewImage.Source = null;
            ImageStatus.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "خطا در پیش‌نمایش", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            if (previewPath is not null)
                try { if (File.Exists(previewPath)) File.Delete(previewPath); } catch (IOException) { }
        }
    }

    private void ProcessImages_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_imagePaths.Count == 0) throw new InvalidOperationException("ابتدا تصویر انتخاب کنید.");
            var directory = Path.Combine(Path.GetDirectoryName(_imagePaths[0])!, "PrintManager-Edited");
            Directory.CreateDirectory(directory);
            string? firstOutput = null;
            for (var index = 0; index < _imagePaths.Count; index++)
            {
                var source = _imagePaths[index];
                var output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(source)}-edited.png");
                if (File.Exists(output)) output = Path.Combine(directory, $"{Path.GetFileNameWithoutExtension(source)}-edited-{Guid.NewGuid():N}.png");
                _imageProcessor.Process(source, output, ReadImageOptions(index));
                if (index == 0) firstOutput = output;
            }
            if (firstOutput is not null && File.Exists(firstOutput))
            {
                var bitmap = new BitmapImage();
                bitmap.BeginInit();
                bitmap.CacheOption = BitmapCacheOption.OnLoad;
                bitmap.UriSource = new Uri(firstOutput, UriKind.Absolute);
                bitmap.EndInit();
                bitmap.Freeze();
                ProcessedPreviewImage.Source = bitmap;
            }
            ImageStatus.Text = $"پردازش {_imagePaths.Count} تصویر انجام شد. خروجی در پوشه PrintManager-Edited ذخیره شد.";
        }
        catch (Exception ex) { ImageStatus.Text = ex.Message; MessageBox.Show(this, ex.Message, "خطا در پردازش تصویر", MessageBoxButton.OK, MessageBoxImage.Warning); }
    }

    private void CreateContactSheet_Click(object sender, RoutedEventArgs e)
    {
        var editedPaths = new List<string>();
        try
        {
            if (_imagePaths.Count == 0) throw new InvalidOperationException("ابتدا حداقل یک تصویر انتخاب کنید.");
            var directory = Path.Combine(Path.GetDirectoryName(_imagePaths[0])!, "PrintManager-Edited");
            Directory.CreateDirectory(directory);
            for (var index = 0; index < _imagePaths.Count; index++)
            {
                var editedPath = Path.Combine(Path.GetTempPath(), "PrintManager",
                    "contact-" + Guid.NewGuid().ToString("N") + ".png");
                Directory.CreateDirectory(Path.GetDirectoryName(editedPath)!);
                _imageProcessor.Process(_imagePaths[index], editedPath, ReadImageOptions(index));
                editedPaths.Add(editedPath);
            }

            var output = Path.Combine(directory, Path.GetFileNameWithoutExtension(_imagePaths[0]) + "-A4-contact-sheet.pdf");
            if (File.Exists(output))
                output = Path.Combine(directory, Path.GetFileNameWithoutExtension(output) + "-" + Guid.NewGuid().ToString("N")[..6] + ".pdf");
            var copies = ReadInt(CopiesPerSheetText.Text, "تعداد نسخه");
            _imageProcessor.CreateA4ContactSheet(editedPaths, output, copies,
                ReadDouble(GapText.Text, "فاصله"), CropMarksCheck.IsChecked == true);
            ImageStatus.Text = $"برگ A4 از {_imagePaths.Count} تصویر و {checked(_imagePaths.Count * copies)} جایگاه ساخته شد: {output}";
        }
        catch (Exception ex)
        {
            ImageStatus.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "ساخت برگ چندتایی", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            foreach (var path in editedPaths)
                if (File.Exists(path)) File.Delete(path);
        }
    }

    private void ChoosePdfOverlay_Click(object sender, RoutedEventArgs e)
    {
        var dialog = new OpenFileDialog
        {
            Title = "انتخاب فایل PDF",
            Filter = "اسناد PDF|*.pdf",
            Multiselect = false,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != true) return;
        _pdfOverlaySource = dialog.FileName;
        PdfOverlaySourceText.Text = _pdfOverlaySource;
        PdfOverlayStatus.Text = "فایل آماده پردازش است؛ فایل اصلی بدون تغییر باقی می‌ماند.";
    }

    private void ApplyPdfOverlay_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(_pdfOverlaySource))
                throw new InvalidOperationException("ابتدا یک فایل PDF انتخاب کنید.");

            int? startNumber = string.IsNullOrWhiteSpace(PdfOverlayStartText.Text)
                ? null : ReadInt(PdfOverlayStartText.Text, "شماره شروع");
            var watermark = PdfOverlayWatermarkText.Text.Replace(
                "{date-shamsi}", GetPersianDate(), StringComparison.Ordinal);
            var maskValues = ParseNumbers(PdfOverlayMaskText.Text, 4, "ماسک PDF");
            var options = new PdfOverlayOptions
            {
                StartingPageNumber = startNumber,
                PageNumberFormat = PdfOverlayFormatText.Text,
                PageNumberPlacement = (PdfOverlayPlacement)PdfOverlayPlacementCombo.SelectedIndex,
                PageNumberFontSize = ReadDouble(PdfOverlayFontSizeText.Text, "اندازه شماره"),
                PageNumberColor = PdfOverlayColorText.Text,
                WatermarkText = string.IsNullOrWhiteSpace(watermark) ? null : watermark,
                WatermarkPlacement = (PdfOverlayPlacement)PdfOverlayWatermarkPlacementCombo.SelectedIndex,
                WatermarkFontSize = ReadDouble(PdfOverlayWatermarkFontText.Text, "اندازه واترمارک"),
                WatermarkColor = PdfOverlayWatermarkColorText.Text,
                Masks = maskValues is null ? [] :
                [
                    new PdfNormalizedMask(maskValues[0], maskValues[1], maskValues[2], maskValues[3],
                        PdfOverlayMaskColorText.Text)
                ]
            };

            var directory = Path.GetDirectoryName(_pdfOverlaySource)!;
            var name = Path.GetFileNameWithoutExtension(_pdfOverlaySource);
            var output = Path.Combine(directory, name + "-edited-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".pdf");
            _pdfOverlay.Apply(_pdfOverlaySource, output, options);
            PdfOverlayStatus.Text = $"نسخه جدید PDF ساخته شد؛ {_pdfOverlaySource} تغییر نکرد.\n{output}";
            MessageBox.Show(this, $"فایل آماده شد:\n{output}", "پردازش PDF", MessageBoxButton.OK, MessageBoxImage.Information);
        }
        catch (Exception ex)
        {
            PdfOverlayStatus.Text = ex.Message;
            MessageBox.Show(this, ex.Message, "خطا در پردازش PDF", MessageBoxButton.OK, MessageBoxImage.Warning);
        }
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