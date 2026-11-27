using System.Security.Cryptography;
using PrintManager.Documents.Models;
using UglyToad.PdfPig;

namespace PrintManager.Documents.Pdf;

/// <summary>Reads PDF metadata without modifying the source file or buffering the whole file in memory.</summary>
public sealed class PdfDocumentInspector
{
    public async Task<ImportedDocument> InspectAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        var fullPath = Path.GetFullPath(path);
        if (!string.Equals(Path.GetExtension(fullPath), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Only PDF files are supported by this inspector.");

        var fileInfo = new FileInfo(fullPath);
        if (!fileInfo.Exists)
            throw new FileNotFoundException("The PDF file was not found.", fullPath);

        await using var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 128,
            options: FileOptions.Asynchronous | FileOptions.RandomAccess);

        var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken);
        var hash = Convert.ToHexString(hashBytes);

        cancellationToken.ThrowIfCancellationRequested();
        stream.Position = 0;

        // Passing a seekable stream avoids PdfPig's path overload, which reads the
        // entire source file into memory. The caller retains stream lifetime ownership.
        using var document = PdfDocument.Open(stream);
        var pageCount = document.NumberOfPages;

        return new ImportedDocument(
            Guid.NewGuid(),
            fileInfo.Name,
            fullPath,
            stream.Length,
            hash,
            pageCount,
            DateTimeOffset.UtcNow);
    }
}
