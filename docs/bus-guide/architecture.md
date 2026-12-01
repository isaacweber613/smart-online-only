# System Architecture & Diagrams

Smart Online-Only consists of two independent runtime surfaces in one repository:

1. **The Windows Desktop Client (`src/*.cs` -> `SmartOnlineOnly.exe`)** — A single-file, zero-admin `.NET Framework 4.x` WinForms/CLI utility that discovers Windows Cloud Files sync roots, inspects placeholder state without hydrating files, and triggers provider-appropriate online-only eviction.
2. **The Web Distribution Surface (`docs/` + `site/`)** — A Cloudflare Worker with Static Assets serving the landing page and direct binary download at `https://nuchemweber.com/smartonlineonly/`, alongside GitHub Releases.

---

## 1. System Topology & Distribution Architecture

```mermaid
flowchart TD
    subgraph Build["Developer Build Machine (Windows)"]
        PS["build.ps1"]
        ICO["scripts/make-icon.ps1"]
        CSC["csc.exe (.NET 4.x)"]
        SRC["src/*.cs + app.manifest"]
        DIST["dist/SmartOnlineOnly.exe + SHA256SUMS.txt"]
        DOCSEXE["docs/SmartOnlineOnly.exe (gitignored)"]
        PS --> ICO
        PS --> CSC
        SRC --> CSC
        ICO -->|"assets/app.ico, docs/icon.png"| CSC
        CSC --> DIST
        DIST -->|"copied by build.ps1"| DOCSEXE
    end

    subgraph Distribution["Public Distribution"]
        GH["GitHub Releases (isaacweber613/smart-online-only)"]
        CF["Cloudflare Worker: smart-online-only-site"]
        ASSETS["Cloudflare Static Assets (bundle of docs/)"]
        CF --> ASSETS
    end

    DIST -->|"gh release create"| GH
    DOCSEXE -->|"npx wrangler deploy (from site/)"| ASSETS

    subgraph UserPC["End-User Windows 10/11 PC (Standard User, asInvoker)"]
        EXE["SmartOnlineOnly.exe"]
        REG["HKLM SyncRootManager & HKCU Run/Uninstall"]
        CFG["%LOCALAPPDATA%/SmartOnlineOnly/config.ini & activity.log"]
        CLD["cldapi.dll (CfGetPlaceholderInfo / CfSetPinState)"]
        COM["Shell COM IExplorerCommand (Dropbox EvictCommand)"]
        DBX["Dropbox Desktop (Cloud Files)"]
        OD["OneDrive / Other CfApi Providers"]

        EXE -->|"Read/Write"| CFG
        EXE -->|"Discover roots / Set autostart"| REG
        EXE -->|"Inspect state (NO_RECALL)"| CLD
        EXE -->|"Dropbox eviction (STA thread)"| COM
        EXE -->|"OneDrive eviction (CF_PIN_STATE_UNPINNED)"| CLD
        COM --> DBX
        CLD --> OD
    end

    GH -->|"User downloads EXE"| EXE
    CF -->|"https://nuchemweber.com/smartonlineonly/SmartOnlineOnly.exe"| EXE
```

---

## 2. Core Scan, Safety Filter & Offload Flow

```mermaid
flowchart LR
    START["OffloadEngine.Execute(cfg, dryRun)"] --> DISC["CloudInterop.DiscoverSyncRoots()"]
    DISC --> LOOP{"For each SyncRootInfo"}
    LOOP --> CHECK_EN["Check DisabledRoots & IsProviderRunning()"]
    CHECK_EN --> WALK["ScanRoot(): iterative stack walk"]

    subgraph PerDir["Directory Filter"]
        WALK --> SKIP_DIR{"Name is .dropbox.cache or .git?"}
        SKIP_DIR -->|Yes| NEXT_DIR["Skip directory"]
        SKIP_DIR -->|No| REPARSE{"ReparsePoint AND Symlink/Junction tag?"}
        REPARSE -->|Yes| NEXT_DIR
        REPARSE -->|No (includes Cloud Files dirs)| PUSH["Push to scan stack"]
    end

    subgraph PerFile["Per-File Safety Gate (Zero Hydration)"]
        WALK --> DISK["GetCompressedFileSizeW(path)"]
        DISK -->|"<= 0 bytes (already online-only)"| SKIP_F["Skip file"]
        DISK -->|"> 0 bytes"| PH["CfGetPlaceholderInfo (FILE_FLAG_OPEN_NO_RECALL)"]
        PH -->|"Failed / Not placeholder"| UNSYNC["UnsyncedSkippedCount++"]
        PH -->|"PinState == 1 (PINNED)"| PIN["PinnedKeptCount++"]
        PH -->|"InSyncState != 1"| UNSYNC
        PH -->|"InSync && Not Pinned"| SIZE{"onDisk < SmallFileLimitMB?"}
        SIZE -->|Yes| SMALL["SmallKeptCount++"]
        SIZE -->|No| AGE["ageHours = nowUtc - max(LastWriteUtc, LastAccessUtc)"]
        AGE -->|"ageHours < requiredHours"| RECENT["RecentKeptCount++"]
        AGE -->|"ageHours >= requiredHours"| ELIG["Add to EligiblePaths"]
    end

    ELIG --> GATE{"!dryRun && enabled && running && count > 0?"}
    GATE -->|No| REPORT["Add RootScanResult to RunReport"]
    GATE -->|Yes| KIND{"Provider Kind?"}
    KIND -->|"Dropbox (with CLSID)"| STA["Spawn STA Thread -> EvictDropboxFiles(batch=15, 200ms sleep)"]
    STA -->|"Batch fails"| FALLBACK["Fallback: EvictSingle per file"]
    KIND -->|"OneDrive / OtherCfApi"| NATIVE["SetUnpinnedNative -> CfSetPinState(UNPINNED=2)"]
    STA --> SAVE["Update cfg.TotalFreedBytes, LastRun*, Save() & AppendLog()"]
    FALLBACK --> SAVE
    NATIVE --> SAVE
```

