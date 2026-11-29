namespace PrintManager.Documents.Images;

public sealed record NormalizedPoint(double X, double Y);
public sealed record NormalizedRectangle(double X, double Y, double Width, double Height);
public enum ImageOverlayPlacement { TopLeft, TopRight, BottomLeft, BottomRight, Center }
public enum ImageOverlayBackground { None, Circle, Rectangle }

public sealed record ImageMask(double X, double Y, double Width, double Height, string Color = "#000000");

public sealed record ImageProcessingOptions
{
    public NormalizedRectangle? Crop { get; init; }
    public IReadOnlyList<NormalizedPoint>? PerspectiveCorners { get; init; }
    public double RotationDegrees { get; init; }
    public double Brightness { get; init; }
    public double Contrast { get; init; } = 1;
    public double Sharpness { get; init; }
    public bool CleanScan { get; init; }
    public byte CleanScanThreshold { get; init; } = 190;
    public double? OutputWidthMm { get; init; }
    public double? OutputHeightMm { get; init; }
    public string? WatermarkText { get; init; }
    public string WatermarkColor { get; init; } = "#66000000";
    public double WatermarkFontSize { get; init; } = 24;
    public string? PageNumberFormat { get; init; }
    public int PageNumber { get; init; } = 1;
    public ImageOverlayPlacement PageNumberPlacement { get; init; } = ImageOverlayPlacement.BottomRight;
    public ImageOverlayBackground PageNumberBackground { get; init; } = ImageOverlayBackground.None;
    public string PageNumberColor { get; init; } = "#000000";
    public string PageNumberBackgroundColor { get; init; } = "#CCFFFFFF";
    public double PageNumberFontSize { get; init; } = 24;
    public ImageOverlayPlacement WatermarkPlacement { get; init; } = ImageOverlayPlacement.BottomRight;
    public double WatermarkFontSize { get; init; } = 24;
    public string WatermarkColor { get; init; } = "#66000000";
    public IReadOnlyList<ImageMask> Masks { get; init; } = Array.Empty<ImageMask>();
    public int CopiesPerSheet { get; init; } = 1;
    public double GapMm { get; init; } = 3;
    public bool DrawCropMarks { get; init; }

    public void Validate()
    {
        if (!double.IsFinite(RotationDegrees) || Math.Abs(RotationDegrees) > 180)
            throw new ArgumentOutOfRangeException(nameof(RotationDegrees));
        if (!double.IsFinite(Brightness) || Brightness is < -1 or > 1)
            throw new ArgumentOutOfRangeException(nameof(Brightness));
        if (!double.IsFinite(Contrast) || Contrast is < 0 or > 4)
            throw new ArgumentOutOfRangeException(nameof(Contrast));
        if (!double.IsFinite(Sharpness) || Sharpness is < 0 or > 3)
            throw new ArgumentOutOfRangeException(nameof(Sharpness));
        if (!double.IsFinite(WatermarkFontSize) || WatermarkFontSize is < 1 or > 300)
            throw new ArgumentOutOfRangeException(nameof(WatermarkFontSize));
        if (!double.IsFinite(PageNumberFontSize) || PageNumberFontSize is < 1 or > 300)
            throw new ArgumentOutOfRangeException(nameof(PageNumberFontSize));
        if (!Enum.IsDefined(PageNumberPlacement) || !Enum.IsDefined(PageNumberBackground) || !Enum.IsDefined(WatermarkPlacement))
            throw new ArgumentOutOfRangeException(nameof(PageNumberPlacement));
        if (PageNumber < 0) throw new ArgumentOutOfRangeException(nameof(PageNumber));
        if (CopiesPerSheet is < 1 or > 100) throw new ArgumentOutOfRangeException(nameof(CopiesPerSheet));
        if (!double.IsFinite(GapMm) || GapMm is < 0 or > 50) throw new ArgumentOutOfRangeException(nameof(GapMm));
        ValidateDimension(OutputWidthMm, nameof(OutputWidthMm));
        ValidateDimension(OutputHeightMm, nameof(OutputHeightMm));
        ValidateRect(Crop?.X, Crop?.Y, Crop?.Width, Crop?.Height, nameof(Crop));
        if (PerspectiveCorners is not null)
        {
            if (PerspectiveCorners.Count != 4 || PerspectiveCorners.Any(p =>
                !double.IsFinite(p.X) || !double.IsFinite(p.Y) || p.X is < 0 or > 1 || p.Y is < 0 or > 1))
                throw new ArgumentException("Perspective correction requires four normalized corner points.", nameof(PerspectiveCorners));
        }
        foreach (var mask in Masks) ValidateRect(mask.X, mask.Y, mask.Width, mask.Height, nameof(Masks));
        _ = SkiaSharp.SKColor.Parse(WatermarkColor);
        _ = SkiaSharp.SKColor.Parse(PageNumberColor);
        _ = SkiaSharp.SKColor.Parse(PageNumberBackgroundColor);
        foreach (var mask in Masks) _ = SkiaSharp.SKColor.Parse(mask.Color);
    }

    private static void ValidateDimension(double? value, string name)
    {
        if (value is not null && (!double.IsFinite(value.Value) || value.Value is <= 0 or > 1000))
            throw new ArgumentOutOfRangeException(name);
    }

    private static void ValidateRect(double? x, double? y, double? width, double? height, string name)
    {
        if (x is null && y is null && width is null && height is null) return;
        if (x is null || y is null || width is null || height is null ||
            !double.IsFinite(x.Value) || !double.IsFinite(y.Value) ||
            !double.IsFinite(width.Value) || !double.IsFinite(height.Value) ||
            x < 0 || y < 0 || width <= 0 || height <= 0 || x + width > 1 || y + height > 1)
            throw new ArgumentException("Crop and mask rectangles must be normalized and remain inside the image.", name);
    }
}
