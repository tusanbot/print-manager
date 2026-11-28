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
- **Documents:** PDF inspection, import metadata, non-destructive page transformations and page rendering for desktop previews.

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
- Desktop print preparation for PDF and imported images, page preview/reordering/selection, first-sheet layout preview, paper/orientation/margins/scaling/copies/N-up controls, and guided manual duplex.
- Windows printer selection, driver-advertised paper-size and printable-area validation, and spooler submission with explicit non-physical-confirmation messaging.
- Automated .NET build/test workflow.

Not yet implemented:
- Large-file bounded-memory PDF processing and preservation of advanced PDF structures.
- Additional image formats beyond JPEG/PNG (TIFF, GIF, WebP, HEIC) and a dedicated image workspace.
- Web panel, local print agent, SQLite persistence, printer discovery and centralized job/order management.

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
