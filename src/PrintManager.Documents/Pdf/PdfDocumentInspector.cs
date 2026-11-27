using System.Security.Cryptography;
using PrintManager.Documents.Models;
using UglyToad.PdfPig;

namespace PrintManager.Documents.Pdf;

/// <summary>Reads PDF metadata without modifying the source file or loading page content into memory.</summary>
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

        string hash;
        await using (var stream = new FileStream(
            fullPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            bufferSize: 1024 * 128,
            options: FileOptions.Asynchronous | FileOptions.SequentialScan))
        {
            var hashBytes = await SHA256.HashDataAsync(stream, cancellationToken);
            hash = Convert.ToHexString(hashBytes);
        }

        cancellationToken.ThrowIfCancellationRequested();

        // PdfPig reads the document structure to obtain its page count. It does not
        // render all pages into bitmaps or retain a page-image collection in memory.
        using var document = PdfDocument.Open(fullPath);
        var pageCount = document.NumberOfPages;

        return new ImportedDocument(
            Guid.NewGuid(),
            fileInfo.Name,
            fullPath,
            fileInfo.Length,
            hash,
            pageCount,
            DateTimeOffset.UtcNow);
    }
}