---

## 3. Cloudflare Worker Request & Download Flow

```mermaid
sequenceDiagram
    participant Browser as User / Browser
    participant Edge as Cloudflare Edge (nuchemweber.com)
    participant Worker as site/worker.mjs
    participant Assets as env.ASSETS (../docs bundle)

    Browser->>Edge: GET /smartonlineonly
    Edge->>Worker: Route match: nuchemweber.com/smartonlineonly*
    Worker-->>Browser: 307 Temporary Redirect -> /smartonlineonly/

    Browser->>Edge: GET /smartonlineonly/
    Edge->>Worker: fetch(request, env)
    Worker->>Worker: Strip "/smartonlineonly" -> "/"
    Worker->>Assets: env.ASSETS.fetch("https://nuchemweber.com/")
    Assets-->>Worker: 200 OK (docs/index.html)
    Worker-->>Browser: 200 OK (text/html)

    Browser->>Edge: GET /smartonlineonly/SmartOnlineOnly.exe
    Edge->>Worker: fetch(request, env)
    Worker->>Worker: Strip "/smartonlineonly" -> "/SmartOnlineOnly.exe"
    Worker->>Assets: env.ASSETS.fetch("https://nuchemweber.com/SmartOnlineOnly.exe")
    Assets-->>Worker: 200 OK (application/octet-stream)
    Worker->>Worker: Inject Content-Disposition attachment & Cache-Control max-age=300
    Worker-->>Browser: 200 OK (triggers SmartOnlineOnly.exe download)
```

---

## 4. State, Configuration & Storage Schema

Smart Online-Only uses **no database**, **no cloud backend**, and **no telemetry**. All runtime state lives locally in the current Windows user's profile:

### Filesystem Locations

| Path | Created When | Format / Retention |
| --- | --- | --- |
| `%LOCALAPPDATA%\SmartOnlineOnly\config.ini` | First live run or UI setting change | Simple `Key=Value` INI text file (`AppConfig.Save()`) |
| `%LOCALAPPDATA%\SmartOnlineOnly\activity.log` | Any run (`--dry-run`, `--run-once`, GUI run, error, or "View Log") | Timestamped plain text (`yyyy-MM-dd HH:mm:ss \| <msg>`), auto-trimmed to the **last 300 lines** |
| `%LOCALAPPDATA%\Programs\SmartOnlineOnly\SmartOnlineOnly.exe` | Only when user enables "Start automatically when I sign in to Windows" | Copied self-executable (`Installer.EnsureInstalledCopy()`) |

### `config.ini` Schema (`src/Config.cs`)

