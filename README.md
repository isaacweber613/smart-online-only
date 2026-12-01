# Smart Online-Only

A tiny, zero-admin Windows utility that keeps small and recently opened Dropbox and OneDrive files local while automatically offloading large idle files back to online-only.

Website & download: [nuchemweber.com/smartonlineonly](https://nuchemweber.com/smartonlineonly)

![Smart Online-Only window](docs/app-screenshot.png)

## Why

Cloud drives like Dropbox and OneDrive on Windows 11 download huge videos, zips, and media folders locally the moment you open or browse them, and often leave hundreds of gigabytes sitting on your SSD long after you finish working with them.

Smart Online-Only applies simple, predictable rules automatically in the background:

- **Small files (`< 50 MB`) always stay local** so Word documents, spreadsheets, PDFs, and everyday photos open instantly.
- **Medium files (`50–500 MB`)** stay local for **24 hours** after last opened or modified, then switch to online-only.
- **Large files (`500 MB+`)** stay local for **12 hours** after last opened or modified, then switch to online-only.

All thresholds and the check interval can be adjusted in the app.

## Safety

- **Never deletes files.** Uses Dropbox's built-in "Make online-only" command (`IExplorerCommand`) and Windows Cloud Files API (`CfSetPinState`) for OneDrive.
- **Never touches unsynced files.** Checks `CfGetPlaceholderInfo` (`CF_IN_SYNC_STATE_IN_SYNC`) before offloading any file.
- **Respects pinned files.** Anything you mark "Make available offline" (`CF_PIN_STATE_PINNED`) is always skipped.
- **Per-user, no admin required.** Installs into `%LOCALAPPDATA%\Programs\SmartOnlineOnly` only if you enable "Start automatically when I sign in to Windows", and includes a built-in Uninstall button.

## Requirements

- Windows 10 or Windows 11 (x64)
- Dropbox (Windows Cloud Files / Store integration) and/or OneDrive

## Build from source

Requires only Windows' built-in `.NET Framework 4.x` compiler (`csc.exe`) and PowerShell:

```powershell
.\build.ps1
```

Outputs `dist\SmartOnlineOnly.exe` (~61 KB) and `dist\SHA256SUMS.txt`.

## CLI flags

- `--background`: start silently in the system tray and run immediately.
- `--dry-run [--out path]`: scan without changing any files.
- `--run-once [--out path]`: run once headless and exit.
- `--uninstall`: remove startup entry, settings, and per-user install folder.

## Maintainer handover guide

For architecture diagrams, codebase reference, safety invariants, release steps, and roadmap, see [`docs/bus-guide/README.md`](docs/bus-guide/README.md).

## License

MIT
