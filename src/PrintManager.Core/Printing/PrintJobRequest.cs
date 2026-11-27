namespace PrintManager.Core.Printing;

/// <summary>
/// Validated description of a print operation. It does not submit anything to a printer.
/// </summary>
public sealed record PrintJobRequest
{
    public required string DocumentPath { get; init; }
    public required int DocumentPageCount { get; init; }
    public IReadOnlyList<int>? SelectedPages { get; init; }
    public PrintLayoutOptions Layout { get; init; } = new();

    public IReadOnlyList<int> Validate()
    {
        if (string.IsNullOrWhiteSpace(DocumentPath))
            throw new ArgumentException("A document path is required.", nameof(DocumentPath));
        if (DocumentPageCount < 1)
            throw new ArgumentOutOfRangeException(nameof(DocumentPageCount), "A print document must contain at least one page.");

        Layout.Validate();

        var pages = SelectedPages is { Count: > 0 }
            ? SelectedPages.ToArray()
            : Enumerable.Range(1, DocumentPageCount).ToArray();

        if (pages.Any(page => page < 1 || page > DocumentPageCount))
            throw new ArgumentOutOfRangeException(nameof(SelectedPages), "Selected page numbers must be within the document.");
        if (pages.Distinct().Count() != pages.Length)
            throw new ArgumentException("Selected page numbers must not contain duplicates.", nameof(SelectedPages));

        return pages;
    }
}
