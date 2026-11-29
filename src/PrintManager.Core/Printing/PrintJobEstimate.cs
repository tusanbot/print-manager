namespace PrintManager.Core.Printing;

public sealed record PrintJobEstimate(
    int SelectedPages,
    int PagesPerSheet,
    int Sides,
    int Copies,
    int SheetsPerCopy,
    int TotalSheets,
    int TotalImpressions,
    bool UsesDuplex);

public static class PrintJobEstimator
{
    public static PrintJobEstimate Calculate(
        int selectedPages,
        PagesPerSheet pagesPerSheet,
        int copies,
        bool duplex)
    {
        if (selectedPages < 0) throw new ArgumentOutOfRangeException(nameof(selectedPages));
        if (copies is < 1 or > 999) throw new ArgumentOutOfRangeException(nameof(copies));
        var perSheet = (int)pagesPerSheet;
        if (perSheet <= 0) throw new ArgumentOutOfRangeException(nameof(pagesPerSheet));
        var sides = selectedPages == 0 ? 0 : (int)Math.Ceiling(selectedPages / (double)perSheet);
        var sheetsPerCopy = duplex ? (int)Math.Ceiling(sides / 2d) : sides;
        return new PrintJobEstimate(selectedPages, perSheet, sides, copies, sheetsPerCopy,
            checked(sheetsPerCopy * copies), checked(sides * copies), duplex);
    }
}
