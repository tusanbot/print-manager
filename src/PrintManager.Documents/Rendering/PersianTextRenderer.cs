using SkiaSharp;
using SkiaSharp.HarfBuzz;

namespace PrintManager.Documents.Rendering;

public sealed record ShapedTextImage(byte[] PngBytes, double Width, double Height);

/// <summary>Shapes right-to-left scripts with HarfBuzz before raster or PDF rendering.</summary>
public static class PersianTextRenderer
{
    public static SKTypeface CreateTypeface()
    {
        var family = OperatingSystem.IsWindows() ? "Tahoma" : "DejaVu Sans";
        return SKTypeface.FromFamilyName(family) ??
            SKTypeface.FromFamilyName("Arial") ??
            SKTypeface.Default;
    }

    public static ShapedTextImage RenderPng(string text, SKColor color, double fontSize)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(text);
        if (!double.IsFinite(fontSize) || fontSize is < 1 or > 300)
            throw new ArgumentOutOfRangeException(nameof(fontSize));

        using var typeface = CreateTypeface();
        using var font = new SKFont(typeface, (float)fontSize);
        using var shaper = new SKShaper(typeface);
        var shaped = shaper.Shape(text, font);
        var padding = Math.Max(3, fontSize * 0.2);
        var width = Math.Max(1, (int)Math.Ceiling(Math.Abs(shaped.Width) + padding * 2));
        var height = Math.Max(1, (int)Math.Ceiling(fontSize * 1.65 + padding * 2));
        using var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(bitmap))
        using (var paint = new SKPaint { Color = color, IsAntialias = true })
        {
            canvas.Clear(SKColors.Transparent);
            canvas.DrawShapedText(shaper, text, (float)padding, (float)(padding + fontSize),
                SKTextAlign.Left, font, paint);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException("Shaped text could not be encoded.");
        return new ShapedTextImage(data.ToArray(), width, height);
    }
}
