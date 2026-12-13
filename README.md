# WinClip

A lightweight, privacy-first clipboard history tray app for Windows — the
Windows counterpart to the GNOME/Wayland version. No polling, no keyboard
hooks, no database, no network, no telemetry.

Windows already ships clipboard history on `Win+V`; WinClip differentiates on
privacy (sensitive-content filtering, respected opt-outs, opt-in encrypted
persistence), keyboard-first interaction, and simple developer-friendly
controls.

![WinClip icon](src/WinClip.App/Assets/WinClip.png)

## Features (MVP)

- **Text-only history**, in memory, bounded (default 100 unpinned entries;
  pinned entries are exempt from the bound and from expiration)
- **Event-driven monitoring** via `WM_CLIPBOARDUPDATE` (`AddClipboardFormatListener`) — zero polling
- **Global hotkey** (default `Ctrl+Shift+V`, configurable) via `RegisterHotKey`,
  opened near the cursor with search and full keyboard navigation
- **Quick paste** back into the previously focused app (`SendInput` Ctrl+V)
- **Duplicate detection** (re-copying moves an entry to the front)
- **Pinned entries**, pause/resume monitoring (tray menu), configurable
  expiration (never / 1h / 24h / 7d / 30d)
- **Application exclusion list** — copies made in e.g. `keepass.exe` are never recorded
- **Secret filtering** (best-effort): private-key blocks, AWS access keys,
  Luhn-valid card numbers, US SSNs
- **Optional persistence**, encrypted with DPAPI (current-user scope), off by default
- **Optional clear-on-session-lock**, start-on-login (per-user `Run` key),
  light/dark/system themes
- Single instance, runs as standard user — no administrator rights, no service

### Privacy defaults

| | Default |
|---|---|
| Network / telemetry | none, ever |
| Persistence | off (history lives in RAM only) |
| Sensitive-data filtering | on |
| Clear on session lock | off (configurable) |
| Source-app names | shown only in memory; never written to disk |

WinClip also honours the `ExcludeClipboardContentFromMonitorProcessing`
clipboard format: when a password manager sets it, the copy is not recorded
at all. Clipboard contents are never logged.

### Known limits (by design/platform)

- Secret detection is a safety net, not a guarantee — arbitrary passwords and
  tokens are not recognisable, and false positives are possible.
- Quick-paste into an *elevated* app can be blocked by Windows UIPI. The text
  is still placed on the clipboard, so a manual Ctrl+V finishes the job.
- Text only: images and files are ignored.
- Requires Windows 10 19041+ (created for Windows 11); x64 and ARM64.

## Keyboard

| Key | Action |
|---|---|
| `Ctrl+Shift+V` (configurable) | toggle history popup |
| `↑` / `↓` | navigate |
| `Enter` | paste selected entry into the previous app |
| `Ctrl+P` | pin / unpin selected entry |
| `Del` | delete selected entry (while search box is empty) |
| `Esc` | close popup |

Double-clicking a tray icon also toggles the popup; the tray context menu has
pause/resume, start-on-login, clear, settings, and exit.

## Build & run

Requires the [.NET 10 SDK](https://dotnet.microsoft.com/download) (LTS).
On Windows, from the repo root:

```powershell
dotnet build WinClip.slnx
dotnet test WinClip.slnx
dotnet run --project src/WinClip.App
```

Self-contained single-file executable (~no prerequisites on Windows 10/11):

```powershell
dotnet publish src/WinClip.App -c Release -r win-x64 --self-contained true -p:PublishSingleFile=true
# or: -r win-arm64
```

Because `EnableWindowsTargeting` is set, the app also *compiles* on Linux
(useful for CI), but it only *runs* on Windows.

## Architecture

The spec's layering, mapped to two projects so the pure logic is testable
anywhere:

```
src/
  WinClip.Core/        (net10.0, no Windows APIs — fully unit-tested)
    ClipboardEntry        immutable history record
    HistoryManager        bounded, thread-safe, pinned-aware in-memory store
    ClipboardPipeline     paused → excluded → oversized → sensitive → history
    SensitiveDataFilter   best-effort secret shapes (Luhn-checked cards)
    RetentionPolicy       expiration rules (pinned never expires)
    AppSettings           config model, clamping, hotkey parser, exclusions
    SettingsStore         atomic local JSON in %LOCALAPPDATA%\WinClip
    IHistoryStorage       persistence abstraction
  WinClip.App/         (net10.0-windows, WPF + WinForms NotifyIcon)
    Core/
      ClipboardMonitor    WM_CLIPBOARDUPDATE listener (no polling)
      PasteService        clipboard restore + focus + SendInput Ctrl+V
      WinClipApplication  composition root / lifecycle
    Infrastructure/
      Win32Interop        the few P/Invokes WinClip needs
      HotkeyManager       RegisterHotKey on a hidden host window
      EncryptedStorage    DPAPI (current-user) history persistence
      StartupManager      HKCU Run key start-on-login
    Presentation/
      TrayIconHost        NotifyIcon + context menu
      HistoryPopup        search + keyboard navigation popup
      SettingsWindow      settings form
      ThemeManager        light/dark/system resource dictionaries
tests/WinClip.Tests/   xUnit tests for WinClip.Core (49 tests)
```

Clipboard flow:

```
Windows Clipboard Update ─► ClipboardMonitor ─► ClipboardPipeline ─► HistoryManager
  (WM_CLIPBOARDUPDATE)      (honours            (paused / excluded   (in-memory,
                              Exclude…Format)    app / oversized /    bounded,
                                                 sensitive)           pinned-aware)
```

Deliberately avoided: databases, a Windows service, cloud anything, global
keyboard hooks, and architectural frameworks. Configuration is one JSON file
(`%LOCALAPPDATA%\WinClip\settings.json`); DPAPI history, when enabled, lives
in `%LOCALAPPDATA%\WinClip\history.dat` and is bound to the current user on
this machine.

## CI/CD

`.github/workflows/ci.yml` runs on every push/PR: portable-core tests and an
app compile-check on Linux, plus a full Windows build, tests, vulnerability
scan (`dotnet list package --vulnerable`), and self-contained x64/ARM64
artifacts. Pushing a `v*` tag runs `release.yml`, which publishes zips and
creates a GitHub release (with optional code signing when certificate
secrets are configured). Dependabot keeps NuGet and Actions pinned current.

## Status

MVP, ~2,500 lines of application code including XAML (core + Windows app,
excluding tests). Not yet exercised on a live Windows desktop — the core logic is
unit-tested, and the Windows app is compile-verified, but first-run items to
confirm on Windows are noted in the project history (tray balloon display,
paste into elevated apps, and DPI behaviour across monitors).
