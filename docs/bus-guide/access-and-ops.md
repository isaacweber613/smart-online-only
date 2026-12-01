# Access Map, Credentials Inventory & Operations Runbook

## Services & Dashboards

| Service | Resource / URL | Purpose | Auth Method |
| --- | --- | --- | --- |
| **GitHub Repository** | `https://github.com/isaacweber613/smart-online-only` | Public source hosting, issue tracker, Git tags & Releases (`SmartOnlineOnly.exe` + `SHA256SUMS.txt`) | GitHub account (`gh auth login` / git credentials) |
| **Cloudflare Workers** | Worker `smart-online-only-site` on zone `nuchemweber.com` | Serves landing page and direct EXE download at `https://nuchemweber.com/smartonlineonly*` | Cloudflare account (`npx wrangler login` or `CLOUDFLARE_API_TOKEN`) |
| **Cloudflare DNS** | Zone `nuchemweber.com` | Hosts apex domain routing `/smartonlineonly*` to the Worker | Cloudflare dashboard |

> **No other services exist:** There is no database, no auth provider, no CI/CD runner (yet), no analytics, and no error-tracking backend.

---

## Environment Variables & Secrets Inventory

The desktop application uses **zero** environment variables or secrets. Deployment tooling uses standard CLI authentication:

| Variable / Credential | Required For | Where Stored | Optional / Required |
| --- | --- | --- | --- |
| `CLOUDFLARE_API_TOKEN` | Non-interactive `npx wrangler deploy` (e.g., future CI) | Local shell env or future GitHub Actions Secret (or omit locally and use `npx wrangler login` OAuth session) | Optional locally; Required in CI |
| `CLOUDFLARE_ACCOUNT_ID` | Non-interactive `npx wrangler deploy` when account has multiple accounts | Local shell env or future GitHub Actions Secret | Optional (Wrangler resolves automatically for single-account logins) |
| `GH_TOKEN` / `gh auth` | Creating/updating GitHub Releases (`gh release create`) | GitHub CLI credential store / Windows Credential Manager | Required for release publishing |

> **Security reminder:** Never commit `.env` files, API tokens, or Cloudflare account IDs to this repository or inside `docs/`.

---

## Local Development & Testing Runbook

### Prerequisites (Windows 10/11 x64)
- PowerShell 5.1+ (built into Windows)
- `.NET Framework 4.x` `csc.exe` at `C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe` (built into Windows 10/11)
- Node.js + `npx` (only required for testing/deploying the Cloudflare Worker in `site/`)
- Optional for live integration testing: Dropbox (Windows Cloud Files / Store integration) and/or OneDrive signed in on the test Windows user account

### 1. Build the Desktop Executable

```powershell
.\build.ps1
```

Expected output:
- Regenerates `assets\app.ico`, `assets\icon-256.png`, and `docs\icon.png`.
- Compiles all `src\*.cs` with `/warn:4` (must produce **zero warnings and zero errors**).
- Writes `dist\SmartOnlineOnly.exe` (~61 KB), `dist\SHA256SUMS.txt`, and copies the binary to `docs\SmartOnlineOnly.exe`.
- Prints the built size and SHA-256 hash.

### 2. Safe Non-Destructive Smoke Test (`--dry-run`)

```powershell
.\dist\SmartOnlineOnly.exe --dry-run --out .\dist\dryrun.txt
Get-Content .\dist\dryrun.txt
```

- Verifies sync root discovery (`HKLM\...\SyncRootManager`), placeholder inspection (`CfGetPlaceholderInfo`), and rule evaluation without changing any file's pin or hydration state.
- Check exit code (`$LASTEXITCODE` should be `0`) and inspect `%LOCALAPPDATA%\SmartOnlineOnly\activity.log`.

### 3. GUI & Tray Verification

```powershell
.\dist\SmartOnlineOnly.exe
```

Verify manually:
- Window renders cleanly at high DPI (`PerMonitorV2`).
- System drive bar shows accurate free/total space.
- Detected Dropbox/OneDrive roots appear with accurate provider names, on-disk sizes, and eligible counts.
- Changing any rule immediately persists to `%LOCALAPPDATA%\SmartOnlineOnly\config.ini`.
- Closing the window hides to the system tray (does not exit); right-clicking the tray icon and choosing **Exit** terminates the process.
- Verify "Scan Preview" updates counts without offloading files.

### 4. Refresh Documentation Screenshot (When UI Changes)

```powershell
.\dist\SmartOnlineOnly.exe --screenshot .\docs\app-screenshot.png
```

> **Privacy check before committing a screenshot:** Inspect `docs\app-screenshot.png` to ensure no private personal folder names or sensitive paths are exposed in the folder list!

### 5. Local Landing Page & Worker Testing

```powershell
cd site
npx wrangler dev
```

Open the local dev URL at `/smartonlineonly` and verify:
- `/smartonlineonly` redirects `307` -> `/smartonlineonly/`
- `/smartonlineonly/` returns `200 OK` HTML with icon and screenshot rendering properly
- `/smartonlineonly/SmartOnlineOnly.exe` returns `200 OK` with `Content-Disposition: attachment; filename="SmartOnlineOnly.exe"`
- `/other-path` returns `404 Not found`

---

## Build, Release & Deploy Pipeline (Step-by-Step)

Because there is no automated CI/CD workflow yet, follow this exact checklist for every new release (e.g., `v1.0.1` or `v1.1.0`):

### Step 1: Bump Version Numbers Everywhere
Update the version string in all 4 locations:
1. `src/AssemblyInfo.cs` (`AssemblyVersion` and `AssemblyFileVersion`, e.g., `"1.0.1.0"`)
2. `src/app.manifest` (`assemblyIdentity version="1.0.1.0"`)
3. `src/Installer.cs` (`public const string AppVersion = "1.0.1";`)
4. `docs/index.html` (`Version 1.0.1` in `.meta`)

