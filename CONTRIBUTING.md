# Contributing

Thanks for helping! Bug reports, ideas and pull requests are welcome.

## Reporting a bug
Open an issue with:
- your Windows version and number of monitors (and their scaling, if mixed),
- the Desktop Switcher version (shown in Settings),
- what you did, what you expected and what happened,
- the relevant lines from the log (tray menu > Open log file).

## Building
Install the [.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0), then run `build.bat` (or `dotnet build`).

## Pull requests
- Keep changes focused and describe the behavior change.
- Test with at least two monitors when touching desktop-switching code.
- Add a line to `CHANGELOG.md` under "Unreleased".

## Releasing (maintainers)
1. Update `CHANGELOG.md` (replace "Unreleased" with the date) and `<Version>` in `DesktopSwitcher.csproj`.
2. Tag and push: `git tag v1.1.0` then `git push origin v1.1.0`.
3. The **Release** workflow builds `DesktopSwitcher.exe`, attaches it (plus a SHA-256 file) and creates the GitHub Release. Tags with a suffix such as `v1.1.0-beta.1` are marked as pre-releases, and the app does not offer them as updates.
4. Test the update: exit the app, build an older-numbered copy with `dotnet publish -c Release -o ..\ds-update-test -p:Version=1.0.9`, run it and use **Settings > About > Update now**.

**Do not rename the release files.** Installed copies look for exactly `DesktopSwitcher.exe` and `DesktopSwitcher.exe.sha256` on a tag like `v1.2.3`. Without them, nobody is offered the update.
