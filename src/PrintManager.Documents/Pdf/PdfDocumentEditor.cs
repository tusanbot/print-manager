using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace PrintManager.Documents.Pdf;

/// <summary>
/// Performs non-destructive PDF page transformations. Every operation writes a new
/// output file and refuses to overwrite an existing file or any source file.
/// </summary>
public sealed class PdfDocumentEditor
{
    public void ExtractPages(
        string sourcePath,
        IEnumerable<int> pageNumbers,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageNumbers);
        var pages = pageNumbers.ToArray();
        if (pages.Length == 0)
            throw new ArgumentException("At least one page must be selected.", nameof(pageNumbers));

        TransformSingleSource(sourcePath, outputPath, cancellationToken, (source, output) =>
        {
            ValidatePageNumbers(pages, source.Pages.Count);
            foreach (var pageNumber in pages)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.AddPage(source.Pages[pageNumber - 1]);
            }
        });
    }

    public void RemovePages(
        string sourcePath,
        IEnumerable<int> pageNumbersToRemove,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageNumbersToRemove);
        var removed = pageNumbersToRemove.ToHashSet();

        TransformSingleSource(sourcePath, outputPath, cancellationToken, (source, output) =>
        {
            ValidatePageNumbers(removed, source.Pages.Count, allowEmpty: true);
            if (removed.Count == source.Pages.Count)
                throw new ArgumentException("Removing every page would create an empty PDF.", nameof(pageNumbersToRemove));

            for (var pageNumber = 1; pageNumber <= source.Pages.Count; pageNumber++)
            {
                cancellationToken.ThrowIfCancellationRequested();
                if (!removed.Contains(pageNumber))
                    output.AddPage(source.Pages[pageNumber - 1]);
            }
        });
    }

    public void ReorderPages(
        string sourcePath,
        IEnumerable<int> pageOrder,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(pageOrder);
        var order = pageOrder.ToArray();

        TransformSingleSource(sourcePath, outputPath, cancellationToken, (source, output) =>
        {
            if (order.Length != source.Pages.Count ||
                order.Distinct().Count() != source.Pages.Count ||
                order.Any(page => page < 1 || page > source.Pages.Count))
            {
                throw new ArgumentException(
                    "Page order must contain every page number exactly once.",
                    nameof(pageOrder));
            }

            foreach (var pageNumber in order)
            {
                cancellationToken.ThrowIfCancellationRequested();
                output.AddPage(source.Pages[pageNumber - 1]);
            }
        });
    }

    public void Merge(
        IEnumerable<string> sourcePaths,
        string outputPath,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(sourcePaths);
        var sources = sourcePaths.Select(path =>
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(path);
            return Path.GetFullPath(path);
        }).ToArray();

        if (sources.Length == 0)
            throw new ArgumentException("At least one source PDF is required.", nameof(sourcePaths));
        if (sources.Distinct(StringComparer.OrdinalIgnoreCase).Count() != sources.Length)
            throw new ArgumentException("The same source PDF cannot be included more than once.", nameof(sourcePaths));

        var fullOutputPath = PrepareOutputPath(outputPath, sources);
        var temporaryPath = CreateTemporaryPath(fullOutputPath);

        try
        {
            using var output = new PdfDocument();
            foreach (var sourcePath in sources)
            {
                cancellationToken.ThrowIfCancellationRequested();
                EnsurePdfExists(sourcePath);
                using var source = PdfReader.Open(sourcePath, PdfDocumentOpenMode.Import);
                foreach (var page in source.Pages)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    output.AddPage(page);
                }
            }

            if (output.Pages.Count == 0)
                throw new InvalidOperationException("The merged document contains no pages.");

            output.Save(temporaryPath);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, fullOutputPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static void TransformSingleSource(
        string sourcePath,
        string outputPath,
        CancellationToken cancellationToken,
        Action<PdfDocument, PdfDocument> transform)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sourcePath);
        var fullSourcePath = Path.GetFullPath(sourcePath);
        var fullOutputPath = PrepareOutputPath(outputPath, new[] { fullSourcePath });
        EnsurePdfExists(fullSourcePath);
        var temporaryPath = CreateTemporaryPath(fullOutputPath);

        try
        {
            cancellationToken.ThrowIfCancellationRequested();
            using var source = PdfReader.Open(fullSourcePath, PdfDocumentOpenMode.Import);
            using var output = new PdfDocument();
            transform(source, output);

            if (output.Pages.Count == 0)
                throw new InvalidOperationException("The output document contains no pages.");

            output.Save(temporaryPath);
            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporaryPath, fullOutputPath);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static void ValidatePageNumbers(
        IEnumerable<int> pageNumbers,
        int pageCount,
        bool allowEmpty = false)
    {
        var pages = pageNumbers.ToArray();
        if (!allowEmpty && pages.Length == 0)
            throw new ArgumentException("At least one page must be selected.");
        if (pages.Any(page => page < 1 || page > pageCount))
            throw new ArgumentOutOfRangeException(nameof(pageNumbers), "Page numbers are one-based and must exist in the source PDF.");
    }

    private static string PrepareOutputPath(string outputPath, IReadOnlyCollection<string> sourcePaths)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(outputPath);
        var fullOutputPath = Path.GetFullPath(outputPath);
        if (sourcePaths.Contains(fullOutputPath, StringComparer.OrdinalIgnoreCase))
            throw new IOException("The output path must not match a source PDF.");
        if (File.Exists(fullOutputPath))
            throw new IOException("The output file already exists. Choose a new path to avoid overwriting data.");

        var directory = Path.GetDirectoryName(fullOutputPath);
        if (string.IsNullOrEmpty(directory) || !Directory.Exists(directory))
            throw new DirectoryNotFoundException("The output directory does not exist.");

        return fullOutputPath;
    }

    private static string CreateTemporaryPath(string outputPath) =>
        $"{outputPath}.{Guid.NewGuid():N}.tmp";

    private static void EnsurePdfExists(string path)
    {
        if (!string.Equals(Path.GetExtension(path), ".pdf", StringComparison.OrdinalIgnoreCase))
            throw new NotSupportedException("Only PDF source files are supported.");
        if (!File.Exists(path))
            throw new FileNotFoundException("A source PDF was not found.", path);
    }
}
