# PDF page operations

The document engine now includes a first implementation of page extraction, removal, reordering and merging.

## API

`PdfDocumentEditor` exposes four operations:

- `ExtractPages(source, pageNumbers, output)`: copies the requested one-based page numbers in the exact supplied order.
- `RemovePages(source, pageNumbersToRemove, output)`: writes all pages not in the removal set, preserving original order.
- `ReorderPages(source, pageOrder, output)`: requires a complete permutation of every source page number.
- `Merge(sourcePaths, output)`: appends pages from each source in the supplied file order.

## Safety guarantees

- Source files are opened in import mode and are never modified in place.
- Output must be a different path from every source file.
- Existing output files are never overwritten.
- Output is written to a unique temporary file in the destination directory and moved into place only after a successful save.
- Page numbers are one-based at the public API boundary.
- Cancellation is checked between page-copy operations and before publishing the output.
- Empty outputs, invalid page numbers and incomplete reorder sequences are rejected.

## Current limitations

- The implementation uses PDFsharp Core 6.2.4, a cross-platform package with an MIT license. The package supports modern .NET targets including .NET 10.
- PDFsharp's import model is object-based. It does not yet guarantee bounded memory usage for extremely large PDFs; large-document profiling and a streaming/low-memory backend remain required before claiming support for arbitrarily large files.
- Password-protected PDFs are not yet supported through a password-aware API.
- Bookmarks, outlines, forms, annotations, embedded files, digital signatures and document-level metadata are not yet guaranteed to survive page transformations. Do not use this first version for documents where preservation of those structures is mandatory.
- Rendering and preview generation are separate work and are not provided by this editor.

## Tests

The document-engine test project covers extraction, removal, reordering, merging, source preservation, overwrite protection, invalid page sequences and attempts to remove every page.
