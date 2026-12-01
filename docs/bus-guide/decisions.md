# Key Decisions & Invariants ("Why It's Built This Way")

## Architectural Decision Records (ADRs)

### ADR-001: Compile with Windows' Built-In `.NET Framework 4.x` `csc.exe` (No `.csproj`, No .NET SDK, No NuGet)
- **Date:** 2026-11-27 (`9908a68`)
- **Decision:** Build the entire desktop app by invoking `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` directly from `build.ps1` against 4 built-in framework assemblies (`System`, `System.Core`, `System.Drawing`, `System.Windows.Forms`).
- **Why:**
  - Produces a tiny **~61 KB** single-file executable with zero runtime bundling (every Windows 10/11 machine already ships .NET Framework 4.x).
  - Eliminates any dependency on Visual Studio, .NET SDK, or NuGet packages for anyone verifying or compiling from source.
- **Rejected Alternatives:**
  - Self-contained .NET 8 single-file publish (produces 60–150 MB binaries).
  - Electron / Tauri / WebView2 (massive footprint and unnecessary complexity for a tray utility).
- **Consequence / Trap:** `v4.0.30319\csc.exe` is the **C# 5 compiler**. C# 6+ syntax (`?.`, `$""` interpolation, `nameof`, expression-bodied members, inline `out var`, `using var`, target-typed `new()`) **will fail compilation**.

---

### ADR-002: Dual Eviction Strategy — Dropbox COM `IExplorerCommand` vs. Native `CfSetPinState`
- **Date:** 2026-11-27 (`9908a68`)
- **Decision:** Use Dropbox's own Windows Shell context-menu command (`IExplorerCommand`, `Dropbox*EvictCommand*`) for Dropbox roots, and Windows' native `cldapi.dll` `CfSetPinState(..., CF_PIN_STATE_UNPINNED)` for OneDrive and other Cloud Files providers.
- **Why:**
  - OneDrive natively responds to `CF_PIN_STATE_UNPINNED` (`2`) via the Windows Cloud Files filter driver.
  - Dropbox's Windows Cloud Files provider exposes its official "Make online-only" action as a packaged COM `IExplorerCommand`; calling it ensures Dropbox's own sync engine tracks and performs the dehydration cleanly without desyncing Dropbox state.
  - Batching Dropbox evictions in groups of `15` with a `200ms` pause and per-file fallback (`EvictSingle`) prevents Shell/COM overload and isolates individual locked/busy files without failing an entire batch.
- **Consequence / Trap:** Shell COM activation (`IExplorerCommand`) **must execute on an STA thread** (`ApartmentState.STA`). `OffloadEngine.Execute` runs on a ThreadPool (MTA) thread when called from `MainForm.StartRun`, so it explicitly spawns and joins a dedicated STA thread for `EvictDropboxFiles`.

---

### ADR-003: Zero-Admin Per-User Architecture (`asInvoker`)
- **Date:** 2026-11-27 (`9908a68`)
- **Decision:** Require zero elevation (`level="asInvoker"` in `src/app.manifest`), store config/logs under `%LOCALAPPDATA%\SmartOnlineOnly`, install the optional autostart copy under `%LOCALAPPDATA%\Programs\SmartOnlineOnly`, and write only to `HKCU` registry keys.
- **Why:** Non-admin corporate or personal users should be able to download and run the tool safely with zero UAC prompts and a clean, self-contained uninstall.
- **Rejected Alternatives:** MSI/Inno Setup system-wide installer requiring admin privileges; Windows Service.

---

### ADR-004: Reparse-Tag Inspection Instead of Blindly Skipping `FileAttributes.ReparsePoint`
- **Date:** 2026-11-27 (`9908a68`)
- **Decision:** When walking subdirectories in `OffloadEngine.ScanRoot`, inspect `WIN32_FIND_DATA.dwReserved0` via `FindFirstFileW` and skip only `IO_REPARSE_TAG_MOUNT_POINT (0xA0000003)` and `IO_REPARSE_TAG_SYMLINK (0xA000000C)`.
- **Why:** On Windows Cloud Files, ordinary cloud-backed folders carry `FileAttributes.ReparsePoint` (with `IO_REPARSE_TAG_CLOUD_*` tags). Naively skipping all reparse points would skip every cloud subfolder; naively following all reparse points would risk infinite junction/symlink loops or escaping the sync root.

---

### ADR-005: Serve `/smartonlineonly` Assets via Cloudflare Worker Prefix Rewrite
- **Date:** 2026-11-27 (`f3959bd`, updating `9908a68`)
- **Decision:** Replace `"base_path": "/smartonlineonly"` in `site/wrangler.jsonc` with `"main": "worker.mjs"` + `"binding": "ASSETS"` so `site/worker.mjs` explicitly redirects `/smartonlineonly` -> `/smartonlineonly/`, strips the `/smartonlineonly` prefix before calling `env.ASSETS.fetch(...)`, and sets `Content-Disposition: attachment; filename="SmartOnlineOnly.exe"` and `Cache-Control: public, max-age=300` on binary downloads.
- **Why:** Gives deterministic prefix routing on the shared `nuchemweber.com` zone and ensures browsers trigger a clean file download with the exact filename `SmartOnlineOnly.exe` rather than rendering or misnaming the binary.
- **Consequence / Trap:** Because `"assets": { "directory": "../docs" }`, **everything inside `docs/` is bundled and served publicly at `https://nuchemweber.com/smartonlineonly/<path>`** on `wrangler deploy`.