### Step 2: Build & Record Checksum + Size
```powershell
.\build.ps1
```
Note the exact `SHA256` hash and `KB` size printed by `build.ps1` (and saved in `dist\SHA256SUMS.txt`).

### Step 3: Update Checksum & Size in Docs
1. Update the SHA-256 hash and download button KB size in `docs/index.html`.
2. Update the approximate KB size in `README.md` if it changed meaningfully.
3. If UI changed, refresh `docs/app-screenshot.png` via `--screenshot` and inspect it visually.

### Step 4: Verify Clean Build & Dry Run
```powershell
.\dist\SmartOnlineOnly.exe --dry-run --out .\dist\dryrun.txt
Get-Content .\dist\dryrun.txt
git diff --check
```

### Step 5: Commit, Tag, and Push to GitHub
```powershell
git add -A
git commit -m "Release v1.0.1: <concise summary>"
git tag -a v1.0.1 -m "Smart Online-Only v1.0.1"
git push origin main --follow-tags
```

### Step 6: Publish GitHub Release
```powershell
gh release create v1.0.1 dist\SmartOnlineOnly.exe dist\SHA256SUMS.txt `
  --repo isaacweber613/smart-online-only `
  --title "Smart Online-Only v1.0.1" `
  --notes "<changelog + SHA-256>"
```

### Step 7: Deploy Landing Page & Direct Download to Cloudflare Workers
Ensure `docs\SmartOnlineOnly.exe` matches the just-built binary (it was copied by `build.ps1`), then deploy:

```powershell
cd site
npx wrangler deploy
```

### Step 8: Verify Live Production Endpoints
```powershell
curl.exe -sI https://nuchemweber.com/smartonlineonly
curl.exe -sI https://nuchemweber.com/smartonlineonly/
curl.exe -sI https://nuchemweber.com/smartonlineonly/SmartOnlineOnly.exe
```
Confirm:
- `/smartonlineonly` -> `307` to `https://nuchemweber.com/smartonlineonly/`
- `/smartonlineonly/` -> `200 OK` (`Content-Type: text/html`)
- `/smartonlineonly/SmartOnlineOnly.exe` -> `200 OK` (`Content-Disposition: attachment; filename="SmartOnlineOnly.exe"`)
- Download the live EXE to a temp path and confirm `(Get-FileHash -Algorithm SHA256 <file>).Hash` matches `docs/index.html` and the GitHub Release `SHA256SUMS.txt`!

---

## Rollback Procedure

### Rolling Back the Cloudflare Worker / Website
1. Check out the previous good tag (`git checkout v1.0.0`), OR use Cloudflare's built-in rollback:
   ```powershell
   cd site
   npx wrangler deployments list
   npx wrangler rollback
   ```
2. If redeploying from a previous tag, remember to run `.\build.ps1` first (or download that release's `SmartOnlineOnly.exe` into `docs\SmartOnlineOnly.exe`) before running `npx wrangler deploy`.

### Rolling Back a Broken GitHub Release
- Do **not** silently overwrite an existing tag's binary (breaks SHA-256 verification for users).
- Either mark the broken release as a pre-release / add a warning note and ship a new patch release (`v1.0.2`), or revert the commit on `main` and publish a new versioned tag.

---

## Common Failure Modes & Fixes

| Symptom | Likely Cause | Fix |
| --- | --- | --- |
| `build.ps1` fails with CS1xxx/CS8xxx syntax errors | Used C# 6+ syntax (`?.`, `$""`, `nameof`, `out var`) with `.NET 4.x` `csc.exe` | Rewrite using C# 5 syntax (`string.Format`, explicit `out` declarations, standard `if (x != null)`). |
| `nuchemweber.com/smartonlineonly/SmartOnlineOnly.exe` returns `404` after deploy | Deployed `site/` without running `.\build.ps1` first (`docs/SmartOnlineOnly.exe` is gitignored) | Run `.\build.ps1` from repo root, verify `docs\SmartOnlineOnly.exe` exists, then run `cd site; npx wrangler deploy`. |
| "No supported cloud folders detected" in GUI | Dropbox/OneDrive is not using Windows Cloud Files (`SyncRootManager`) or is running under a different Windows user SID | Check `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager` in Registry Editor; verify Dropbox is updated to the Windows Cloud Files integration. |
| Dropbox files are detected as eligible, but `Failed > 0` during Run Now | Dropbox desktop app is paused/closed, file is currently open/locked, or Dropbox changed its `EvictCommand` COM CLSID | Verify Dropbox is running (`Dropbox.exe`), check `%LOCALAPPDATA%\SmartOnlineOnly\activity.log`, and inspect Dropbox's `AppxManifest.xml` or `HKCR\PackagedCom` for the current `Dropbox*EvictCommand*` CLSID. |
| OneDrive files stay local after `CfSetPinState` returns success | OneDrive client is paused, offline, or still processing the unpin dehydration queue | Verify `OneDrive.exe` is running and signed in; Windows/OneDrive dehydrates unpinned placeholders asynchronously once `CF_PIN_STATE_UNPINNED` is set. |
| Files that were recently read get offloaded too early | NTFS `LastAccessTime` updates disabled on the volume | Check `fsutil behavior query disablelastaccess`; note that `OffloadEngine` falls back to `LastWriteTimeUtc` when access times do not update. |
| Windows SmartScreen warns "Windows protected your PC" | Binary is unsigned (no Authenticode certificate) | Expected for unsigned OSS builds; verify SHA-256 against GitHub Release / `docs/index.html` or compile locally with `.\build.ps1`. |
