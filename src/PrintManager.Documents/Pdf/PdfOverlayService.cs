using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;
using SkiaSharp;
using PrintManager.Documents.Rendering;
using PdfSharp.Pdf.IO;

namespace PrintManager.Documents.Pdf;

public enum PdfOverlayPlacement
{
    TopLeft,
    TopRight,
    BottomLeft,
    BottomRight,
    Center
}

public sealed record PdfNormalizedMask(double X, double Y, double Width, double Height, string Color = "#000000");

public sealed class PdfOverlayOptions
{
    public int? StartingPageNumber { get; init; }
    public string? PageNumberFormat { get; init; } = "{page}";
    public PdfOverlayPlacement PageNumberPlacement { get; init; } = PdfOverlayPlacement.BottomRight;
    public double PageNumberFontSize { get; init; } = 11;
    public string PageNumberColor { get; init; } = "#000000";
    public string? WatermarkText { get; init; }
    public PdfOverlayPlacement WatermarkPlacement { get; init; } = PdfOverlayPlacement.Center;
    public double WatermarkFontSize { get; init; } = 18;
    public string WatermarkColor { get; init; } = "#66000000";
    public IReadOnlyList<PdfNormalizedMask> Masks { get; init; } = [];
}

/// <summary>Applies page numbers, text watermarks and privacy masks to PDF pages without rasterizing them.</summary>
public sealed class PdfOverlayService
{
    public void Apply(
        string sourcePath,
        string outputPath,
        PdfOverlayOptions options,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        ArgumentNullException.ThrowIfNull(options);

        var source = Path.GetFullPath(sourcePath);
        var output = Path.GetFullPath(outputPath);
        if (!File.Exists(source)) throw new FileNotFoundException("Source PDF was not found.", source);
        if (!string.Equals(Path.GetExtension(source), ".pdf", StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(Path.GetExtension(output), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("PDF overlay requires PDF input and output files.");
        if (string.Equals(source, output, StringComparison.OrdinalIgnoreCase))
            throw new IOException("Output must be different from the original PDF.");
        if (File.Exists(output)) throw new IOException("Output already exists. Choose another filename.");
        var directory = Path.GetDirectoryName(output);
        if (string.IsNullOrWhiteSpace(directory) || !Directory.Exists(directory))
            throw new DirectoryNotFoundException("Output directory does not exist.");

        Validate(options);
        EnsureFontResolver();
        var temporary = output + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using var document = PdfReader.Open(source, PdfDocumentOpenMode.Modify);
            if (document.Pages.Count == 0) throw new InvalidDataException("The source PDF has no pages.");
            var total = document.Pages.Count;
            for (var index = 0; index < total; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var page = document.Pages[index];
                using var graphics = XGraphics.FromPdfPage(page, XGraphicsPdfPageOptions.Append);
                var width = page.Width.Point;
                var height = page.Height.Point;

                foreach (var mask in options.Masks)
                {
                    var rectangle = new XRect(mask.X * width, mask.Y * height, mask.Width * width, mask.Height * height);
                    graphics.DrawRectangle(new XSolidBrush(ParseColor(mask.Color)), rectangle);
                }

                if (options.StartingPageNumber is int start && !string.IsNullOrEmpty(options.PageNumberFormat))
                {
                    var number = checked(start + index);
                    var text = options.PageNumberFormat
                        .Replace("{page}", number.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal)
                        .Replace("{total}", total.ToString(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
                    DrawText(graphics, text, options.PageNumberFontSize, ParseColor(options.PageNumberColor),
                        options.PageNumberPlacement, width, height);
                }

                if (!string.IsNullOrWhiteSpace(options.WatermarkText))
                    DrawText(graphics, options.WatermarkText, options.WatermarkFontSize, ParseColor(options.WatermarkColor),
                        options.WatermarkPlacement, width, height);
            }

            cancellationToken.ThrowIfCancellationRequested();
            document.Save(temporary);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, output);
        }
        finally
        {
            if (File.Exists(temporary)) File.Delete(temporary);
        }
    }

    private static void EnsureFontResolver()
    {
        if (GlobalFontSettings.FontResolver is not null) return;
        GlobalFontSettings.FontResolver = new PrintManagerFontResolver();
    }

    private sealed class PrintManagerFontResolver : IFontResolver
    {
        private const string FaceName = "PrintManager-Regular";
        public string DefaultFontName => "Arial";
        public FontResolverInfo? ResolveTypeface(string familyName, bool isBold, bool isItalic) => new(FaceName);

        public byte[]? GetFont(string faceName)
        {
            var candidates = OperatingSystem.IsWindows()
                ? new[] { Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "arial.ttf"),
                    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Fonts), "tahoma.ttf") }
                : new[] { "/usr/share/fonts/truetype/dejavu/DejaVuSans.ttf",
                    "/usr/share/fonts/truetype/liberation2/LiberationSans-Regular.ttf" };
            var fontPath = candidates.FirstOrDefault(File.Exists);
            if (fontPath is null)
                throw new FileNotFoundException("No supported system font was found for PDF text overlays.");
            return File.ReadAllBytes(fontPath);
        }
    }

