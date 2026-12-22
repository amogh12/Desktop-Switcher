<p align="center">
  <img src="docs/pictures/logo.png" width="112" alt="Desktop Switcher logo">
</p>

<h1 align="center">Desktop Switcher</h1>

<p align="center">
  <b>Per-monitor virtual desktops for Windows 11.</b><br>
  Switch the desktop on one screen and leave your other monitors alone.
</p>

<p align="center">
  <a href="https://github.com/amogh12/Desktop-Switcher/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/amogh12/Desktop-Switcher?style=flat-square&color=2563EB"></a>
  <a href="https://github.com/amogh12/Desktop-Switcher/releases"><img alt="Downloads" src="https://img.shields.io/github/downloads/amogh12/Desktop-Switcher/total?style=flat-square&color=2563EB"></a>
  <a href="https://github.com/amogh12/Desktop-Switcher/actions/workflows/ci.yml"><img alt="Build" src="https://img.shields.io/github/actions/workflow/status/amogh12/Desktop-Switcher/ci.yml?style=flat-square&label=build"></a>
  <img alt="Windows 11" src="https://img.shields.io/badge/Windows-11-0078D4?style=flat-square&logo=windows11&logoColor=white">
  <img alt=".NET 8" src="https://img.shields.io/badge/.NET-8-512BD4?style=flat-square&logo=dotnet&logoColor=white">
  <a href="LICENSE"><img alt="MIT license" src="https://img.shields.io/badge/license-MIT-green?style=flat-square"></a>
</p>

<p align="center">
  <img src="docs/pictures/banner.png" alt="Desktop Switcher: each monitor keeps its own desktop">
</p>

<p align="center">
  <img src="docs/pictures/demo.gif" alt="Demo: switching the desktop on one monitor while the other stays put" width="900">
</p>

### ⬇ [Download DesktopSwitcher.exe](https://github.com/amogh12/Desktop-Switcher/releases/latest/download/DesktopSwitcher.exe)

One file, no installer, nothing else to install. Double-click it and look for the icon in your system tray.

