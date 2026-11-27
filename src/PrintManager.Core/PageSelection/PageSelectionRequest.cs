namespace PrintManager.Core.PageSelection;

/// <summary>
/// Describes a composable page-selection operation. Ranges are combined as a union,
/// then parity is applied, and finally the resulting sequence may be reversed.
/// An empty or null range collection means the entire document.
/// </summary>
public sealed record PageSelectionRequest
{
    public IReadOnlyList<PageRange>? Ranges { get; init; }
    public PageParity Parity { get; init; } = PageParity.All;
    public bool Reverse { get; init; }
}
