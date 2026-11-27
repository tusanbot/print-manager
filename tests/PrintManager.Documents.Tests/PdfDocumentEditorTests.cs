using PdfSharp.Drawing;
using PdfSharp.Pdf;
using PrintManager.Documents.Pdf;
using Xunit;

namespace PrintManager.Documents.Tests;

public sealed class PdfDocumentEditorTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), $"print-manager-{Guid.NewGuid():N}");
    private readonly PdfDocumentEditor _editor = new();

    public PdfDocumentEditorTests()
    {
        Directory.CreateDirectory(_directory);
    }

    [Fact]
    public void ExtractsSelectedPagesInRequestedOrderAndPreservesSource()
    {
        var source = CreatePdf("source.pdf", 4);
        var originalBytes = File.ReadAllBytes(source);
        var output = Path.Combine(_directory, "extracted.pdf");

        _editor.ExtractPages(source, new[] { 4, 2 }, output);

        Assert.Equal(2, GetPageCount(output));
        Assert.Equal(new[] { 400d, 200d }, GetPageWidths(output));
        Assert.Equal(originalBytes, File.ReadAllBytes(source));
    }

    [Fact]
    public void RemovesSelectedPages()
    {
        var source = CreatePdf("source.pdf", 5);
        var output = Path.Combine(_directory, "removed.pdf");

        _editor.RemovePages(source, new[] { 2, 4 }, output);

        Assert.Equal(3, GetPageCount(output));
    }

    [Fact]
    public void ReordersAllPages()
    {
        var source = CreatePdf("source.pdf", 3);
        var output = Path.Combine(_directory, "reordered.pdf");

        _editor.ReorderPages(source, new[] { 3, 2, 1 }, output);

        Assert.Equal(3, GetPageCount(output));
    }

    [Fact]
    public void MergesMultipleDocuments()
    {
        var first = CreatePdf("first.pdf", 2);
        var second = CreatePdf("second.pdf", 3);
        var output = Path.Combine(_directory, "merged.pdf");

        _editor.Merge(new[] { first, second }, output);

        Assert.Equal(5, GetPageCount(output));
    }

    [Fact]
    public void RefusesToOverwriteAnExistingOutput()
    {
        var source = CreatePdf("source.pdf", 2);
        var output = CreatePdf("existing.pdf", 1);

        Assert.Throws<IOException>(() => _editor.ExtractPages(source, new[] { 1 }, output));
        Assert.Equal(1, GetPageCount(output));
    }

    [Fact]
    public void RefusesToReplaceTheSourceFile()
    {
        var source = CreatePdf("source.pdf", 2);

        Assert.Throws<IOException>(() => _editor.ExtractPages(source, new[] { 1 }, source));
        Assert.Equal(2, GetPageCount(source));
    }

    [Fact]
    public void RejectsAnInvalidReorderSequence()
    {
        var source = CreatePdf("source.pdf", 3);
        var output = Path.Combine(_directory, "invalid.pdf");

        Assert.Throws<ArgumentException>(() => _editor.ReorderPages(source, new[] { 1, 1, 3 }, output));
        Assert.False(File.Exists(output));
    }

    [Fact]
    public void RejectsRemovingEveryPage()
    {
        var source = CreatePdf("source.pdf", 2);
        var output = Path.Combine(_directory, "empty.pdf");

        Assert.Throws<ArgumentException>(() => _editor.RemovePages(source, new[] { 1, 2 }, output));
        Assert.False(File.Exists(output));
    }

    private string CreatePdf(string name, int pageCount)
    {
        var path = Path.Combine(_directory, name);
        using var document = new PdfDocument();
        for (var i = 0; i < pageCount; i++)
        {
            var page = document.AddPage();
            page.Width = XUnit.FromPoint((i + 1) * 100);
            page.Height = XUnit.FromPoint(500);
        }
        document.Save(path);
        return path;
    }

    private static int GetPageCount(string path)
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(path);
        return document.NumberOfPages;
    }

    private static double[] GetPageWidths(string path)
    {
        using var document = UglyToad.PdfPig.PdfDocument.Open(path);
        return Enumerable.Range(1, document.NumberOfPages)
            .Select(pageNumber => document.GetPage(pageNumber).Width)
            .ToArray();
    }

    public void Dispose()
    {
        if (Directory.Exists(_directory))
            Directory.Delete(_directory, recursive: true);
    }
}