---

### ADR-006: Procedural Icon Generation via PowerShell (`scripts/make-icon.ps1`)
- **Date:** 2026-11-27 (`9908a68`)
- **Decision:** Generate `assets/app.ico` (16/32/48/256 px PNG-embedded ICO), `assets/icon-256.png`, and `docs/icon.png` programmatically with `System.Drawing` in PowerShell as step 1 of `build.ps1`.
- **Why:** Keeps icon geometry reproducible in version-controlled code without needing Photoshop, Inkscape, or ImageMagick.

---

## Hard Invariants ("NEVER Break These")

1. **NEVER hydrate files while scanning.**
   - Always check `GetCompressedFileSizeW` first (`<= 0` means already online-only -> skip immediately).
   - Always pass `FILE_FLAG_OPEN_NO_RECALL` (`0x00100000`) to `CreateFileW` in both `TryGetPlaceholderState` and `SetUnpinnedNative`. Removing this flag would cause Windows to download gigabytes of cloud files during a scan.
2. **NEVER delete user files.**
   - Do not add `File.Delete` calls against any path inside a sync root. Offloading must strictly go through Dropbox `IExplorerCommand` or `CfSetPinState(..., CF_PIN_STATE_UNPINNED)`.
3. **NEVER offload unsynced or pinned files.**
   - Both gates in `OffloadEngine.ScanRoot` are mandatory:
     - `TryGetPlaceholderState` must succeed (`hr == 0`).
     - `pin != 1` (`CF_PIN_STATE_PINNED` must always be skipped).
     - `inSync == 1` (`CF_IN_SYNC_STATE_IN_SYNC` must be verified).
4. **NEVER skip Cloud Files directory placeholders when avoiding symlink loops.**
   - Never replace `IsSymlinkOrJunction` with a plain `(sub.Attributes & FileAttributes.ReparsePoint) != 0` check.
5. **NEVER invoke Dropbox `IExplorerCommand` on an MTA thread.**
   - Keep the explicit `ApartmentState.STA` thread wrapper in `OffloadEngine.Execute`.
6. **NEVER write C# 6+ syntax in `src/*.cs`.**
   - Until/unless the build system changes away from `.NET Framework 4.x` `csc.exe`, every C# file must remain valid C# 5 and compile cleanly with `/warn:4`.
7. **NEVER deploy `site/` without running `.\build.ps1` first.**
   - `docs/SmartOnlineOnly.exe` is gitignored (`docs/*.exe`). Running `npx wrangler deploy` from a fresh checkout without building first will deploy a landing page whose download button returns `404`.
8. **NEVER put secrets, PII, or private files in `docs/`.**
   - This is a public repository AND `docs/` is uploaded verbatim as Cloudflare Worker static assets.
9. **NEVER let `MediumFileLimitMB < SmallFileLimitMB`.**
   - Both `AppConfig.Load()` and `MainForm.SaveRulesFromUi()` enforce `MediumFileLimitMB >= SmallFileLimitMB`.
10. **NEVER let `UninstallSelf()` delete anything outside the fixed per-user app paths.**
    - Keep deletion strictly scoped to `%LOCALAPPDATA%\SmartOnlineOnly`, `%LOCALAPPDATA%\Programs\SmartOnlineOnly`, and the two `HKCU` registry entries.

---

## Subtle Traps to Watch Out For

- **Config vs. UI clamp discrepancy:** `AppConfig.Load()` accepts broader numeric ceilings (`SmallFileLimitMB <= 10000`, `KeepHours <= 8760`, `CheckIntervalHours <= 168`) than `MainForm`'s `NumericUpDown` controls (`5000`, `720`, `48`). Opening the UI clamps display values; editing any rule saves the clamped value back.
- **`DiscoverDropboxEvictClsid()` and `WindowsApps` ACLs:** Under standard `asInvoker` permissions, enumerating `%ProgramFiles%\WindowsApps` typically throws `UnauthorizedAccessException` and silently falls back to `DefaultDropboxEvictClsid = 0430E2DE-632B-4AD1-8F62-A53D61AE9C63`. Don't assume the regex scan succeeded just because Dropbox eviction works!
- **Windows `LastAccessTime` behavior:** NTFS may disable or throttle `LastAccessTime` updates on some machines (`fsutil behavior query disablelastaccess`). `OffloadEngine` takes `max(LastWriteTimeUtc, LastAccessTimeUtc)` as the best available proxy, which degrades gracefully to `LastWriteTimeUtc` if access timestamps are stale.
- **Version & SHA-256 drift:** Version metadata lives in 4 places (`src/AssemblyInfo.cs`, `src/app.manifest`, `src/Installer.cs`, `docs/index.html`) and the SHA-256 + file size live in `docs/index.html` and the GitHub Release notes. Updating one without the others creates checksum mismatches for security-conscious users.
