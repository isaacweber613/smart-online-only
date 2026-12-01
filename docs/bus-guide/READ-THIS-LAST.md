# Read This Last (First 5 Minutes for the Next Agent)

Welcome. This codebase is refreshingly small (~1,600 lines of C#, ~23 lines of Worker JS, one static HTML page, and two PowerShell scripts), which makes it easy to underestimate. Read these five warnings before changing a single line.

---

## The 5 Most Fragile / Subtle Parts of This Codebase

1. **It compiles with C# 5 (`v4.0.30319\csc.exe`), NOT modern C#.**
   - Every modern instinct—`$"hello {x}"`, `obj?.Prop`, `nameof(Foo)`, `out int x`, `using var`, `=>` expression bodies—will immediately break `.\build.ps1`. Stick strictly to C# 5 syntax and keep `/warn:4` warning-free.
2. **`FILE_FLAG_OPEN_NO_RECALL` (`0x00100000`) is the thin line between a 2-second scan and downloading 500 GB.**
   - Opening a cloud placeholder file without `FILE_FLAG_OPEN_NO_RECALL` can trigger Windows Cloud Files to hydrate (download) the file from the cloud. Never touch `CreateFileW` flags in `src/CloudInterop.cs` without verifying that no hydration occurs on dehydrated placeholders.
3. **Cloud folders ARE reparse points.**
   - In `src/OffloadEngine.cs`, `IsSymlinkOrJunction` exists because Dropbox/OneDrive cloud directories themselves carry `FileAttributes.ReparsePoint`. If you "simplify" it to check `FileAttributes.ReparsePoint`, you will silently break scanning of every subfolder in Dropbox and OneDrive!
4. **Dropbox eviction MUST run on an STA thread via COM `IExplorerCommand`.**
   - Do not replace Dropbox's `EvictDropboxFiles` with `CfSetPinState` without thorough live testing against Dropbox's Windows Cloud Files client, and do not remove the dedicated `ApartmentState.STA` thread in `OffloadEngine.Execute`.
5. **`docs/` IS the live Cloudflare Workers asset bundle—and `docs/SmartOnlineOnly.exe` is gitignored.**
   - `site/wrangler.jsonc` points `"assets": { "directory": "../docs" }`.
   - Two consequences:
     - **Never** run `npx wrangler deploy` from `site/` before running `.\build.ps1`, or the live download link at `nuchemweber.com/smartonlineonly/SmartOnlineOnly.exe` will break (`404`) or serve a stale binary!
     - **Never** put anything private, secret, or scratch-like inside `docs/`—it is both a public GitHub repo and directly served on the open web.

---

## Biggest Time-Wasting Pitfalls to Avoid

- **Looking for a `.csproj` or running `dotnet build`:** There isn't one. Always build with `.\build.ps1`.
- **Forgetting to sync version + SHA-256 across all files on release:** Version lives in `src/AssemblyInfo.cs`, `src/app.manifest`, `src/Installer.cs`, and `docs/index.html`; the SHA-256 and KB size also live in `docs/index.html` and the GitHub Release notes. Always update all of them after running `.\build.ps1`.
- **Testing live eviction on your own real folders first:** Always test with `.\dist\SmartOnlineOnly.exe --dry-run --out .\dist\dryrun.txt` first! Remember `--dry-run` is completely read-only and skips the single-instance mutex.
- **Assuming `DiscoverDropboxEvictClsid()` is running cleanly:** Under standard non-admin permissions (`asInvoker`), listing `%ProgramFiles%\WindowsApps` usually fails silently and falls back to `DefaultDropboxEvictClsid` (`0430E2DE-632B-4AD1-8F62-A53D61AE9C63`). If Dropbox eviction suddenly stops working in a future Dropbox release, check that CLSID first!
- **Leaving a stale tray instance running while testing:** Closing `MainForm` hides it to the system tray instead of exiting. Either right-click the tray icon -> **Exit**, or stop `SmartOnlineOnly.exe` before rebuilding, otherwise `csc.exe` won't be able to overwrite `dist\SmartOnlineOnly.exe` if you launched it from `dist\`.

---

## First 5 Minutes Checklist (Before Making Any Edit)

1. **Check repo state & recent history:**
   ```powershell
   git status
   git log -n 10 --oneline
   ```
2. **Confirm the baseline build compiles cleanly right now:**
   ```powershell
   .\build.ps1
   ```
3. **Run a read-only dry-run to verify local behavior without touching any cloud files:**
   ```powershell
   .\dist\SmartOnlineOnly.exe --dry-run --out .\dist\dryrun.txt
   Get-Content .\dist\dryrun.txt
   ```
4. **Decide which surface you are changing:**
   - Desktop app (`src/*.cs`) -> Read `codebase-map.md` and the invariants in `decisions.md`.
   - Website / download routing (`docs/index.html`, `site/worker.mjs`, `site/wrangler.jsonc`) -> Read `architecture.md` (Section 3) and `access-and-ops.md` (Worker preview + deploy order).
   - Release (`v1.x.y`) -> Follow every step in `access-and-ops.md` ("Build, Release & Deploy Pipeline").
5. **Before committing:**
   - Re-run `.\build.ps1` (if any `src/` or `scripts/` file changed) and verify zero compiler warnings.
   - Run `git diff --check`.
   - Confirm no secrets, no personal file paths, and no build artifacts (`dist/`, `docs/SmartOnlineOnly.exe`) are staged.
