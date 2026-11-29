using PrintManager.Documents.Files;
using PrintManager.Documents.Images;
using SkiaSharp;
using Xunit;

namespace PrintManager.Documents.Tests;

public sealed class PrintToolsTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "print-manager-tools-" + Guid.NewGuid().ToString("N"));

    public PrintToolsTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void BatchRenamePreviewsAndRenamesWithoutChangingExtensions()
    {
        var first = Path.Combine(_directory, "scan-z.jpg");
        var second = Path.Combine(_directory, "scan-a.jpg");
        File.WriteAllText(first, "one");
        File.WriteAllText(second, "two");
        var service = new BatchRenameService();
        var options = new BatchRenameOptions { Pattern = "page-{number}", StartNumber = 4, NumberDigits = 3 };
        var preview = service.Preview(new[] { first, second }, options);
        Assert.Equal(new[] { "page-004.jpg", "page-005.jpg" }, preview.Select(item => Path.GetFileName(item.TargetPath)));
        service.Rename(new[] { first, second }, options);
        Assert.True(File.Exists(Path.Combine(_directory, "page-004.jpg")));
        Assert.True(File.Exists(Path.Combine(_directory, "page-005.jpg")));
        Assert.False(File.Exists(first));
    }

    [Fact]
    public void BatchRenameRejectsConflictingTargetsBeforeMovingFiles()
    {
        var first = Path.Combine(_directory, "a.txt");
        var second = Path.Combine(_directory, "b.txt");
        File.WriteAllText(first, "a");
        File.WriteAllText(second, "b");
        var service = new BatchRenameService();
        Assert.Throws<IOException>(() => service.Preview(new[] { first, second },
            new BatchRenameOptions { Pattern = "same" }));
        Assert.True(File.Exists(first));
        Assert.True(File.Exists(second));
    }

    [Fact]
    public void ImageProcessingPreservesSourceAndSupportsCropAndScanCleanup()
    {
        var source = Path.Combine(_directory, "source.png");
        var output = Path.Combine(_directory, "edited.png");
        using (var bitmap = new SKBitmap(100, 80))
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(new SKColor(230, 230, 230));
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Create(source);
            data!.SaveTo(stream);
        }
        var original = File.ReadAllBytes(source);
        new ImageProcessingService().Process(source, output, new ImageProcessingOptions
        {
            Crop = new NormalizedRectangle(0.1, 0.1, 0.5, 0.5),
            CleanScan = true,
            CleanScanThreshold = 190
        });
        Assert.Equal(original, File.ReadAllBytes(source));
        using var result = SKBitmap.Decode(output);
        Assert.NotNull(result);
        Assert.Equal(50, result!.Width);
        Assert.Equal(40, result.Height);
        Assert.Equal(SKColors.White, result.GetPixel(10, 10));
    }

    [Fact]
    public void DpiEstimateReflectsPhysicalOutputSize()
    {
        Assert.Equal(300, ImageProcessingService.EstimateDpi(300, 600, 25.4, 50.8));
    }


    [Fact]
    public void ImageProcessingResizesToExactMillimetreDimensionsAtPrintResolution()
    {
        var source = Path.Combine(_directory, "size-source.png");
        var output = Path.Combine(_directory, "size-output.png");
        using (var bitmap = new SKBitmap(300, 200))
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Create(source);
            data!.SaveTo(stream);
        }
        new ImageProcessingService().Process(source, output, new ImageProcessingOptions { OutputWidthMm = 25.4, OutputHeightMm = 12.7 });
        using var result = SKBitmap.Decode(output);
        Assert.NotNull(result);
        Assert.Equal(300, result!.Width);
        Assert.Equal(150, result.Height);
    }

    [Fact]
    public void CreatesA4ContactSheetWithRequestedCopies()
    {
        var source = Path.Combine(_directory, "contact.png");
        var output = Path.Combine(_directory, "contact.pdf");
        using (var bitmap = new SKBitmap(200, 120))
        {
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(SKColors.White);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Create(source);
            data!.SaveTo(stream);
        }
        new ImageProcessingService().CreateA4ContactSheet(source, output, 6, 3, true);
        using var pdf = UglyToad.PdfPig.PdfDocument.Open(output);
        Assert.Equal(1, pdf.NumberOfPages);
    }


    [Fact]
    public void CreatesA4ContactSheetFromMultipleImagesAndRepeatsEachImage()
    {
        var first = Path.Combine(_directory, "first.png");
        var second = Path.Combine(_directory, "second.png");
        var output = Path.Combine(_directory, "multiple-contact.pdf");
        foreach (var (path, color) in new[] { (first, SKColors.Red), (second, SKColors.Blue) })
        {
            using var bitmap = new SKBitmap(120, 80);
            using var canvas = new SKCanvas(bitmap);
            canvas.Clear(color);
            using var image = SKImage.FromBitmap(bitmap);
            using var data = image.Encode(SKEncodedImageFormat.Png, 100);
            using var stream = File.Create(path);
            data!.SaveTo(stream);
        }

        new ImageProcessingService().CreateA4ContactSheet(new[] { first, second }, output, 2, 4, true);

        using var pdf = UglyToad.PdfPig.PdfDocument.Open(output);
        Assert.Equal(1, pdf.NumberOfPages);
        Assert.True(new FileInfo(output).Length > 0);
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
