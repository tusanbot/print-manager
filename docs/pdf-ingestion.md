# PDF ingestion

The first document-engine milestone adds read-only PDF inspection.

## Current behavior

- Accepts a local PDF path.
- Rejects unsupported extensions and missing files with explicit exceptions.
- Computes a SHA-256 fingerprint using a buffered, asynchronous file stream.
- Reads the PDF page count through PdfPig.
- Returns an immutable ImportedDocument descriptor with source path, file size, hash, page count and import timestamp.
- Does not write to, rename, or replace the original file.

## Memory and performance

The hash is computed as a stream with a 128 KiB buffer. The inspector does not render pages into bitmaps or create an in-memory page collection. PDF parsing still has a cost that depends on document structure and must be profiled against large and malformed real-world files.

## Important boundary

This milestone is inspection only. It does not yet render previews, extract or delete pages, merge PDFs, or create output PDFs. Those operations will be implemented as non-destructive transformations that write to a separate workspace/output path.

## Dependency

The PDF reader is the PdfPig package. Its upstream project documents PDF reading and basic PDF creation; its API is still pre-1.0, so package upgrades must be deliberate and covered by tests. Confirm the exact package license and notices before distributing a bundled commercial product.
