# Architecture overview

## Local-first execution

The Windows application owns local files, printer discovery, Windows print queues and physical print orchestration. The web panel is a control surface; it must not pretend that a browser can directly control arbitrary local printers.

## Layers

- **Core:** platform-independent domain logic, page selection, document/job models and calculations.
- **Document adapters:** PDF rendering/manipulation and image decoding/numbering. Adapters must preserve source files.
- **Desktop:** WPF UI and printer profile management.
- **Local agent:** authenticated local API and job orchestration for the web panel.
- **Web:** React/TypeScript dashboard and document preparation UI.
- **Persistence:** SQLite for local projects, profiles and job history.

## Print pipeline

1. Ingest source documents and record metadata.
2. Build a non-destructive working document or page manifest.
3. Resolve page selection.
4. Apply N-up layout, scale, paper and orientation.
5. Resolve printer capabilities and profile.
6. For manual duplex, produce two independently inspectable passes and a paper re-feed instruction.
7. Submit the pass to the Windows print subsystem and record the OS/driver status.

A submitted job is not necessarily a physically completed job. UI status must distinguish queued, submitted, driver-reported completion, failed and unknown.

## Manual duplex

Do not assume a universal paper re-feed direction. Store per-printer feed behavior and provide a calibration workflow. The user must be able to preview/test the first and second passes before production use.

## Security

The local agent must bind to loopback by default, require an authenticated pairing token, validate request origin, and never expose arbitrary filesystem paths to a remote web client. LAN/remote access is a later opt-in feature with explicit device pairing and encrypted transport.
