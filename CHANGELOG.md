# Changelog

All notable changes to this project are documented here.
The format follows [Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses [Semantic Versioning](https://semver.org/).

## [1.1.0] - 2026-12-21

### Added
- **Overview** (`Win+Alt+O`): every desktop on every monitor with its windows. Search, click to go there, rename desktops.
- **Go straight to a desktop** with `Ctrl+Alt+1` to `9`, and send the active window there with `Ctrl+Alt+Shift+1` to `9`.
- **Going around at the ends**: next from the last desktop goes to the first (can be turned off).
- **Layout memory**: unplug or dock a monitor and windows return to their monitor and desktop when it is back.
- **Updates**: the app checks GitHub once a day and tells you about new versions. It can also update automatically, or never check. Downloads are verified against the release's SHA-256 checksum.
- **Light and dark**: Settings and the overview follow the Windows app theme and change with it.

### Changed
- New installs start with 3 desktops per monitor instead of 9. If yours was still at 9, it becomes 3; you can set it back in Settings.
- Redesigned settings window with pages for Desktops, Shortcuts, General and About.

### Removed
- The `Win+Ctrl+Left/Right` override. Windows uses those keys for its own desktops again; use `Win+Alt+Left/Right` instead.

### Fixed
- Lowering the number of desktops could leave windows hidden on a desktop that no longer existed.
- The "Desktop N" message could take keyboard focus from the window you switched to.

## [1.0.0] - 2026-12-19

First release.

### Added
- Per-monitor virtual desktops (2-9 per monitor) for Windows 11.
- Hotkeys to switch desktops on the monitor under the mouse, move a window to another desktop, and pin a window to all desktops.
- Optional override of `Win+Ctrl+Left/Right` so the native shortcut switches only one monitor.
- Desktop indicator: always-on badge, flash on double-tap (default Right Ctrl), or off.
- Tray icon and auto-saving settings window with editable shortcuts and conflict detection.
- Start with Windows option.
- Crash recovery for hidden windows, monitor-change handling, diagnostic log, and automatic repair of invalid settings.
- App icon, self-contained single-file build, and GitHub Actions release workflow.
