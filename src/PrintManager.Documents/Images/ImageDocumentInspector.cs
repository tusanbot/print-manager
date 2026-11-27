using System.Security.Cryptography;
using SkiaSharp;

namespace PrintManager.Documents.Images;

/// <summary>Inspects supported raster images without retaining decoded pixel buffers.</summary>
public sealed class ImageDocumentInspector
{
    public async Task<ImageDocument> InspectAsync(
        string path,
        int importOrder = 0,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (importOrder < 0)
            throw new ArgumentOutOfRangeException(nameof(importOrder));

        var fullPath = Path.GetFullPath(path);
        if (!File.Exists(fullPath))
            throw new FileNotFoundException("The source image was not found.", fullPath);

        var extension = Path.GetExtension(fullPath);
        if (!string.Equals(extension, ".jpg", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(extension, ".jpeg", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(extension, ".png", StringComparison.OrdinalIgnoreCase))
        {
            throw new NotSupportedException("Only JPEG and PNG images are currently supported.");
        }

        await using var stream = new FileStream(
            fullPath, FileMode.Open, FileAccess.Read, FileShare.Read,
            128 * 1024, FileOptions.Asynchronous | FileOptions.SequentialScan);

        var hash = await SHA256.HashDataAsync(stream, cancellationToken);
        stream.Position = 0;

        using var codec = SKCodec.Create(stream);
        if (codec is null ||
            (codec.EncodedFormat != SKEncodedImageFormat.Jpeg &&
             codec.EncodedFormat != SKEncodedImageFormat.Png))
        {
            throw new InvalidDataException("The file extension does not match a supported JPEG or PNG image.");
        }

        var width = codec.Info.Width;
        var height = codec.Info.Height;
        if (width <= 0 || height <= 0)
            throw new InvalidDataException("The image has invalid dimensions.");

        var info = new FileInfo(fullPath);
        return new ImageDocument(
            Guid.NewGuid(),
            info.Name,
            fullPath,
            info.Length,
            Convert.ToHexString(hash),
            width,
            height,
            importOrder,
            DateTimeOffset.UtcNow);
    }
}
