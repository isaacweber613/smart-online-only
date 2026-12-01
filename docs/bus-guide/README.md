# If I Get Hit By A Bus: Smart Online-Only Master Index

> **Handover Guide for Future Maintainers & AI Coding Agents**
> Last verified: `2026-11-30` · Latest release: `v1.0.0` · Default branch: `main`

## Executive Summary

**Smart Online-Only** (`isaacweber613/smart-online-only`) is a lightweight, zero-admin, open-source Windows 10/11 utility (~61 KB single executable) paired with a static landing page and direct binary download hosted via Cloudflare Workers.

- **What it does:** Automatically keeps small and recently accessed Dropbox and OneDrive files local on disk while offloading large, idle files back to online-only placeholders to reclaim SSD space.
- **Who uses it:** Windows 10/11 (x64) end users running Dropbox (Windows Cloud Files / Store integration) and/or OneDrive who want automatic size-and-age-based hydration management without admin privileges or background bloat.
- **Core safety promise:** Never deletes files, never hydrates files during scans, never touches unsynced files (`CF_IN_SYNC_STATE_IN_SYNC`), and always skips pinned ("Make available offline") files (`CF_PIN_STATE_PINNED`).
- **Repository:** [github.com/isaacweber613/smart-online-only](https://github.com/isaacweber613/smart-online-only) (Public, MIT License, branch `main`)
- **Live Website:** [https://nuchemweber.com/smartonlineonly/](https://nuchemweber.com/smartonlineonly/)
- **Direct Download:** [https://nuchemweber.com/smartonlineonly/SmartOnlineOnly.exe](https://nuchemweber.com/smartonlineonly/SmartOnlineOnly.exe)
- **GitHub Releases:** [github.com/isaacweber613/smart-online-only/releases/latest](https://github.com/isaacweber613/smart-online-only/releases/latest)

## Tech Stack

| Layer | Technology | Notes |
| --- | --- | --- |
| Windows Desktop App | C# 5 / .NET Framework 4.x (`WinForms`) | Compiled directly with Windows' built-in `csc.exe` (no `.csproj`, no NuGet, no SDK install) |
| Cloud Offload APIs | Windows Cloud Files API (`cldapi.dll`) & Shell COM (`IExplorerCommand`) | `IExplorerCommand` for Dropbox; `CfSetPinState` for OneDrive & other CfApi providers |
| Build & Icon Generation | Windows PowerShell + `System.Drawing` | `build.ps1` invokes `scripts/make-icon.ps1` and `csc.exe` |
| Landing Page | Hand-written static HTML + CSS (`docs/index.html`) | Zero JS, zero bundler, zero external dependencies |
| Hosting & Routing | Cloudflare Workers + Static Assets (`site/worker.mjs`, `site/wrangler.jsonc`) | Serves `docs/` under `nuchemweber.com/smartonlineonly*` with prefix rewriting |

## Quick-Start Command Table

| Task | Command | Notes |
| --- | --- | --- |
| Build EXE & icons | `.\build.ps1` | Outputs `dist\SmartOnlineOnly.exe`, `dist\SHA256SUMS.txt`, and copies EXE to `docs\SmartOnlineOnly.exe` |
| Regenerate icons only | `.\scripts\make-icon.ps1` | Generates `assets\app.ico`, `assets\icon-256.png`, and `docs\icon.png` |
| Safe dry-run scan | `.\dist\SmartOnlineOnly.exe --dry-run --out .\dist\dryrun.txt` | Scans roots without modifying any cloud files; writes one-line summary |
| Headless single run | `.\dist\SmartOnlineOnly.exe --run-once --out .\dist\run.txt` | Executes offload once and exits (`0` = ok, `2` = failures) |
| Launch tray GUI | `.\dist\SmartOnlineOnly.exe` | Opens WinForms UI and performs an initial preview scan |
| Launch hidden in tray | `.\dist\SmartOnlineOnly.exe --background` | Starts hidden in system tray and immediately runs if enabled |
| Capture docs screenshot | `.\dist\SmartOnlineOnly.exe --screenshot .\docs\app-screenshot.png` | Runs preview scan, captures form PNG, and exits cleanly |
| Local Worker preview | `cd site; npx wrangler dev` | Runs the Cloudflare Worker locally against `../docs` |
| Deploy landing page + EXE | `.\build.ps1; cd site; npx wrangler deploy` | **Always run `.\build.ps1` first** so gitignored `docs\SmartOnlineOnly.exe` exists! |
| Lint / whitespace check | `git diff --check` | No test runner or linter is configured yet |

## Guide Navigation

Load only the file(s) needed for your current task:

| Document | Purpose |
| --- | --- |
| [architecture.md](architecture.md) | System diagrams (Mermaid), Cloud Files & COM offload flows, local state/registry storage, Worker routing, and security boundaries. |
| [codebase-map.md](codebase-map.md) | Full annotated directory tree, all entry points (CLI flags, UI events, Worker routes), and symbol-by-symbol reference for every source file. |
| [decisions.md](decisions.md) | Architectural Decision Records (ADRs), non-negotiable safety invariants, and subtle technical traps (C# 5 ceiling, reparse tags, STA threads, `docs/` asset bundling). |
| [access-and-ops.md](access-and-ops.md) | Services/dashboards map, credentials inventory (names & storage only), local dev/test runbook, full release & deploy procedure, rollback steps, and troubleshooting. |
| [roadmap.md](roadmap.md) | Verified live state (`v1.0.0`), open issues/PRs, code-verified quirks and technical debt, and a prioritized step-by-step plan for `v1.0.1` / `v1.1.0` / CI. |
| [READ-THIS-LAST.md](READ-THIS-LAST.md) | Candid orientation: the 5 most fragile parts of this repo, biggest time-wasting pitfalls, and an exact "first 5 minutes" checklist before making any edit. |

### Existing Repository Documentation

| File | Description |
| --- | --- |
| [../../README.md](../../README.md) | Public user-facing overview, safety guarantees, build command, and CLI flag summary. |
| [../../LICENSE](../../LICENSE) | MIT License. |
| [../../docs/index.html](../../docs/index.html) | Public marketing/download page deployed to `nuchemweber.com/smartonlineonly/`. |
