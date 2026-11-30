using PdfSharp.Pdf;
using PrintManager.Documents.Pdf;
using PrintManager.Documents.Rendering;
using SkiaSharp;
using Xunit;

namespace PrintManager.Documents.Tests;

public sealed class PdfOverlayTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "print-manager-pdf-overlay-" + Guid.NewGuid().ToString("N"));

    public PdfOverlayTests() => Directory.CreateDirectory(_directory);

    [Fact]
    public void AddsPageNumbersAndWatermarkWithoutRasterizingOrChangingSource()
    {
        var source = Path.Combine(_directory, "source.pdf");
        var output = Path.Combine(_directory, "output.pdf");
        using (var document = new PdfDocument())
        {
            for (var index = 0; index < 2; index++)
            {
                var page = document.AddPage();
            }
            document.Save(source);
        }

        var original = File.ReadAllBytes(source);
        new PdfOverlayService().Apply(source, output, new PdfOverlayOptions
        {
            StartingPageNumber = 7,
            PageNumberFormat = "Page {page} / {total}",
            PageNumberPlacement = PdfOverlayPlacement.BottomRight,
            WatermarkText = "ARCHIVE COPY",
            WatermarkPlacement = PdfOverlayPlacement.Center,
            Masks = [new PdfNormalizedMask(0.1, 0.1, 0.2, 0.08, "#FFFFFF")]
        });

        Assert.Equal(original, File.ReadAllBytes(source));
        using var result = UglyToad.PdfPig.PdfDocument.Open(output);
        Assert.Equal(2, result.NumberOfPages);
        Assert.Contains("Page 7 / 2", result.GetPage(1).Text);
        Assert.Contains("Page 8 / 2", result.GetPage(2).Text);
        Assert.Contains("ARCHIVE COPY", result.GetPage(1).Text);
    }

    [Fact]
    public void ShapesPersianTextIntoAVisiblePngOverlay()
    {
        var rendered = PersianTextRenderer.RenderPng("صفحه ۱۲ از ۲۰", SKColors.Black, 18);
        Assert.True(rendered.Width > 0);
        Assert.True(rendered.Height > 0);
        Assert.True(rendered.PngBytes.Length > 100);
        Assert.Equal(0x89, rendered.PngBytes[0]);
    }

    [Fact]
    public void RejectsOutputThatWouldOverwriteSource()
    {
        var source = Path.Combine(_directory, "source.pdf");
        using (var document = new PdfDocument())
        {
            document.AddPage();
            document.Save(source);
        }

        Assert.Throws<IOException>(() => new PdfOverlayService().Apply(source, source, new PdfOverlayOptions()));
    }

    [Fact]
    public void RejectsMasksOutsidePageBounds()
    {
        var source = Path.Combine(_directory, "source.pdf");
        var output = Path.Combine(_directory, "output.pdf");
        using (var document = new PdfDocument())
        {
            document.AddPage();
            document.Save(source);
        }

        Assert.Throws<ArgumentOutOfRangeException>(() => new PdfOverlayService().Apply(source, output,
            new PdfOverlayOptions { Masks = [new PdfNormalizedMask(0.8, 0.8, 0.4, 0.4)] }));
        Assert.False(File.Exists(output));
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory)) Directory.Delete(_directory, true);
    }
}