| Key | Type | Default | Valid Range (`Load()`) | UI Range (`MainForm`) | Purpose |
| --- | --- | --- | --- | --- | --- |
| `SmallFileLimitMB` | `int` | `50` | `1..10000` | `1..5000` | Files strictly below this size (in MiB) always stay local |
| `MediumFileLimitMB` | `int` | `500` | `10..50000` (clamped `>= SmallFileLimitMB`) | `10..50000` | Upper bound for medium tier; files `>=` this use `LargeKeepHours` |
| `MediumKeepHours` | `int` | `24` | `1..8760` | `1..720` | Idle hours before offloading medium files (`[Small, Medium)`) |
| `LargeKeepHours` | `int` | `12` | `1..8760` | `1..720` | Idle hours before offloading large files (`>= Medium`) |
| `CheckIntervalHours` | `int` | `2` | `1..168` | `1..48` | Background `System.Windows.Forms.Timer` interval |
| `Enabled` | `bool` | `true` | `true` / `false` | Active / Paused toggle | Enables or pauses automatic scheduled runs (and `--background` initial run) |
| `DisabledRoots` | `string` | `""` | Pipe-delimited (`\|`) paths | ListView checkboxes | Case-insensitive set of `SyncRootInfo.LocalPath` roots excluded from offloading |
| `TotalFreedBytes` | `long` | `0` | `>= 0` | Read-only footer | Cumulative bytes offloaded across live runs |
| `LastRunSummary` | `string` | `"Not run yet"` | Free text | Read-only footer | Human-readable summary of last live run |
| `LastRunLocalTime` | `string` | `""` | `yyyy-MM-dd h:mm tt` | Read-only footer | Local timestamp of last live run |

### Windows Registry Touchpoints

| Hive & Key | Access | Purpose |
| --- | --- | --- |
| `HKLM\SOFTWARE\Microsoft\Windows\CurrentVersion\Explorer\SyncRootManager\<id>\UserSyncRoots` | Read-only | Discovers all Cloud Files sync roots registered for the current user's SID |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` (value `SmartOnlineOnly`) | Read / Write / Delete | Auto-start entry: `"<InstalledExePath>" --background` |
| `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\SmartOnlineOnly` | Write / Delete | Registers per-user entry in Windows "Installed apps" / Programs & Features |

### Process Synchronization

- **Single-instance named mutex:** `Local\SmartOnlineOnly_SingleInstance` (session-scoped, checked only for GUI mode when `--screenshot` is not supplied).

---

## 5. Security & Trust Boundaries

1. **Zero Elevation (`asInvoker`):** `src/app.manifest` enforces `<requestedExecutionLevel level="asInvoker" uiAccess="false"/>`. The app never requests UAC elevation and only writes to `%LOCALAPPDATA%` and `HKCU`.
2. **Zero Network Access:** The Windows executable makes **zero** outbound or inbound network calls—no update checks, no analytics, no telemetry. All cloud syncing is performed exclusively by the user's installed Dropbox/OneDrive clients.
3. **Non-Destructive File Operations:** The executable never calls `File.Delete` on user data. Eviction is delegated solely to Dropbox's own Shell command (`IExplorerCommand`) or Windows' native Cloud Files pin API (`CfSetPinState`), and only after verifying `CF_IN_SYNC_STATE_IN_SYNC == 1` and `CF_PIN_STATE_PINNED != 1`.
4. **Uninstall Blast Radius:** `Installer.UninstallSelf()` only deletes `HKCU\...\Run\SmartOnlineOnly`, `HKCU\...\Uninstall\SmartOnlineOnly`, `%LOCALAPPDATA%\SmartOnlineOnly`, and (via a delayed hidden `cmd.exe` `ping` + `rmdir /s /q`) the fixed `%LOCALAPPDATA%\Programs\SmartOnlineOnly` folder. It never deletes cloud folders or arbitrary directories.
5. **Code Signing & SmartScreen:** Releases are currently **not** commercially Authenticode-signed. Users rely on the published SHA-256 checksum (in `docs/index.html` and GitHub Release `SHA256SUMS.txt`) and/or building from source.
6. **Public Web Surface:** `site/worker.mjs` serves only static assets from `../docs` under `/smartonlineonly/` and returns `404` for any path not starting with `/smartonlineonly/`. Because `docs/` is the Workers asset root, **nothing sensitive may ever be placed in `docs/`**.

---

## 6. External Service Integrations

| Service | Direction | How Used |
| --- | --- | --- |
| **Dropbox Desktop (Windows Cloud Files)** | Local OS COM / Registry | Sync root discovery (`Dropbox!*` in `SyncRootManager`), process check (`Dropbox.exe`), and COM `IExplorerCommand` eviction (`EvictCommand` CLSID). |
| **Microsoft OneDrive (Windows Cloud Files)** | Local OS Win32 API / Registry | Sync root discovery (`OneDrive!*` in `SyncRootManager`), process check (`OneDrive.exe`), and `cldapi.dll` (`CfGetPlaceholderInfo`, `CfSetPinState`). |
| **Other Windows CfApi Providers** | Local OS Win32 API / Registry | Any other `SyncRootManager` entry for the current user SID is classified as `OtherCfApi` and managed via `CfSetPinState`. |
| **Cloudflare Workers & DNS** | Hosting | Hosts `smart-online-only-site` on route `nuchemweber.com/smartonlineonly*` (zone `nuchemweber.com`). |
| **GitHub** | Source & Releases | Public Git repository, issue tracker, and tagged binary release hosting (`v1.0.0`). |
