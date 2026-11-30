# APEX Dock 0.9.3

A vertical, Liquid Glass-inspired dock for Windows 11 that works alongside the Windows taskbar.

## New in 0.9.3

- **Automatic updates:** click **Download and install** in the update dialog to download the new installer, verify its SHA-256 checksum, update the current installation silently, and restart APEX Dock automatically. Settings, pins, timers, language, and sound preferences are preserved.
- **Download progress and cancellation:** follow download progress or cancel before installation starts. If downloading or verification fails, the dock keeps running and the dialog allows retrying or downloading manually.
- **Clearer update dialog:** automatic installation is the highlighted primary action. Release notes, manual download, and dismissal actions have separate, stable rows.

## Included from 0.9.2

- **Restart finished timers from the dock:** when a timer finishes, its pause button becomes a restart button. Click it to start the original duration again while keeping the timer's name and sound preferences.

## Included from 0.9.1

- **Optional process names:** show or hide the process name on window rows in Dock and windows settings.
- **Readable elapsed time:** time now occupies a separate column. Long process names are shortened instead of hiding the time.
- **Process uptime or window age:** choose whether elapsed time starts with the process or with the individual window. Automatic mode preserves the previous behavior.
- **Honest tracking for existing windows:** windows already open when dock starts show time since first detection, marked with **≥**. Newly created windows use their observed creation time.

These preferences apply immediately and persist after restart.

## Included features

- Individually displayed windows from all monitors, pinned launchers, drag-and-drop reordering, and window controls.
- Adjustable transparency and blur, light/dark/system themes, custom accents, and configurable panel sizing.
- Reorderable layout sections, a flexible spacer, and optional screen-edge space reservation.
- Clocks, multiple named timers and alarms, pause/resume, selected-weekday alarms, and separate sounds and volume controls.
- English and Russian reminder commands, plus a quick-command window opened by double-clicking the clock.
- English and Russian interfaces, startup registration, taskbar shortcut import, and update checks.

## Downloads

- **ApexDock-Setup-0.9.3-x64.exe** — installer with the .NET runtime included.
- **ApexDock-Portable-0.9.3-x64.zip** — extract all files together and run `ApexDock.exe`.
- **SHA256SUMS.txt** — SHA-256 checksums for both downloads.

**Requires Windows 11 x64.** The binaries are currently unsigned. Normal upgrades preserve application data; leave **Clean installation** unchecked to keep your settings, shortcuts, and reminders.

Created by **Tor-del**, with development support from **Codex**.
