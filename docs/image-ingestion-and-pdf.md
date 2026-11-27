# Image ingestion and image-to-PDF conversion

The first image-engine implementation supports batch import of JPEG and PNG files, deterministic reordering, optional image numbering, and conversion to a new PDF.

## Import and metadata

- Supported formats: JPEG (.jpg/.jpeg) and PNG (.png).
- The file extension and encoded image format are both checked.
- Import metadata includes the source path, file name, byte length, pixel dimensions, SHA-256 fingerprint, import order, and import timestamp.
- Multi-file import preserves the caller's order.
- Reordering requires every imported image ID exactly once and changes only the in-memory manifest.

## Numbering

Image numbering is optional and is burned into the generated PDF page image. Settings include start number, increment, minimum digit count, prefix, suffix, one of four corner placements, font size, margin, text color, and optional background color.

The numbering overlay is rasterized by SkiaSharp before embedding. This avoids relying on PDF font embedding or a platform-specific font resolver in the PDF engine.

## PDF conversion

- Each image becomes one PDF page.
- Page dimensions follow the image's pixel dimensions at 96 DPI; aspect ratio is preserved.
- The requested manifest order is honored.
- Source files are fingerprint-checked before conversion and are never modified.
- The output must be a new .pdf path; existing files and source paths are never overwritten.
- The PDF is written to a temporary file and moved into place only after a successful save.
- The converter decodes and numbers one image at a time. It does not build an in-memory list of all decoded bitmaps. PDFsharp still retains the assembled PDF object model and embedded image data until save, so very large batches may consume substantial memory.

## Dependencies and licensing

SkiaSharp 3.119.2 is used for image inspection, decoding, and number overlays. SkiaSharp is MIT-licensed. Native runtime assets are included for Windows and Linux so the document-engine test workflow can execute on Linux as well as the target Windows desktop.

PDFsharp Core 6.2.4 embeds the JPEG/PNG data into PDF pages.

## Current limitations

- TIFF, GIF, WebP, HEIC, camera RAW and animated formats are not supported.
- The current implementation does not provide a thumbnail cache or interactive preview UI.
- PDF output is one image per page. Paper-size templates, fit/fill modes, margins, multi-image-per-sheet layouts and print-specific color management are future work.
- Numbering is rasterized into the page image; it is not selectable PDF text.
- A very large individual image still requires a decoded bitmap while it is processed. Processing is sequential, but there is not yet a tiled/region-based decoder for single extremely large images.
- EXIF orientation normalization and ICC color-profile conversion are not yet implemented. Image metadata is read for dimensions, but source pixels are not rewritten.

## Tests

The document-engine tests cover JPEG/PNG inspection, unsupported/mismatched formats, import ordering, manifest reordering, PDF page order and dimensions, source immutability, configurable numbering, invalid numbering options, changed-source detection and output overwrite protection.
