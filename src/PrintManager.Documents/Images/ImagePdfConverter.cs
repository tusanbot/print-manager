using System.Security.Cryptography;
using PdfSharp.Drawing;
using PdfSharp.Pdf;
using SkiaSharp;

namespace PrintManager.Documents.Images;

/// <summary>
/// Converts imported images into a new PDF. Only one source bitmap is decoded at a time;
/// source files are fingerprint-checked and never modified.
/// </summary>
public sealed class ImagePdfConverter
{
    private const double PointsPerPixelAt96Dpi = 72d / 96d;

    public void ConvertToPdf(
        IEnumerable<ImageDocument> images,
        string outputPath,
        ImagePdfOptions? options = null,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(images);
        var orderedImages = images.OrderBy(image => image.ImportOrder).ToArray();
        if (orderedImages.Length == 0)
            throw new ArgumentException("At least one image is required.", nameof(images));
        if (orderedImages.Select(image => image.Id).Distinct().Count() != orderedImages.Length)
            throw new ArgumentException("An image may appear only once in the conversion batch.", nameof(images));

        options ??= new ImagePdfOptions();
        options.Numbering.Validate();

        var sourcePaths = orderedImages.Select(image => Path.GetFullPath(image.SourcePath)).ToArray();
        if (sourcePaths.Distinct(StringComparer.OrdinalIgnoreCase).Count() != sourcePaths.Length)
            throw new ArgumentException("The same source image cannot be included more than once.", nameof(images));

        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var fullOutputPath = Path.GetFullPath(outputPath);
        if (!string.Equals(Path.GetExtension(fullOutputPath), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("The output file must have a .pdf extension.");
        if (sourcePaths.Contains(fullOutputPath, StringComparer.OrdinalIgnoreCase))
            throw new IOException("The output path must not match a source image.");
        if (File.Exists(fullOutputPath))
            throw new IOException("The output file already exists. Choose a new path to avoid overwriting data.");

        var directory = Path.GetDirectoryName(fullOutputPath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            throw new DirectoryNotFoundException("The output directory does not exist.");

        var temporaryPdf = fullOutputPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var temporaryDirectory = Path.Combine(directory, ".print-manager-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);

        try
        {
            using var pdf = new PdfDocument();
            for (var index = 0; index < orderedImages.Length; index++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var imageDocument = orderedImages[index];
                EnsureSourceUnchanged(imageDocument, cancellationToken);

                var imagePath = imageDocument.SourcePath;
                if (options.Numbering.Enabled)
                {
                    imagePath = CreateNumberedImage(
                        imageDocument,
                        options.Numbering,
                        index,
                        temporaryDirectory,
                        cancellationToken);
                }

                using var image = XImage.FromFile(imagePath);
                var page = pdf.AddPage();
                page.Width = XUnit.FromPoint(imageDocument.WidthPixels * PointsPerPixelAt96Dpi);
                page.Height = XUnit.FromPoint(imageDocument.HeightPixels * PointsPerPixelAt96Dpi);

                using var graphics = XGraphics.FromPdfPage(page);
                graphics.DrawImage(image, 0, 0, page.Width.Point, page.Height.Point);
            }

            cancellationToken.ThrowIfCancellationRequested();
            pdf.Save(temporaryPdf);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPdf, fullOutputPath);
        }
        finally
        {
            if (File.Exists(temporaryPdf))
                File.Delete(temporaryPdf);
            if (Directory.Exists(temporaryDirectory))
                Directory.Delete(temporaryDirectory, recursive: true);
        }
    }

    private static void EnsureSourceUnchanged(ImageDocument image, CancellationToken cancellationToken)
    {
        if (!File.Exists(image.SourcePath))
            throw new FileNotFoundException("An imported source image no longer exists.", image.SourcePath);

        using var stream = new FileStream(
            image.SourcePath, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.SequentialScan);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[128 * 1024];
        int bytesRead;
        while ((bytesRead = stream.Read(buffer, 0, buffer.Length)) > 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
            hash.AppendData(buffer, 0, bytesRead);
        }

        var currentHash = hash.GetHashAndReset();
        if (!string.Equals(Convert.ToHexString(currentHash), image.Sha256, StringComparison.Ordinal))
            throw new IOException($"The source image '{image.FileName}' changed after import. Import it again before conversion.");
    }

    private static string CreateNumberedImage(
        ImageDocument image,
        ImageNumberingOptions options,
        int index,
        string temporaryDirectory,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        using var bitmap = SKBitmap.Decode(image.SourcePath)
            ?? throw new InvalidDataException($"The image '{image.FileName}' could not be decoded.");
        using var canvas = new SKCanvas(bitmap);
        var fontSizePixels = (float)(options.FontSizePoints / PointsPerPixelAt96Dpi);
        using var font = new SKFont(SKTypeface.Default, fontSizePixels);
        using var textPaint = new SKPaint
        {
            IsAntialias = true,
            Color = SKColor.Parse(options.TextColor),
            Style = SKPaintStyle.Fill
        };

        var text = options.FormatNumber(index);
        var textWidth = font.MeasureText(text);
        var margin = (float)(options.MarginPoints / PointsPerPixelAt96Dpi);
        var padding = Math.Max(4f, fontSizePixels * 0.25f);
        var x = options.Placement is ImageNumberPlacement.TopRight or ImageNumberPlacement.BottomRight
            ? bitmap.Width - margin - padding - textWidth
            : margin + padding;
        var baseline = options.Placement is ImageNumberPlacement.TopLeft or ImageNumberPlacement.TopRight
            ? margin + padding + fontSizePixels
            : bitmap.Height - margin - padding;

        if (x < padding || baseline - fontSizePixels < padding ||
            x + textWidth + padding > bitmap.Width || baseline + padding > bitmap.Height)
        {
            throw new ArgumentException(
                $"The number overlay does not fit on image '{image.FileName}'. Reduce its font size or margin.");
        }

        if (options.BackgroundColor is not null)
        {
            using var backgroundPaint = new SKPaint
            {
                Color = SKColor.Parse(options.BackgroundColor),
                Style = SKPaintStyle.Fill,
                IsAntialias = true
            };
            canvas.DrawRect(
                new SKRect(x - padding, baseline - fontSizePixels - padding,
                    x + textWidth + padding, baseline + padding),
                backgroundPaint);
        }

        canvas.DrawText(text, x, baseline, SKTextAlign.Left, font, textPaint);
        canvas.Flush();

        var numberedPath = Path.Combine(temporaryDirectory, $"{index:D6}.png");
        using var rendered = SKImage.FromBitmap(bitmap);
        using var encoded = rendered.Encode(SKEncodedImageFormat.Png, 100)
            ?? throw new InvalidOperationException("The numbered image could not be encoded.");
        using var output = File.Create(numberedPath);
        encoded.SaveTo(output);
        return numberedPath;
    }
}
