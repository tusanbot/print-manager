# Print layout and job preparation

The Core library contains platform-independent print preferences and a validated print-job request.

## Layout options

- Paper: A4, Letter, or Legal.
- Orientation: portrait or landscape.
- Scaling: fit to printable area or actual size.
- Pages per sheet: 1, 2, 4, 6, 9, or 16.
- Copies: 1–999.
- Margins: independently configurable from 0 to 100 mm on each edge.

PrintLayoutOptions.Validate() rejects unsupported enum values, invalid copy counts, and non-finite or out-of-range margins. Actual printer capabilities (paper sizes, printable area, duplex support, and hardware limits) must be checked against the selected printer before submission.

## Print job request

PrintJobRequest describes a source document, its page count, an optional ordered page list, and layout options. Calling Validate() checks the request and returns the pages in the requested order; a missing/empty selection means all pages in natural order. Invalid or duplicate page numbers are rejected.

The Windows desktop adapter submits the validated PDF to the Windows print spooler through `PrintDocument` and the standard printer-selection dialog. Fit mode scales each page proportionally into its assigned cell. Actual-size mode preserves the PDF page dimensions using the PDF point-to-inch conversion; if a page cannot fit in its cell, printing is stopped instead of silently clipping it. After printer selection, the adapter matches the requested A4/Letter/Legal dimensions against the driver's advertised paper sizes and rejects unsupported sizes or invalid printable areas before submission. Driver-reported capabilities can vary by model and driver version; physical output still requires verification on the target device. A successful `Print()` call confirms submission to the spooler only, not that paper was physically printed.

## Print-sheet preview

The desktop print-preparation window can render a preview of the first output sheet using the current page selection and order, paper size, orientation, margins, scaling mode, and pages-per-sheet setting. The dashed orange outline marks the user-configured content area. This is a software layout preview: the selected printer's hardware non-printable region is not included until a printer is selected, and the preview does not certify physical alignment or output quality. For multi-sheet jobs, the preview intentionally shows the first sheet only.
