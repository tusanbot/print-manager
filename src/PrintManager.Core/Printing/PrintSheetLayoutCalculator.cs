namespace PrintManager.Core.Printing;

/// <summary>Physical dimensions and placement for a single print sheet. All values are millimetres.</summary>
public sealed record PrintSheetLayout
{
    public required double PaperWidthMm { get; init; }
    public required double PaperHeightMm { get; init; }
    public required double ContentLeftMm { get; init; }
    public required double ContentTopMm { get; init; }
    public required double ContentWidthMm { get; init; }
    public required double ContentHeightMm { get; init; }
    public required int Columns { get; init; }
    public required int Rows { get; init; }
    public required IReadOnlyList<PrintSheetCell> Cells { get; init; }
}

public sealed record PrintSheetCell
{
    public required int SlotIndex { get; init; }
    public required double LeftMm { get; init; }
    public required double TopMm { get; init; }
    public required double WidthMm { get; init; }
    public required double HeightMm { get; init; }
    public required double Scale { get; init; }
    public required double RenderedWidthMm { get; init; }
    public required double RenderedHeightMm { get; init; }
}

/// <summary>Pure layout calculations shared by preview and print adapters; source page dimensions are PDF points.</summary>
public static class PrintSheetLayoutCalculator
{
    public static PrintSheetLayout Calculate(PrintLayoutOptions options, double sourcePageWidthPoints, double sourcePageHeightPoints)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.Validate();
        if (!double.IsFinite(sourcePageWidthPoints) || sourcePageWidthPoints <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourcePageWidthPoints), "Page width must be a finite positive value.");
        if (!double.IsFinite(sourcePageHeightPoints) || sourcePageHeightPoints <= 0)
            throw new ArgumentOutOfRangeException(nameof(sourcePageHeightPoints), "Page height must be a finite positive value.");

        var (paperWidth, paperHeight) = options.PaperSize switch
        {
            PaperSize.A3 => (297d, 420d),
            PaperSize.A4 => (210d, 297d),
            PaperSize.A5 => (148d, 210d),
            PaperSize.Letter => (215.9d, 279.4d),
            PaperSize.Legal => (215.9d, 355.6d),
            _ => throw new ArgumentOutOfRangeException(nameof(options.PaperSize))
        };
        if (options.Orientation == PageOrientation.Landscape)
            (paperWidth, paperHeight) = (paperHeight, paperWidth);

        var contentWidth = paperWidth - options.MarginLeftMm - options.MarginRightMm;
        var contentHeight = paperHeight - options.MarginTopMm - options.MarginBottomMm;
        if (contentWidth <= 0 || contentHeight <= 0)
            throw new ArgumentException("Configured margins leave no printable content area.", nameof(options));

        var count = (int)options.PagesPerSheet;
        var columns = count == 2 && options.Orientation == PageOrientation.Portrait
            ? 1
            : (int)Math.Ceiling(Math.Sqrt(count));
        var rows = (int)Math.Ceiling((double)count / columns);
        var cellWidth = contentWidth / columns;
        var cellHeight = contentHeight / rows;
        var pageWidthMm = sourcePageWidthPoints * 25.4d / 72d;
        var pageHeightMm = sourcePageHeightPoints * 25.4d / 72d;
        var scale = options.ScaleMode == PageScaleMode.ActualSize
            ? 1d
            : Math.Min(cellWidth / pageWidthMm, cellHeight / pageHeightMm);
        var renderedWidth = pageWidthMm * scale;
        var renderedHeight = pageHeightMm * scale;

        if (renderedWidth > cellWidth + 1e-9 || renderedHeight > cellHeight + 1e-9)
            throw new InvalidOperationException("The page does not fit inside its assigned sheet cell at the selected scale.");

        var cells = new PrintSheetCell[count];
        for (var slot = 0; slot < count; slot++)
        {
            var row = slot / columns;
            var column = slot % columns;
            cells[slot] = new PrintSheetCell
            {
                SlotIndex = slot,
                LeftMm = options.MarginLeftMm + column * cellWidth,
                TopMm = options.MarginTopMm + row * cellHeight,
                WidthMm = cellWidth,
                HeightMm = cellHeight,
                Scale = scale,
                RenderedWidthMm = renderedWidth,
                RenderedHeightMm = renderedHeight
            };
        }

        return new PrintSheetLayout
        {
            PaperWidthMm = paperWidth,
            PaperHeightMm = paperHeight,
            ContentLeftMm = options.MarginLeftMm,
            ContentTopMm = options.MarginTopMm,
            ContentWidthMm = contentWidth,
            ContentHeightMm = contentHeight,
            Columns = columns,
            Rows = rows,
            Cells = cells
        };
    }
}
