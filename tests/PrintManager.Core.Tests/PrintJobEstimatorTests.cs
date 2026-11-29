using PrintManager.Core.Printing;
using Xunit;

namespace PrintManager.Core.Tests;

public sealed class PrintJobEstimatorTests
{
    [Theory]
    [InlineData(10, PagesPerSheet.One, 1, false, 10, 10)]
    [InlineData(10, PagesPerSheet.Two, 1, false, 5, 5)]
    [InlineData(10, PagesPerSheet.Two, 1, true, 3, 5)]
    [InlineData(11, PagesPerSheet.Four, 2, true, 4, 6)]
    [InlineData(0, PagesPerSheet.One, 1, false, 0, 0)]
    public void CalculatesPaperConsumption(int pages, PagesPerSheet perSheet, int copies, bool duplex, int expectedSheets, int expectedImpressions)
    {
        var estimate = PrintJobEstimator.Calculate(pages, perSheet, copies, duplex);
        Assert.Equal(expectedSheets, estimate.TotalSheets);
        Assert.Equal(expectedImpressions, estimate.TotalImpressions);
    }

    [Fact]
    public void RejectsInvalidCopiesAndPageCounts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => PrintJobEstimator.Calculate(-1, PagesPerSheet.One, 1, false));
        Assert.Throws<ArgumentOutOfRangeException>(() => PrintJobEstimator.Calculate(1, PagesPerSheet.One, 0, false));
    }
}
