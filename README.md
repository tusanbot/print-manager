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
- **Core:** UI-independent .NET libraries for document processing, page selection, layout, print orchestration and calculations.

## Repository layout

```text
src/
  PrintManager.Core/          Domain contracts and page-selection engine
  PrintManager.Desktop/       Windows WPF application (planned)
  PrintManager.LocalAgent/    Local print API and orchestration (planned)
  PrintManager.Web/           Web panel (planned)
tests/
  PrintManager.Core.Tests/    Automated core tests
docs/
  architecture.md
  page-selection.md
```

## Development status

Initial foundation: domain model and deterministic page-selection engine. PDF rendering, image processing and physical printer integration are subsequent milestones.

## Requirements

- .NET 10 SDK
- Windows 10/11 for desktop and printer integration

## Build and test

```powershell
dotnet test
```

The core page-selection library is designed to be cross-platform-testable; Windows-specific printer integration will be isolated in the desktop/agent projects.

## Design principles

1. Never modify source files in-place.
2. Make page-selection output deterministic and independently testable.
3. Keep document processing separate from UI and printer drivers.
4. Treat a physical sheet, a printed side (impression), and a logical document page as distinct quantities.
5. Do not claim a page was physically printed unless the operating system/driver provides sufficient status evidence.
