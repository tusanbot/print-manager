# Print Manager

A Windows-first document preparation and print management system with a companion web panel.

## Product scope

- PDF and image ingestion, preview, page counting, reordering, extraction and removal.
- Batch image numbering and PDF generation.
- Composable page selection: ranges, odd/even, reverse order and unions of ranges.
- Print layout controls: paper size, orientation, scale, copies and pages per sheet.
- Manual duplex workflows with per-printer profiles and explicit paper re-feed guidance.
- Local-first Windows print agent, with a web panel that can connect to it securely.

## Architecture

- **Desktop:** .NET 10 LTS, WPF, C#.
- **Web:** React + TypeScript (planned).
- **Local API/agent:** ASP.NET Core (planned).
- **Persistence:** SQLite (planned).
- **Core:** UI-independent .NET libraries for domain contracts and page selection.
- **Documents:** PDF inspection, import metadata and non-destructive page transformations; previews are planned.

## Repository layout

```text
src/
  PrintManager.Core/          Domain contracts and page-selection engine
  PrintManager.Documents/     PDF and image inspection, metadata and conversion
  PrintManager.Desktop/       Windows WPF image preparation application
  PrintManager.LocalAgent/    Local print API and orchestration (planned)
  PrintManager.Web/           Web panel (planned)
tests/
  PrintManager.Core.Tests/    Core tests
  PrintManager.Documents.Tests/ PDF and image document-engine tests
docs/
  architecture.md
  page-selection.md
  pdf-ingestion.md
  pdf-page-operations.md
  image-ingestion-and-pdf.md
```

## Development status

Implemented:
- Deterministic page selection with range unions, odd/even filtering and reverse order.
- Read-only PDF inspection, page counting, SHA-256 source fingerprinting and import metadata.
- Non-destructive PDF page extraction, removal, reordering and merging.
- JPEG/PNG batch import, dimensions and SHA-256 metadata, deterministic image reordering, configurable page numbering and image-to-PDF conversion.
- Initial Windows WPF image preparation UI: batch import, selected-image preview, reorder/remove, configurable numbering and PDF export.
- Automated .NET build/test workflow.

Not yet implemented:
- PDF/image preview UI and PDF page rendering.
- Large-file bounded-memory PDF processing and preservation of advanced PDF structures.
- Image preview UI and additional image formats (TIFF, GIF, WebP, HEIC).
- PDF page preview/editing, dedicated local print agent and web-based printer discovery/job management.
- Desktop PDF/image printing through the Windows print dialog, including paper, orientation, margins, copies, page preview, page reordering, non-contiguous page selection (for example `1,3,5-7`), odd/even filtering, multi-page-per-sheet imposition (2, 4, 6, 9 or 16 logical pages per physical sheet), and guided manual duplex printing. N-up printing renders each selected PDF page into a fit-preserving cell on a physical sheet. Manual duplex submits front and back sides in separate print passes with configurable back-side sequence and a re-feed prompt; manual duplex is currently limited to one logical page per sheet to avoid ambiguous side pairing. Printer-specific paper re-feed orientation must be verified by the operator, preferably with a test sheet. Source PDFs and images remain unchanged. Actual-size scaling preserves PDF physical dimensions (PDF points converted to printer hundredths-of-an-inch); a page that cannot fit inside its assigned printable cell is rejected rather than clipped. After printer selection, the desktop app checks the driver's advertised paper-size list for the requested dimensions and rejects unsupported paper sizes or invalid printable areas before submission. The Windows print dialog selects the target printer and the app submits a spooler job; successful submission is not proof of physical output.
- Web panel, SQLite persistence and job/order management.

## Requirements

- .NET 10 SDK
- Windows 10/11 for desktop and printer integration

## Build and test

```powershell
dotnet test PrintManager.sln
```

The desktop project targets Windows WPF. The GitHub Actions workflow builds the full solution on Windows; core and document-engine libraries remain platform-independent.

## Design principles

1. Never modify source files in-place.
2. Make page-selection output deterministic and independently testable.
3. Keep document processing separate from UI and printer drivers.
4. Treat a physical sheet, a printed side (impression), and a logical document page as distinct quantities.
5. Do not claim a page was physically printed unless the operating system/driver provides sufficient status evidence.


## Windows PDF workspace

The desktop app now includes a PDF page workspace for importing multiple PDFs, viewing page counts and dimensions, selecting pages, extracting/removing pages to new files, and saving a reordered sequence. See [PDF workspace documentation](docs/pdf-workspace.md). Page thumbnails and drag-and-drop are not implemented yet.
