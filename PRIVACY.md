# Privacy

Desktop Switcher runs entirely on your PC.

- **No network access, no telemetry, no accounts.** The app never sends anything anywhere.
- **Keyboard hook.** To support the `Win+Ctrl+Arrow` override, the double-tap flash key, and recording shortcuts in Settings, the app uses a Windows low-level keyboard hook. It looks at key codes only to detect those specific keys. Keystrokes are not stored, logged or transmitted. The hook is only installed while one of those features is on or while you are recording a shortcut.
- **Windows it manages.** It reads window handles, process ids, class names and the size of the title (not the title text) to decide what to hide. It does not read window contents.
- **Local files** (in `%AppData%\DesktopSwitcher\`): `settings.json` (your settings), `state.json` (temporary crash-recovery list, deleted on clean exit) and `log.txt` (diagnostics, capped at 512 KB, no keystrokes and no window titles).

Delete the `%AppData%\DesktopSwitcher\` folder at any time to remove everything the app has stored.
