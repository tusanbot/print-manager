using PrintManager.Core.Printing;
using Xunit;

namespace PrintManager.Core.Tests;

public sealed class PrintJobRequestTests
{
    [Fact]
    public void DefaultsToAllPagesWhenSelectionIsNullOrEmpty()
    {
        var all = new PrintJobRequest { DocumentPath = "sample.pdf", DocumentPageCount = 3 };
        var empty = all with { SelectedPages = Array.Empty<int>() };

        Assert.Equal(new[] { 1, 2, 3 }, all.Validate());
        Assert.Equal(new[] { 1, 2, 3 }, empty.Validate());
    }

    [Fact]
    public void PreservesExplicitPageOrder()
    {
        var request = new PrintJobRequest
        {
            DocumentPath = "sample.pdf",
            DocumentPageCount = 5,
            SelectedPages = new[] { 4, 1, 3 }
        };

        Assert.Equal(new[] { 4, 1, 3 }, request.Validate());
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void RejectsMissingDocumentPath(string path)
    {
        var request = new PrintJobRequest { DocumentPath = path, DocumentPageCount = 1 };

        Assert.Throws<ArgumentException>(request.Validate);
    }

    [Fact]
    public void RejectsPageNumbersOutsideDocument()
    {
        var request = new PrintJobRequest
        {
            DocumentPath = "sample.pdf",
            DocumentPageCount = 3,
            SelectedPages = new[] { 1, 4 }
        };

        Assert.Throws<ArgumentOutOfRangeException>(request.Validate);
    }

    [Fact]
    public void RejectsDuplicatePageNumbers()
    {
        var request = new PrintJobRequest
        {
            DocumentPath = "sample.pdf",
            DocumentPageCount = 3,
            SelectedPages = new[] { 2, 2 }
        };

        Assert.Throws<ArgumentException>(request.Validate);
    }
}
