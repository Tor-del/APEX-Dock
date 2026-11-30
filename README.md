# APEX Dock

[![Windows CI](https://github.com/Tor-del/APEX-Dock/actions/workflows/windows.yml/badge.svg?branch=main&event=push)](https://github.com/Tor-del/APEX-Dock/actions/workflows/windows.yml?query=branch%3Amain)
[![Latest stable release](https://img.shields.io/github/v/release/Tor-del/APEX-Dock)](https://github.com/Tor-del/APEX-Dock/releases/latest)
[![Platform: Windows 11 x64](https://img.shields.io/badge/platform-Windows%2011%20x64-0078D4)](https://github.com/Tor-del/APEX-Dock/blob/main/README.md#install)
[![.NET 10 / WPF](https://img.shields.io/badge/.NET-10%20%2F%20WPF-512BD4)](https://github.com/Tor-del/APEX-Dock/blob/main/src/ApexDock/ApexDock.csproj)

A movable vertical dock for **Windows 11**, with a Liquid Glass-inspired appearance, individual window controls, shortcuts, clocks, timers, and alarms.

APEX Dock works alongside the Windows taskbar. Keep it above other windows, or turn off **Always on top** to place it at desktop level.

**[Download the latest release](https://github.com/Tor-del/APEX-Dock/releases/latest)** · [Русская документация](README.ru.md) · [Report an issue](https://github.com/Tor-del/APEX-Dock/issues)

## Install

Windows 11 x64 is required.

- **Installer:** download `ApexDock-Setup-{version}-x64.exe`. It installs for the current user and includes the .NET runtime.
- **Portable:** extract `ApexDock-Portable-{version}-x64.zip` and run `ApexDock.exe`. Keep all extracted files together, including `ApexGlass.dll`.
- **Checksums:** `SHA256SUMS.txt` contains SHA-256 hashes of both downloads.

The installer supports English and Russian; its selected language becomes the application's initial language. Startup registration and **Clean installation** are off by default. A normal upgrade preserves settings. Clean installation removes existing settings, shortcuts, and reminders. Uninstalling offers a separate, unchecked option to remove application data.

The application and installer are currently unsigned.

## Features

### Shortcuts and windows

- A single vertical column showing windows from all monitors, without grouping them.
- Drag EXE files, shortcuts, or supported links into the pinned area. Direct launch links such as `steam://rungameid/217490` are supported.
- A matching window replaces its pinned shortcut when the executable path matches exactly. Additional windows remain separate; the shortcut returns when its windows close.
- Click a window to activate or minimize it. Middle-click attempts to start another instance.
- Reorder entries by dragging them. Pinned order is saved; unpinned window order lasts for the current session. Move a window into the pinned area to pin it, or move a pinned entry out to unpin it.
- Drop a file onto a launcher to start the application with that file as an argument. Holding a file over a window activates that window.
- Context menus provide window actions, pinning, closing, and process termination. Optional hover close buttons support middle-click to terminate the process.
- Show or hide window titles and process names. Elapsed time has its own space, so long process names do not push it out of view.
- Choose process uptime, individual window age, or the original automatic mode. For windows that existed before dock started, window-age mode shows time since first detection with a **≥** marker. New windows use their observed creation time.

### Appearance and layout

- Adjustable background transparency and blur, with live previews.
- System, light, and dark themes; system or custom accent colors.
- Adjustable icon size, panel width, clock font size, and date font size.
- Automatic height or fixed height in pixels or as a percentage of the screen.
- Reorder pinned apps, other windows, the clock, and reminders in **Layout**. Choose whether the column starts at the top or bottom.
- Insert a flexible spacer to separate upper and lower sections. The column scrolls when its contents overflow.
- Optionally reserve space at the left or right screen edge using Windows AppBar behavior, so ordinary maximized windows leave room for the dock.

### Clocks, timers, and alarms

- Optional clock and date, including optional seconds.
- Multiple named timers and alarms, each displayed as a separate row.
- Pause and resume timers; repeat alarms on selected weekdays.
- Separate sounds and volume controls for timers and alarms, with volume-aware previews.
- Glass-styled alerts, looping timer sounds, a **+10 minutes** action, and a **Repeat timer** action.
- Create reminders using English or Russian commands, including numbers written as words:

  ```text
  Timer for twenty five minutes
  Alarm at eight thirty pm
  Таймер через одну минуту
  Будильник на восемь тридцать
  ```

  Recognized commands create reminders after a 1.5-second pause; press Enter to create immediately. These commands use a local parser, without an online AI service.

Click the clock to open the reminder manager. Double-click it to open a focused quick-command window above other windows; Escape dismisses it.

## Getting started

1. Run the dock. On first launch, it offers to import shortcuts from the Windows taskbar. You can also import them later in settings.
2. Move the panel to a convenient position and drag shortcuts into its pinned area.
3. Open settings using the gear button. Use **Dock and windows** for titles, process names, elapsed time, and sizing; **Appearance** for glass and colors; **Layout** for section order and the spacer.
4. Enable the clock and configure reminders if needed. Startup registration is available in settings.

Settings, pinned shortcuts, and reminders are stored under `%LOCALAPPDATA%\ApexDock`. **About** includes the version, update checks, and a full data reset with restart. A reset removes saved application data and shows the first-launch import prompt again.

## Updates

APEX Dock checks stable releases from this repository. You can also select **Check for updates** in **About**. Click **Download and install** in the update dialog to download and verify the installer, install the update silently into the current application folder, and restart APEX Dock automatically. Your settings, pins, timers, and language are preserved. Downloads show progress and can be cancelled before installation starts. Manual download remains available.

See [release notes](RELEASE_NOTES.md) for the latest changes. Version **0.9.3** adds automatic downloading, verified installation, and restart from the update dialog.

## Build from source

Required tools:

- .NET 10 SDK.
- Visual Studio C++ Desktop tools and the Windows 11 SDK.
- Inno Setup 7 to build the installer.

From a PowerShell terminal in the repository root:

```powershell
dotnet build src/ApexDock/ApexDock.csproj -c Release
dotnet run --project src/ApexDock/ApexDock.csproj -c Release
```

MSBuild compiles the native Windows Composition helper automatically. The finished application does not require C++ development tools.

Run checks without interacting with the desktop:

```powershell
dotnet run --project tests/ApexDock.Checks/ApexDock.Checks.csproj -c Release -- --ci
```

Build the installer, self-contained portable archive, and checksums:

```powershell
./build/Build-Release.ps1 -Tag v0.9.3
```

Direct GitHub downloads and automatic installation are enabled by default. For Steam or Microsoft Store distribution, build or publish with `-p:EnableDirectUpdates=false`. This hides both **Download and install** and **Download manually**, and blocks the direct updater. Release notes and dismissal actions remain available.

Outputs are placed in `artifacts/release`. The version is defined in `src/ApexDock/ApexDock.csproj`; the tag must match it. For development, an absolute `APEX_DOCK_DATA_DIR` environment variable can isolate application data from your normal profile.

Additional UI and installer probes live in `tests`. Some move the pointer, open windows, or exercise desktop commands; run them only when the desktop is available.

## Release workflow

GitHub Actions builds on pushes to `main`, pull requests, and manual runs. Pushing a matching `v{version}` tag also publishes a GitHub Release with the installer, portable archive, and checksums. Published release binaries are not overwritten.

Changes to `RELEASE_NOTES.md` on `main` update the description of the published release matching the project version. The separate release-description workflow uses `contents: write` to update the text while preserving existing downloads.

## Current limitations

APEX Dock is an actively developed prototype. Windows 11 x64 is the supported target.

- Desktop-level placement uses Explorer's window hierarchy; restarting Explorer may require restarting dock.
- Full-screen applications may ignore the work area reserved at a screen edge.
- Store apps, hosted windows, and elevated applications may not behave exactly like ordinary desktop applications.
- Window matching uses executable paths, without guessing based on display names. Starting another instance and opening dropped files depend on the target application's behavior.
- Exact creation time is unavailable for windows that were already open when dock started. Their displayed lower bound starts again after restarting dock.

## Credits

Created by **Tor-del**, with development support from **Codex**.

Built with C#, WPF, .NET 10, and a native Windows Composition helper. Third-party notices are included in [ThirdPartyNotices.txt](src/ApexDock/Assets/ThirdPartyNotices.txt). The application artwork was generated with image_gen; the tray uses a separate simplified glyph.
