namespace PrintManager.Documents.Images;

public enum ImageNumberPlacement
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight
}

/// <summary>Controls an optional number overlay burned into each output image page.</summary>
public sealed record ImageNumberingOptions
{
    public bool Enabled { get; init; }
    public int StartNumber { get; init; } = 1;
    public int Increment { get; init; } = 1;
    public int MinimumDigits { get; init; } = 1;
    public string Prefix { get; init; } = "";
    public string Suffix { get; init; } = "";
    public ImageNumberPlacement Placement { get; init; } = ImageNumberPlacement.BottomRight;
    public double FontSizePoints { get; init; } = 18;
    public double MarginPoints { get; init; } = 18;
    public string TextColor { get; init; } = "#000000";
    public string? BackgroundColor { get; init; }

    internal void Validate()
    {
        if (StartNumber < 0)
            throw new ArgumentOutOfRangeException(nameof(StartNumber));
        if (Increment <= 0)
            throw new ArgumentOutOfRangeException(nameof(Increment));
        if (MinimumDigits is < 1 or > 10)
            throw new ArgumentOutOfRangeException(nameof(MinimumDigits));
        if (!double.IsFinite(FontSizePoints) || FontSizePoints is < 1 or > 200)
            throw new ArgumentOutOfRangeException(nameof(FontSizePoints));
        if (!double.IsFinite(MarginPoints) || MarginPoints < 0)
            throw new ArgumentOutOfRangeException(nameof(MarginPoints));
        if (!Enum.IsDefined(Placement))
            throw new ArgumentOutOfRangeException(nameof(Placement));

        try
        {
            _ = SkiaSharp.SKColor.Parse(TextColor);
            if (BackgroundColor is not null)
                _ = SkiaSharp.SKColor.Parse(BackgroundColor);
        }
        catch (Exception exception) when (exception is ArgumentException or FormatException)
        {
            throw new ArgumentException("Numbering colors must be valid hexadecimal SkiaSharp colors.");
        }
    }

    internal string FormatNumber(int zeroBasedIndex)
    {
        var value = checked(StartNumber + (zeroBasedIndex * Increment));
        return Prefix + value.ToString($"D{MinimumDigits}", System.Globalization.CultureInfo.InvariantCulture) + Suffix;
    }
}

public sealed record ImagePdfOptions
{
    public ImageNumberingOptions Numbering { get; init; } = new();
}
