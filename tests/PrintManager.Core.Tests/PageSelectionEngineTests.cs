using PrintManager.Core.PageSelection;
using Xunit;

namespace PrintManager.Core.Tests;

public sealed class PageSelectionEngineTests
{
    [Fact]
    public void SelectsAllPagesInNaturalOrderByDefault()
    {
        Assert.Equal(new[] { 1, 2, 3, 4, 5 }, PageSelectionEngine.Select(5));
    }

    [Fact]
    public void SelectsEvenPagesInReverseOrder()
    {
        var result = PageSelectionEngine.Select(13, new PageSelectionRequest
        {
            Parity = PageParity.Even,
            Reverse = true
        });

        Assert.Equal(new[] { 12, 10, 8, 6, 4, 2 }, result);
    }

    [Fact]
    public void AppliesParityInsideOneRange()
    {
        var result = PageSelectionEngine.Select(120, new PageSelectionRequest
        {
            Ranges = new[] { new PageRange(5, 100) },
            Parity = PageParity.Odd
        });

        Assert.Equal(Enumerable.Range(5, 96).Where(p => p % 2 == 1), result);
    }

    [Fact]
    public void UnionsMultipleOverlappingRangesWithoutDuplicates()
    {
        var result = PageSelectionEngine.Select(20, new PageSelectionRequest
        {
            Ranges = new[] { new PageRange(1, 5), new PageRange(4, 8), new PageRange(15, 16) }
        });

        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 15, 16 }, result);
    }

    [Fact]
    public void ReversesAfterRangeUnionAndParity()
    {
        var result = PageSelectionEngine.Select(20, new PageSelectionRequest
        {
            Ranges = new[] { new PageRange(1, 6), new PageRange(10, 14) },
            Parity = PageParity.Even,
            Reverse = true
        });

        Assert.Equal(new[] { 14, 12, 10, 6, 4, 2 }, result);
    }

    [Fact]
    public void EmptyDocumentReturnsNoPages()
    {
        Assert.Empty(PageSelectionEngine.Select(0));
    }

    [Fact]
    public void RejectsRangeOutsideDocument()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            PageSelectionEngine.Select(10, new PageSelectionRequest
            {
                Ranges = new[] { new PageRange(5, 11) }
            }));
    }

    [Fact]
    public void RejectsInvalidPageRange()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageRange(0, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => new PageRange(5, 4));
    }
}


public sealed class PrintLayoutOptionsTests
{
    [Fact]
    public void DefaultsToA4PortraitFitSinglePageAndOneCopy()
    {
        var options = new PrintManager.Core.Printing.PrintLayoutOptions();

        Assert.Equal(PrintManager.Core.Printing.PaperSize.A4, options.PaperSize);
        Assert.Equal(PrintManager.Core.Printing.PageOrientation.Portrait, options.Orientation);
        Assert.Equal(PrintManager.Core.Printing.PageScaleMode.Fit, options.ScaleMode);
        Assert.Equal(PrintManager.Core.Printing.PagesPerSheet.One, options.PagesPerSheet);
        Assert.Equal(1, options.Copies);
        options.Validate();
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1000)]
    public void RejectsCopyCountsOutsideSupportedRange(int copies)
    {
        var options = new PrintManager.Core.Printing.PrintLayoutOptions { Copies = copies };

        Assert.Throws<ArgumentOutOfRangeException>(options.Validate);
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(100.1)]
    public void RejectsInvalidMargins(double margin)
    {
        var options = new PrintManager.Core.Printing.PrintLayoutOptions { MarginLeftMm = margin };

        Assert.Throws<ArgumentOutOfRangeException>(options.Validate);
    }

    [Fact]
    public void RejectsNonFiniteMargins()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintManager.Core.Printing.PrintLayoutOptions { MarginTopMm = double.NaN }.Validate());
        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new PrintManager.Core.Printing.PrintLayoutOptions { MarginTopMm = double.PositiveInfinity }.Validate());
    }

    [Fact]
    public void AcceptsExplicitLayoutAndMargins()
    {
        var options = new PrintManager.Core.Printing.PrintLayoutOptions
        {
            PaperSize = PrintManager.Core.Printing.PaperSize.Legal,
            Orientation = PrintManager.Core.Printing.PageOrientation.Landscape,
            ScaleMode = PrintManager.Core.Printing.PageScaleMode.ActualSize,
            PagesPerSheet = PrintManager.Core.Printing.PagesPerSheet.Four,
            Copies = 3,
            MarginTopMm = 5,
            MarginRightMm = 8,
            MarginBottomMm = 5,
            MarginLeftMm = 8
        };

        options.Validate();
    }
}
