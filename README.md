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
  PrintManager.Desktop/       Windows WPF application (planned)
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
- Automated .NET build/test workflow.

Not yet implemented:
- PDF/image preview UI and PDF page rendering.
- Large-file bounded-memory PDF processing and preservation of advanced PDF structures.
- Image preview UI and additional image formats (TIFF, GIF, WebP, HEIC).
- WPF desktop, local print agent, printer discovery and print execution.
- Web panel, SQLite persistence and job/order management.

## Requirements

- .NET 10 SDK
- Windows 10/11 for desktop and printer integration

## Build and test

```powershell
dotnet test PrintManager.sln
```

The core and document-engine libraries are designed to be cross-platform-testable; Windows-specific printer integration will be isolated in the desktop/agent projects.

## Design principles

1. Never modify source files in-place.
2. Make page-selection output deterministic and independently testable.
3. Keep document processing separate from UI and printer drivers.
4. Treat a physical sheet, a printed side (impression), and a logical document page as distinct quantities.
5. Do not claim a page was physically printed unless the operating system/driver provides sufficient status evidence.
