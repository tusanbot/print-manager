using PdfPigDocument = UglyToad.PdfPig.PdfDocument;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PrintManager.Documents.Images;
using SkiaSharp;
using Xunit;

namespace PrintManager.Documents.Tests;

public sealed class ImageEngineTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"print-manager-images-{Guid.NewGuid():N}");
    private readonly ImageDocumentInspector _inspector = new();
    private readonly ImageImportService _importer;
    private readonly ImagePdfConverter _converter = new();

    public ImageEngineTests()
    {
        Directory.CreateDirectory(_directory);
        _importer = new ImageImportService(_inspector);
    }

    [Theory]
    [InlineData("photo.jpg", 320, 180, SKEncodedImageFormat.Jpeg)]
    [InlineData("photo.png", 640, 480, SKEncodedImageFormat.Png)]
    public async Task InspectsSupportedImagesAndRecordsFingerprint(
        string fileName, int width, int height, SKEncodedImageFormat format)
    {
        var path = CreateImage(fileName, width, height, format);

        var document = await _inspector.InspectAsync(path);

        Assert.Equal(fileName, document.FileName);
        Assert.Equal(width, document.WidthPixels);
        Assert.Equal(height, document.HeightPixels);
        Assert.Equal(new FileInfo(path).Length, document.SizeBytes);
        Assert.Equal(64, document.Sha256.Length);
        Assert.Equal(0, document.ImportOrder);
    }

    [Fact]
    public async Task RejectsUnsupportedAndMismatchedImageFiles()
    {
        var unsupported = Path.Combine(_directory, "photo.gif");
        await File.WriteAllBytesAsync(unsupported, new byte[] { 1, 2, 3 });
        await Assert.ThrowsAsync<NotSupportedException>(() => _inspector.InspectAsync(unsupported));

        var mismatched = Path.Combine(_directory, "not-really-a-png.png");
        await File.WriteAllTextAsync(mismatched, "not an image");
        await Assert.ThrowsAsync<InvalidDataException>(() => _inspector.InspectAsync(mismatched));
    }

    [Fact]
    public async Task ImportsMultipleImagesInInputOrderAndSupportsReordering()
    {
        var first = CreateImage("first.png", 100, 80, SKEncodedImageFormat.Png);
        var second = CreateImage("second.jpg", 200, 80, SKEncodedImageFormat.Jpeg);
        var third = CreateImage("third.png", 300, 80, SKEncodedImageFormat.Png);

        var imported = await _importer.ImportAsync(new[] { first, second, third });
        var reordered = ImageImportService.Reorder(imported, new[] { imported[2].Id, imported[0].Id, imported[1].Id });

        Assert.Equal(new[] { "third.png", "first.png", "second.jpg" }, reordered.Select(item => item.FileName));
        Assert.Equal(new[] { 0, 1, 2 }, reordered.Select(item => item.ImportOrder));
    }

    [Fact]
    public async Task ConvertsImagesToPdfInSelectedOrderWithoutChangingSources()
    {
        var first = CreateImage("first.png", 200, 100, SKEncodedImageFormat.Png);
        var second = CreateImage("second.png", 400, 100, SKEncodedImageFormat.Png);
        var imported = await _importer.ImportAsync(new[] { first, second });
        var originalFirst = await File.ReadAllBytesAsync(first);
        var originalSecond = await File.ReadAllBytesAsync(second);
        var output = Path.Combine(_directory, "images.pdf");

        _converter.ConvertToPdf(
            ImageImportService.Reorder(imported, new[] { imported[1].Id, imported[0].Id }),
            output);

        using var pdf = PdfPigDocument.Open(output);
        Assert.Equal(2, pdf.NumberOfPages);
        Assert.InRange(Math.Abs(pdf.GetPage(1).Width - 300), 0, 0.5);
        Assert.InRange(Math.Abs(pdf.GetPage(2).Width - 150), 0, 0.5);
        Assert.Equal(originalFirst, await File.ReadAllBytesAsync(first));
        Assert.Equal(originalSecond, await File.ReadAllBytesAsync(second));
    }

    [Fact]
    public async Task AppliesConfigurableNumberingToEveryOutputPage()
    {
        var source = CreateImage("numbered.png", 800, 600, SKEncodedImageFormat.Png);
        var imported = await _importer.ImportAsync(new[] { source });
        var output = Path.Combine(_directory, "numbered.pdf");

        _converter.ConvertToPdf(imported, output, new ImagePdfOptions
        {
            Numbering = new ImageNumberingOptions
            {
                Enabled = true,
                StartNumber = 7,
                Increment = 2,
                MinimumDigits = 3,
                Prefix = "IMG-",
                Placement = ImageNumberPlacement.TopLeft,
                FontSizePoints = 20,
                MarginPoints = 20,
                TextColor = "#112233",
                BackgroundColor = "#FFFFFF"
            }
        });

        Assert.Equal(1, GetPageCount(output));
    }

    [Fact]
    public async Task RejectsInvalidNumberingConfiguration()
    {
        var source = CreateImage("source.png", 400, 300, SKEncodedImageFormat.Png);
        var imported = await _importer.ImportAsync(new[] { source });
        var output = Path.Combine(_directory, "invalid.pdf");

        Assert.Throws<ArgumentOutOfRangeException>(() => _converter.ConvertToPdf(
            imported, output,
            new ImagePdfOptions { Numbering = new ImageNumberingOptions { Enabled = true, Increment = 0 } }));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public async Task RejectsSourceChangedAfterImport()
    {
        var source = CreateImage("changed.png", 300, 200, SKEncodedImageFormat.Png);
        var imported = await _importer.ImportAsync(new[] { source });
        CreateImage("changed.png", 500, 200, SKEncodedImageFormat.Png);
        var output = Path.Combine(_directory, "changed-output.pdf");

        Assert.Throws<IOException>(() => _converter.ConvertToPdf(imported, output));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public async Task RefusesToOverwriteExistingPdf()
    {
        var source = CreateImage("source.png", 300, 200, SKEncodedImageFormat.Png);
        var imported = await _importer.ImportAsync(new[] { source });
        var output = Path.Combine(_directory, "existing.pdf");
        using (var pdf = new PdfDocument())
        {
            pdf.AddPage();
            pdf.Save(output);
        }

        Assert.Throws<IOException>(() => _converter.ConvertToPdf(imported, output));
        Assert.Equal(1, GetPageCount(output));
    }

    private string CreateImage(string fileName, int width, int height, SKEncodedImageFormat format)
    {
        var path = Path.Combine(_directory, fileName);
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
            canvas.Clear(SKColors.White);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 100);
        Assert.NotNull(data);
        using var stream = File.Create(path);
        data!.SaveTo(stream);
        return path;
    }

    private static int GetPageCount(string path)
    {
        using var pdf = PdfPigDocument.Open(path);
        return pdf.NumberOfPages;
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