**Contents:** [Why](#why) · [Features](#features) · [Shortcuts](#default-shortcuts) · [Install](#install) · [Settings](#settings) · [How it works](#how-it-works) · [Limitations](#limitations) · [Build from source](#build-from-source) · [Troubleshooting](#troubleshooting)

---

## Why

Windows virtual desktops are global: when you switch desktops, **every monitor switches with you**. macOS ("Displays have separate Spaces") and many Linux desktops let each screen have its own workspace. Desktop Switcher brings that to Windows.

<p align="center">
  <img src="docs/pictures/concept.png" alt="Windows switches all monitors at once; Desktop Switcher switches only the monitor under your mouse">
</p>

<!-- Screenshots of the settings window and the double-tap flash can go here:
<p align="center"><img src="docs/pictures/settings.png" width="520" alt="Settings window"></p>
-->

## Features

| | |
|---|---|
| **Independent desktops per monitor**<br>3 desktops on each screen to start with, up to 9. | **Mouse-aware switching**<br>The hotkey switches only the monitor under your mouse. |
| **Overview**<br>See every desktop and its windows, search them, jump to one, rename desktops. | **Go straight there**<br>`Ctrl+Alt+1` to `9` opens a desktop directly. |
| **Move windows**<br>Send the active window to the previous, next or a numbered desktop of its monitor. | **Pin windows**<br>Keep a window visible on every desktop. |
| **Wrap-around**<br>Next from the last desktop goes to the first. | **Desktop indicator**<br>Always-on number, a big flash when you double-tap a key, or off. |
| **Settings window**<br>Click the tray icon. Everything saves automatically. | **Conflict detection**<br>Reserved, duplicate and already-taken shortcuts are caught with a clear message. |
| **Safe by design**<br>Exit restores every window; a crash is recovered on the next start. | **Handles monitor changes**<br>Unplug or dock, and windows go back to their monitor and desktop when it returns. |
| **Updates**<br>Tells you about new versions and installs them with one click, or automatically. | **Start with Windows**<br>One switch. |
| **Light and dark**<br>Follows the Windows app theme. | **Private**<br>No telemetry. Goes online only to check GitHub for updates, which you can turn off. See [PRIVACY.md](PRIVACY.md). |

## Default shortcuts

| Shortcut | Action |
|---|---|
| `Win+Alt+Left` / `Win+Alt+Right` | Switch to the previous / next desktop on the monitor under the mouse |
| `Win+Alt+Shift+Left` / `Win+Alt+Shift+Right` | Move the active window to the previous / next desktop |
| `Win+Alt+O` | Open the overview |
| `Ctrl+Alt+1` ... `9` | Go straight to that desktop on the monitor under the mouse |
| `Ctrl+Alt+Shift+1` ... `9` | Send the active window to that desktop |
| `Win+Alt+P` | Pin / unpin the active window on all desktops |
| Double-tap `Right Ctrl` | Flash the current desktop number (when the indicator is set to "flash") |

If `Win+Alt+...` is already taken on first run, the app falls back to `Win+Ctrl+Alt+...` and tells you which one is active. The number shortcuts switch to `Win+Ctrl+Alt+number` if `Ctrl+Alt` is taken, or if your keyboard layout types characters with AltGr and a number. All shortcuts can be changed in Settings.

## Install

1. Download **[DesktopSwitcher.exe](https://github.com/amogh12/Desktop-Switcher/releases/latest/download/DesktopSwitcher.exe)** from the [latest release](https://github.com/amogh12/Desktop-Switcher/releases/latest).
2. Put it anywhere you like (for example `C:\Tools\`) and double-click it.
3. Find the icon in the system tray (the `^` overflow area by the clock). Click it to open Settings.
4. Turn on **General > Start with Windows** if you want it always running.

> **Windows SmartScreen:** the exe is not code-signed yet, so Windows may show "Windows protected your PC". Click **More info**, then **Run anyway**. You can verify the download with the `.sha256` file on the release page, or [build it yourself](#build-from-source).

**Requirements:** Windows 11 (x64). Developed and used on Windows 11; Windows 10 is untested. The exe is self-contained, so you do not need to install .NET.

## Usage

1. Put your mouse on a monitor and press `Win+Alt+Right`. Only that monitor's windows hide, and the windows saved on desktop 2 appear.
2. Press `Win+Alt+Left` to go back.
3. Press `Win+Alt+O` for the overview. Type to find a window and press `Enter` to go to it. `F2` or the pencil renames a desktop.
4. **Click the tray icon** (or launch the exe again) for Settings. Right-click for: Settings, Overview, Open log file, Restore all hidden windows, Exit. An update item appears there when a new version is available.

## Settings

| Page | Setting | What it does |
|---|---|---|
| Desktops | Desktops on each monitor | 2-9, starting at 3. Windows on a removed desktop move to the last one left |
| | Go around at the ends | The last desktop leads to the first, and the other way round |
| | Remember desktops when monitors change | Puts windows back when a monitor returns |
| Shortcuts | Shortcuts | Click a box and press the combination. `Backspace` clears it, `Esc` cancels |
| | Go straight to a desktop | `Ctrl+Alt+number`, `Win+Ctrl+Alt+number` or off. Add `Shift` to send the active window |
| General | Start with Windows | Adds or removes a per-user startup entry |
| | Updates | Tell me (default) / Automatic (installs at the next start) / Off |
| | Desktop number on screen | Always show / Flash on double-tap / Off |
| | Double-tap key | The key used for the flash |
| About | Updates | **Check now**, and **Update now** when there is a new version |
| | Missing a window? | Shows every hidden window and puts all monitors on desktop 1 |
| | Something not working? | Opens the log |

**Shortcut checks**

- A combo needs at least one of Win, Ctrl or Alt.
- Reserved or very common combos are refused (for example `Alt+Tab`, `Win+L`, `Ctrl+C`).
- The same combo on two actions turns both boxes red, and nothing is saved until it is fixed.
- If another app already owns a combo, Windows refuses it: your previous shortcut is kept and a message names the one that failed.

**Double-tap key.** Allowed: Right Ctrl, Right Shift, Right Alt, F1-F24, Scroll Lock, Pause, Print Screen, Insert. Not allowed: Left Shift/Ctrl/Alt (too many shortcuts use them), the Windows key, and letters. A double-tap only counts if both taps are quick and no other key is pressed in between, so `Right Ctrl+C` does not trigger it.

## How it works

Windows has no supported API to switch virtual desktops, let alone per monitor, so Desktop Switcher **emulates** them:

1. It keeps its own table: `(monitor, desktop number) -> list of windows`.
2. On a switch it finds the top-level windows on the monitor under the cursor (`EnumWindows`, `MonitorFromWindow`), hides them with `ShowWindow(SW_HIDE)`, and shows the windows saved for the target desktop, keeping their minimized or maximized state.
3. Windows on other monitors are untouched. Windows on other desktops are hidden, so they also disappear from Alt+Tab and the taskbar.

Details:

- Global hotkeys use `RegisterHotKey`.
- A low-level keyboard hook (`WH_KEYBOARD_LL`) is used **only when needed**: double-tap detection, or while recording a shortcut. It reads key codes only. See [PRIVACY.md](PRIVACY.md).
- Hidden-window state is saved to `%AppData%\DesktopSwitcher\state.json` for crash recovery. Handles are checked against the process id and window class before being revealed.
- Windows that reappear on their own (for example a hidden browser opening a link) join the current desktop.

**Files** in `%AppData%\DesktopSwitcher\`: `settings.json` (settings, invalid values are repaired on start), `state.json` (temporary, deleted on clean exit), `log.txt` (diagnostics, capped at 512 KB).

**Updates.** The app reads the latest release from GitHub, downloads the exe next to itself and checks its SHA-256 and version. The downloaded copy then waits for the app to exit, takes its place and starts it. If the folder is not writable (for example `Program Files`), it opens the download page instead. Version 1.0.0 has no updater, so it has to be replaced by hand once.

## Limitations

- **Emulated, not native.** No slide animations and no per-desktop view in Task View. Alt+Tab and the taskbar show only currently visible windows.
- **Independent of Windows' own desktops.** The built-in desktops and their `Win+Ctrl+Left/Right` shortcut keep working separately, and still switch all monitors.
- **Touchpad swipe gestures are not intercepted.** Windows handles them itself and switches all monitors. Use the hotkeys instead.
- **Administrator windows can't be hidden** unless Desktop Switcher also runs as administrator (a Windows restriction). You get a notice when that happens.
- **Layout memory lasts while the app is running.** After a restart of the app or the PC, everything starts on desktop 1.
- **The overview shows icons and titles, not live previews.** Windows does not draw hidden windows.
- **After a crash, windows are revealed but the desktop layout is not restored.** This is deliberate: window handles are not reliable after a crash.
- Mixed-DPI multi-monitor setups are not specifically tested.

## Build from source

Requires the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0) (`winget install Microsoft.DotNet.SDK.8`).

```bat
git clone https://github.com/amogh12/Desktop-Switcher.git
cd Desktop-Switcher
build.bat
```

`build.bat` closes any running copy, publishes a self-contained single-file exe to `dist\DesktopSwitcher.exe` and launches it. Or manually:

```bat
dotnet publish -c Release -o dist
```

<details>
<summary>Project structure</summary>

```
Program.cs          entry point, single-instance handling
Switcher.cs         tray icon, hotkeys, keyboard hook, desktop logic, indicators
Overview.cs         overview window: all desktops, search, renaming
Updater.cs          update check, download and installation
Theme.cs            light and dark colors
Monitors.cs         identifies monitors so they are recognised after replugging
SettingsForm.cs     settings window and shortcut / key capture controls
Settings.cs         settings model, validation, default shortcuts, autostart
Native.cs           Win32 P/Invoke declarations
Log.cs              diagnostic log
AppIcon.cs          loads the embedded icon
icon.ico            multi-size app icon (embedded in the exe)
docs/pictures/      images used in this README
.github/workflows/  CI build and release automation
build.bat           build + launch helper
```
</details>

## Releases and versions

Versions follow [Semantic Versioning](https://semver.org/) and are listed in [CHANGELOG.md](CHANGELOG.md). Pushing a tag such as `v1.0.0` runs the **Release** workflow, which builds `DesktopSwitcher.exe` and publishes it on the [Releases](https://github.com/amogh12/Desktop-Switcher/releases) page. The version is shown in the Settings window and in the exe's file properties.

## Troubleshooting

- **No tray icon:** check the `^` overflow area. Only one copy runs at a time; a second launch just opens Settings in the first.
- **A shortcut does nothing:** another app may own it. Open Settings and pick a different combo, or check the log.
- **Windows are missing after a crash or force-kill:** start Desktop Switcher again (it reveals them), or use **Settings > About > Show all windows**.
- **An update fails:** your current version keeps working. Download the new exe from the [latest release](https://github.com/amogh12/Desktop-Switcher/releases/latest), exit the app and replace the old file.
- **Anything else:** tray menu > **Open log file**, then [open an issue](https://github.com/amogh12/Desktop-Switcher/issues).

## Contributing

Issues and pull requests are welcome. See [CONTRIBUTING.md](CONTRIBUTING.md). Ideas: touchpad gesture support (raw HID input), mixed-DPI handling, an installer, code signing, Windows 10 testing.

## License

[MIT](LICENSE) © 2026 Amogh
