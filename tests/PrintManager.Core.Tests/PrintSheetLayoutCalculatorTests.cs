using PrintManager.Core.Printing;
using Xunit;

namespace PrintManager.Core.Tests;

public sealed class PrintSheetLayoutCalculatorTests
{
    [Theory]
    [InlineData(PagesPerSheet.One, 1, 1)]
    [InlineData(PagesPerSheet.Two, 1, 2)]
    [InlineData(PagesPerSheet.Four, 2, 2)]
    [InlineData(PagesPerSheet.Six, 3, 2)]
    [InlineData(PagesPerSheet.Nine, 3, 3)]
    [InlineData(PagesPerSheet.Sixteen, 4, 4)]
    public void ProducesExpectedPortraitGrid(PagesPerSheet count, int columns, int rows)
    {
        var layout = PrintSheetLayoutCalculator.Calculate(new PrintLayoutOptions { PagesPerSheet = count }, 595.276, 841.89);

        Assert.Equal(columns, layout.Columns);
        Assert.Equal(rows, layout.Rows);
        Assert.Equal((int)count, layout.Cells.Count);
        Assert.Equal(210d, layout.PaperWidthMm);
        Assert.Equal(297d, layout.PaperHeightMm);
    }

    [Theory]
    [InlineData(PaperSize.A3, 297d, 420d)]
    [InlineData(PaperSize.A4, 210d, 297d)]
    [InlineData(PaperSize.A5, 148d, 210d)]
    [InlineData(PaperSize.Letter, 215.9d, 279.4d)]
    [InlineData(PaperSize.Legal, 215.9d, 355.6d)]
    public void UsesConfiguredPaperSize(PaperSize paperSize, double width, double height)
    {
        var layout = PrintSheetLayoutCalculator.Calculate(new PrintLayoutOptions { PaperSize = paperSize }, 100, 100);

        Assert.Equal(width, layout.PaperWidthMm);
        Assert.Equal(height, layout.PaperHeightMm);
    }

    [Fact]
    public void SwapsPaperDimensionsForLandscapeAndHonorsMargins()
    {
        var layout = PrintSheetLayoutCalculator.Calculate(new PrintLayoutOptions
        {
            Orientation = PageOrientation.Landscape,
            MarginLeftMm = 10,
            MarginRightMm = 20,
            MarginTopMm = 5,
            MarginBottomMm = 15
        }, 595.276, 841.89);

        Assert.Equal(297d, layout.PaperWidthMm);
        Assert.Equal(210d, layout.PaperHeightMm);
        Assert.Equal(267d, layout.ContentWidthMm);
        Assert.Equal(190d, layout.ContentHeightMm);
        Assert.Equal(10d, layout.Cells[0].LeftMm);
        Assert.Equal(5d, layout.Cells[0].TopMm);
    }

    [Fact]
    public void FitScaleKeepsAspectRatioAndFitsCell()
    {
        var layout = PrintSheetLayoutCalculator.Calculate(new PrintLayoutOptions { PagesPerSheet = PagesPerSheet.Four }, 612, 792);
        var cell = layout.Cells[0];

        Assert.True(cell.RenderedWidthMm <= cell.WidthMm);
        Assert.True(cell.RenderedHeightMm <= cell.HeightMm);
        Assert.Equal(612d / 792d, cell.RenderedWidthMm / cell.RenderedHeightMm, 10);
    }

    [Fact]
    public void ActualSizeRejectsPageThatDoesNotFitCell()
    {
        var options = new PrintLayoutOptions
        {
            PagesPerSheet = PagesPerSheet.Two,
            ScaleMode = PageScaleMode.ActualSize
        };

        Assert.Throws<InvalidOperationException>(() => PrintSheetLayoutCalculator.Calculate(options, 595.276, 841.89));
    }

    [Fact]
    public void ActualSizePreservesPhysicalPdfDimensionsWhenItFits()
    {
        var layout = PrintSheetLayoutCalculator.Calculate(new PrintLayoutOptions
        {
            ScaleMode = PageScaleMode.ActualSize
        }, 288, 432);

        Assert.Equal(101.6d, layout.Cells[0].RenderedWidthMm, 8);
        Assert.Equal(152.4d, layout.Cells[0].RenderedHeightMm, 8);
        Assert.Equal(1d, layout.Cells[0].Scale);
    }

    [Theory]
    [InlineData(0, 100)]
    [InlineData(double.NaN, 100)]
    [InlineData(100, double.PositiveInfinity)]
    public void RejectsInvalidPageDimensions(double width, double height)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PrintSheetLayoutCalculator.Calculate(new PrintLayoutOptions(), width, height));
    }

    [Theory]
    [InlineData(-0.1)]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(100.1)]
    public void RejectsInvalidMargins(double margin)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PrintSheetLayoutCalculator.Calculate(
            new PrintLayoutOptions { MarginLeftMm = margin }, 595, 842));
    }

    [Fact]
    public void MaximumAllowedSideMarginsLeaveTenMillimetresOnA4()
    {
        var layout = PrintSheetLayoutCalculator.Calculate(new PrintLayoutOptions
        {
            MarginLeftMm = 100,
            MarginRightMm = 100
        }, 595, 842);

        Assert.Equal(10d, layout.ContentWidthMm);
        Assert.Equal(100d, layout.Cells[0].LeftMm);
    }
}
