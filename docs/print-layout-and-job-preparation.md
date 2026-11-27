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

This is preparation and validation only. It does not access a printer, submit a spooler job, or claim physical output. The Windows print adapter and printer capability discovery remain separate implementation steps.
