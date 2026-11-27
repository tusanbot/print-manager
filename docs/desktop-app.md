# Windows desktop application — first UI slice

The first WPF desktop slice provides an image-to-PDF preparation workflow.

## Included
- Windows WPF application targeting .NET 10.
- Multi-select JPEG/PNG import using the existing image-import service.
- Image list with order, filename, pixel dimensions and file size.
- Preview of the selected image only.
- Move selected image up/down and remove it from the working list.
- Configurable numbering: enabled/disabled, start, increment, minimum digits, prefix/suffix, corner placement, font size, margin, text color and optional background.
- PDF export through the existing non-destructive image converter.
- Persian status and error messages.

## Run
On Windows 10/11 with the .NET 10 SDK, run:
`dotnet run --project src/PrintManager.Desktop/PrintManager.Desktop.csproj`

Or open PrintManager.sln in Visual Studio 2026 and set PrintManager.Desktop as the startup project.

## Current boundaries
This is the first UI slice, not the complete print application. PDF import, PDF page thumbnails, page-level selection/editing, print settings, printer discovery, print submission, manual duplex profiles and the local agent are not in this slice. The UI does not preload all source bitmaps.
