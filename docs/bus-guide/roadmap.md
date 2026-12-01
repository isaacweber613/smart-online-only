# Current Status, In-Flight Work & Step-by-Step Roadmap

## Verified Current State (as of 2026-11-30)

- **Latest Release:** `v1.0.0` (`Smart Online-Only v1.0.0`), published `2026-11-27T16:38:14Z`, tag `v1.0.0` on commit `9908a68`.
  - Release assets: `SmartOnlineOnly.exe` (~61 KB) and `SHA256SUMS.txt`.
  - Published SHA-256: `9B47BEEB69584153948DD445A90EE13A742A8E1FD0B6B0F3808FDD991486A84D`.
- **Latest Commit on `main`:** `f3959bd` (`Serve /smartonlineonly assets via Worker prefix rewrite`, `2026-11-27`).
- **Live Website Status (verified `2026-11-30`):**
  - `https://nuchemweber.com/smartonlineonly` -> `307 Temporary Redirect` -> `https://nuchemweber.com/smartonlineonly/`
  - `https://nuchemweber.com/smartonlineonly/` -> `200 OK` (`text/html`)
  - `https://nuchemweber.com/smartonlineonly/SmartOnlineOnly.exe` -> `200 OK` (`application/octet-stream`, `Content-Disposition: attachment; filename="SmartOnlineOnly.exe"`, `Cache-Control: public, max-age=300`)
- **Open Pull Requests:** None (`0` open PRs on `isaacweber613/smart-online-only`).
- **Open Issues:** None (`0` open issues).
- **Active Feature Branches:** None (only `main`).

---

## Known Bugs, Quirks & Technical Debt (Code-Verified)

These items were identified by reading all source files in `src/`, `site/`, `scripts/`, and `build.ps1`:

1. **No CI/CD or Automated Checks (High Priority)**
   - No `.github/workflows/` exists. Compilation with `csc.exe`, Worker syntax checks, and GitHub Release creation are entirely manual.
2. **Per-User Installed Copy Doesn't Auto-Update on Upgrade (Medium Priority)**
   - In `src/Installer.cs`, `EnsureInstalledCopy()` is only invoked inside `SetAutoStart(true)`. If a user already enabled autostart in `v1.0.0` and later downloads and runs `v1.1.0` from `Downloads`, `_chkStartup.Checked` starts `true`, `CheckedChanged` never fires, and `%LOCALAPPDATA%\Programs\SmartOnlineOnly\SmartOnlineOnly.exe` remains stuck on `v1.0.0`.
3. **Dropbox CLSID Discovery Fails Silently Under Non-Admin `WindowsApps` ACLs (Medium Priority)**
   - `CloudInterop.DiscoverDropboxEvictClsid()` calls `Directory.GetDirectories("%ProgramFiles%\\WindowsApps", ...)` which throws `UnauthorizedAccessException` for standard `asInvoker` users and falls back to the hardcoded `DefaultDropboxEvictClsid`. If Dropbox rotates that CLSID in a future Store update, automatic discovery will not catch it unless it queries the registry (e.g., `HKCR\PackagedCom\ClassIndex` or `HKLM\SOFTWARE\Classes\CLSID` / AppX package info APIs) instead of listing `WindowsApps`.
4. **Approximate `EvictedBytes` on Partial Failure (Low Priority)**
   - `OffloadEngine.Execute` (lines 165–169) computes `rr.EvictedBytes = (long)(rr.EligibleBytes * ((double)evicted / rr.EligiblePaths.Count))`. When some files fail in a batch, freed bytes are estimated proportionally by file count instead of tracking each eligible file's exact size (`EligibleFiles` list of `(Path, Bytes)`).
5. **Minor Thread-Safety Race on `AppConfig` During Active Runs (Low Priority)**
   - `MainForm.StartRun` passes `_cfg` into `Task.Run(() => OffloadEngine.Execute(_cfg, ...))`, which mutates `TotalFreedBytes`, `LastRun*`, and calls `cfg.Save()` on a background thread while the user can simultaneously change rules on the UI thread (`SaveRulesFromUi()`).
6. **Numeric Range Mismatch Between `AppConfig.Load()` and `MainForm` Controls (Low Priority)**
   - `Config.cs` allows `SmallFileLimitMB <= 10000`, `KeepHours <= 8760`, `CheckIntervalHours <= 168`, whereas `MainForm.cs` clamps controls to `5000`, `720`, and `48`.
