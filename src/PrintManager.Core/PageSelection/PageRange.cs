namespace PrintManager.Core.PageSelection;

/// <summary>An inclusive, one-based page range.</summary>
public readonly record struct PageRange
{
    public int Start { get; }
    public int End { get; }

    public PageRange(int start, int end)
    {
        if (start < 1)
            throw new ArgumentOutOfRangeException(nameof(start), "Page numbers start at 1.");
        if (end < start)
            throw new ArgumentOutOfRangeException(nameof(end), "Range end must be greater than or equal to its start.");

        Start = start;
        End = end;
    }
}