    private static void DrawText(XGraphics graphics, string text, double fontSize, XColor color,
        PdfOverlayPlacement placement, double width, double height)
    {
        const double margin = 18;
        if (!ContainsRightToLeftText(text))
        {
            var font = new XFont("Arial", fontSize, XFontStyleEx.Regular);
            var size = graphics.MeasureString(text, font);
            var x = placement switch
            {
                PdfOverlayPlacement.TopLeft or PdfOverlayPlacement.BottomLeft => margin,
                PdfOverlayPlacement.TopRight or PdfOverlayPlacement.BottomRight => width - size.Width - margin,
                _ => (width - size.Width) / 2
            };
            var y = placement switch
            {
                PdfOverlayPlacement.TopLeft or PdfOverlayPlacement.TopRight => margin + size.Height,
                PdfOverlayPlacement.BottomLeft or PdfOverlayPlacement.BottomRight => height - margin,
                _ => (height + size.Height) / 2
            };
            graphics.DrawString(text, font, new XSolidBrush(color), new XPoint(Math.Max(0, x), Math.Max(size.Height, y)));
            return;
        }

        var rendered = PersianTextRenderer.RenderPng(text,
            new SKColor(color.R, color.G, color.B, (byte)Math.Clamp(Math.Round(color.A * 255), 0, 255)), fontSize);
        var imageX = placement switch
        {
            PdfOverlayPlacement.TopLeft or PdfOverlayPlacement.BottomLeft => margin,
            PdfOverlayPlacement.TopRight or PdfOverlayPlacement.BottomRight => width - rendered.Width - margin,
            _ => (width - rendered.Width) / 2
        };
        var imageY = placement switch
        {
            PdfOverlayPlacement.TopLeft or PdfOverlayPlacement.TopRight => margin,
            PdfOverlayPlacement.BottomLeft or PdfOverlayPlacement.BottomRight => height - rendered.Height - margin,
            _ => (height - rendered.Height) / 2
        };
        using var stream = new MemoryStream(rendered.PngBytes);
        using var image = XImage.FromStream(stream);
        graphics.DrawImage(image, Math.Max(0, imageX), Math.Max(0, imageY), rendered.Width, rendered.Height);
    }

    private static bool ContainsRightToLeftText(string text) => text.Any(character =>
        character is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFF');

    private static XColor ParseColor(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        var hex = value.Trim().TrimStart('#');
        if (hex.Length == 6)
            return XColor.FromArgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16), Convert.ToByte(hex[4..6], 16));
        if (hex.Length == 8)
            return XColor.FromArgb(Convert.ToByte(hex[..2], 16), Convert.ToByte(hex[2..4], 16),
                Convert.ToByte(hex[4..6], 16), Convert.ToByte(hex[6..8], 16));
        throw new FormatException("Color must be #RRGGBB or #AARRGGBB.");
    }

    private static void Validate(PdfOverlayOptions options)
    {
        if (options.StartingPageNumber is < 0) throw new ArgumentOutOfRangeException(nameof(options.StartingPageNumber));
        if (options.PageNumberFontSize is < 4 or > 96 || !double.IsFinite(options.PageNumberFontSize))
            throw new ArgumentOutOfRangeException(nameof(options.PageNumberFontSize));
        if (options.WatermarkFontSize is < 4 or > 144 || !double.IsFinite(options.WatermarkFontSize))
            throw new ArgumentOutOfRangeException(nameof(options.WatermarkFontSize));
        _ = ParseColor(options.PageNumberColor);
        _ = ParseColor(options.WatermarkColor);
        foreach (var mask in options.Masks)
        {
            if (!double.IsFinite(mask.X) || !double.IsFinite(mask.Y) ||
                !double.IsFinite(mask.Width) || !double.IsFinite(mask.Height) ||
                mask.X < 0 || mask.Y < 0 || mask.Width <= 0 || mask.Height <= 0 ||
                mask.X + mask.Width > 1 || mask.Y + mask.Height > 1)
                throw new ArgumentOutOfRangeException(nameof(options.Masks), "Mask coordinates must stay within the page using normalized 0–1 values.");
            _ = ParseColor(mask.Color);
        }
    }
}
