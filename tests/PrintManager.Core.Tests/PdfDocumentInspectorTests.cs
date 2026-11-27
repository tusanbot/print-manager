using PrintManager.Documents.Pdf;
using Xunit;

namespace PrintManager.Core.Tests;

public sealed class PdfDocumentInspectorTests
{
    private readonly PdfDocumentInspector _inspector = new();

    [Fact]
    public async Task RejectsNonPdfFilesBeforeReadingThem()
    {
        await Assert.ThrowsAsync<NotSupportedException>(() =>
            _inspector.InspectAsync("notes.txt"));
    }

    [Fact]
    public async Task ReportsMissingPdfFile()
    {
        var path = Path.Combine(Path.GetTempPath(), $"{Guid.NewGuid():N}.pdf");

        await Assert.ThrowsAsync<FileNotFoundException>(() =>
            _inspector.InspectAsync(path));
    }

    [Fact]
    public async Task RejectsBlankPath()
    {
        await Assert.ThrowsAsync<ArgumentException>(() =>
            _inspector.InspectAsync(" "));
    }
}
