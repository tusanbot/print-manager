namespace PrintManager.Core.Printing;

public enum PaperSize
{
    A4 = 0,
    Letter = 1,
    Legal = 2,
    A3 = 3,
    A5 = 4
}

public enum PageOrientation
{
    Portrait,
    Landscape
}

public enum PageScaleMode
{
    Fit,
    ActualSize
}

public enum PagesPerSheet
{
    One = 1,
    Two = 2,
    Four = 4,
    Six = 6,
    Nine = 9,
    Sixteen = 16
}

/// <summary>
/// Platform-independent print layout preferences. Printer-specific capabilities are validated by the print agent.
/// Margins are expressed in millimetres.
/// </summary>
public sealed record PrintLayoutOptions
{
    public PaperSize PaperSize { get; init; } = PaperSize.A4;
    public PageOrientation Orientation { get; init; } = PageOrientation.Portrait;
    public PageScaleMode ScaleMode { get; init; } = PageScaleMode.Fit;
    public PagesPerSheet PagesPerSheet { get; init; } = PagesPerSheet.One;
    public int Copies { get; init; } = 1;
    public double MarginTopMm { get; init; } = 0;
    public double MarginRightMm { get; init; } = 0;
    public double MarginBottomMm { get; init; } = 0;
    public double MarginLeftMm { get; init; } = 0;

    public void Validate()
    {
        if (!Enum.IsDefined(PaperSize))
            throw new ArgumentOutOfRangeException(nameof(PaperSize));
        if (!Enum.IsDefined(Orientation))
            throw new ArgumentOutOfRangeException(nameof(Orientation));
        if (!Enum.IsDefined(ScaleMode))
            throw new ArgumentOutOfRangeException(nameof(ScaleMode));
        if (!Enum.IsDefined(PagesPerSheet))
            throw new ArgumentOutOfRangeException(nameof(PagesPerSheet));
        if (Copies is < 1 or > 999)
            throw new ArgumentOutOfRangeException(nameof(Copies), "Copies must be between 1 and 999.");

        ValidateMargin(MarginTopMm, nameof(MarginTopMm));
        ValidateMargin(MarginRightMm, nameof(MarginRightMm));
        ValidateMargin(MarginBottomMm, nameof(MarginBottomMm));
        ValidateMargin(MarginLeftMm, nameof(MarginLeftMm));
    }

    private static void ValidateMargin(double value, string parameterName)
    {
        if (!double.IsFinite(value) || value is < 0 or > 100)
            throw new ArgumentOutOfRangeException(parameterName, "Margins must be finite values between 0 and 100 mm.");
    }
}