7. **Silent Exception Swallowing (Low Priority)**
   - Empty `catch { }` blocks in `ScanRoot`, `DiscoverSyncRoots`, `DiscoverDropboxEvictClsid`, `AppConfig.Load`, and `Installer.UninstallSelf` make diagnosing edge-case failures harder; logging unexpected errors (excluding expected `UnauthorizedAccessException` on system folders) would improve debuggability.
8. **Single-Instance UX (Low Priority)**
   - Launching a second instance displays a modal `MessageBox` instead of signaling the running tray instance to restore/focus `MainForm`.
9. **System Drive Bar Hardcoded to System Drive (`C:`) (Low Priority)**
   - `MainForm.RefreshDriveBar()` always queries `Path.GetPathRoot(Environment.SystemDirectory)`. Users whose Dropbox/OneDrive folders live on a secondary drive (e.g., `D:\`) still only see `C:\` free space.
10. **Undocumented Flags & Missing `--version` / `--help` (Low Priority)**
    - `--screenshot <path>` works in `Program.cs` but is not listed in `README.md`; there is no `--version` or `--help` flag.
11. **`OtherCfApi` Always Treated as Running (Low Priority)**
    - `CloudInterop.IsProviderRunning` returns `true` unconditionally for `CloudProviderKind.OtherCfApi`, and any non-Dropbox/OneDrive CfApi provider (e.g., iCloud Drive, Box Drive) is enabled by default without provider-specific testing.

---

## Prioritized Step-by-Step Continuation Plan

### Phase 1: Reliability & Packaging Hygiene (`v1.0.1`)
1. **Add GitHub Actions Windows CI workflow (`.github/workflows/ci.yml`)**:
   - Trigger on push/PR to `main`.
   - Run `.\build.ps1` on `windows-latest` to catch C# 5 syntax regressions and `/warn:4` warnings automatically.
   - Verify `dist\SmartOnlineOnly.exe --dry-run` exits `0`.
   - Check `site/worker.mjs` syntax (`node --check site/worker.mjs`).
2. **Auto-refresh installed EXE on startup when newer version runs**:
   - In `Installer.cs` / `MainForm_Load`, if `IsAutoStartEnabled()` is true and `CurrentExePath != InstalledExePath`, compare file version or hash and update `InstalledExePath` safely (with retry/fallback if the old copy is running).
3. **Track exact per-file bytes for eviction reporting**:
   - Replace `List<string> EligiblePaths` with a small `EligibleFile` DTO (`Path`, `OnDiskBytes`) so `EvictedBytes` is exact even when individual files fail or are locked.
4. **Harden `AppConfig` thread safety & align min/max constants**:
   - Define shared `public const int` min/max bounds on `AppConfig` and reference them in `MainForm.cs`.
   - Snapshot config rules before starting `Task.Run` and apply `TotalFreedBytes`/`LastRun*` updates back on the UI thread before saving.

### Phase 2: Provider Resilience & UX Polish (`v1.1.0`)
1. **Improve Dropbox CLSID discovery without `WindowsApps` filesystem listing**:
   - Query `HKCR\PackagedCom` / `HKLM\SOFTWARE\Classes` or Windows `PackageManager` metadata so non-elevated users reliably pick up future Dropbox `EvictCommand` CLSID changes.
2. **Improve multi-drive visibility**:
   - Show free space for the drive(s) containing enabled sync roots (or let the drive bar reflect the primary cloud root's volume if different from `C:\`).
3. **Better single-instance activation**:
   - Use a lightweight named `EventWaitHandle` (`Local\SmartOnlineOnly_ShowEvent`) or `WM_COPYDATA` / registered window message so launching the EXE a second time opens the existing tray window instead of popping a modal dialog.
4. **Add `--version` flag and optional `--verbose` logging**:
   - Make troubleshooting user bug reports easier without adding bloat.
5. **Single source of truth for version during build**:
   - Have `build.ps1` optionally read a single `VERSION` file (or validate that `AssemblyInfo.cs`, `app.manifest`, `Installer.cs`, and `docs/index.html` all match before succeeding) to prevent version/checksum drift.

### Phase 3: Distribution & Trust (Optional / As Adoption Grows)
1. **Automate GitHub Releases on tag push** (`.github/workflows/release.yml` running `build.ps1` and uploading `SmartOnlineOnly.exe` + `SHA256SUMS.txt`).
2. **Exclude `docs/bus-guide/` from Cloudflare static assets if desired** (e.g., via `.assetsignore` in `docs/` if you prefer internal handover docs not to be served under `/smartonlineonly/bus-guide/*`, though all content is already public-safe).
3. **Consider code signing (e.g., SignPath.io free OSS signing or Azure Trusted Signing)** if user adoption grows and SmartScreen warnings become a major friction point.
