# Privacy

Desktop Switcher works entirely on your PC.

- **No telemetry, no accounts.** Nothing about you or your PC's use is collected.
- **The only network use is updates.** Once a day the app asks GitHub for the latest release, and it downloads the new version from GitHub when you choose to update (or by itself if you pick Automatic). The request contains the app's name and version. As with any website, GitHub sees your IP address. Set **Settings > General > Updates** to Off and the app goes online only if you press **Check now** or choose to update.
- **Keyboard hook.** To support the double-tap flash key and recording shortcuts in Settings, the app uses a Windows low-level keyboard hook. It looks at key codes only to detect those specific keys. Keystrokes are not stored, logged or transmitted. The hook is only installed while the double-tap flash is on or while you are recording a shortcut.
- **Windows it manages.** It reads window handles, process ids, class names, positions and the size of the title to decide what to hide and where to put it back. While the overview is open it also reads window titles and icons to show them to you; they are never stored, logged or sent. It does not read window contents.
- **Local files** (in `%AppData%\DesktopSwitcher\`): `settings.json` (your settings, any desktop names you type with the hardware id of their monitor, and the time of the last update check), `state.json` (temporary crash-recovery list, deleted on clean exit) and `log.txt` (diagnostics, capped at 512 KB, no keystrokes and no window titles). A downloaded update is kept next to the app until it is installed.

Delete the `%AppData%\DesktopSwitcher\` folder at any time to remove everything the app has stored.
