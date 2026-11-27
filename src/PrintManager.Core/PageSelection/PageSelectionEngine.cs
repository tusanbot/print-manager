namespace PrintManager.Core.PageSelection;

/// <summary>Builds deterministic, one-based page sequences for print and extraction workflows.</summary>
public static class PageSelectionEngine
{
    public static IReadOnlyList<int> Select(int pageCount, PageSelectionRequest? request = null)
    {
        if (pageCount < 0)
            throw new ArgumentOutOfRangeException(nameof(pageCount), "Page count cannot be negative.");

        request ??= new PageSelectionRequest();
        if (!Enum.IsDefined(request.Parity))
            throw new ArgumentOutOfRangeException(nameof(request), "Unknown page parity.");

        if (pageCount == 0)
            return Array.Empty<int>();

        var ranges = request.Ranges;
        if (ranges is not null)
        {
            foreach (var range in ranges)
            {
                if (range.Start > pageCount || range.End > pageCount)
                    throw new ArgumentOutOfRangeException(nameof(request),
                        $"Range {range.Start}-{range.End} exceeds the document page count ({pageCount}).");
            }
        }

        var selected = new List<int>();
        var effectiveRanges = ranges is { Count: > 0 }
            ? ranges
            : new[] { new PageRange(1, pageCount) };

        // A boolean map provides union semantics: overlapping ranges never duplicate pages.
        var included = new bool[pageCount + 1];
        foreach (var range in effectiveRanges)
        {
            for (var page = range.Start; page <= range.End; page++)
                included[page] = true;
        }

        for (var page = 1; page <= pageCount; page++)
        {
            if (!included[page])
                continue;

            var matchesParity = request.Parity switch
            {
                PageParity.All => true,
                PageParity.Odd => page % 2 == 1,
                PageParity.Even => page % 2 == 0,
                _ => false
            };

            if (matchesParity)
                selected.Add(page);
        }

        if (request.Reverse)
            selected.Reverse();

        return selected;
    }
}
