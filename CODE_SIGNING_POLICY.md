# Code signing policy

Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org)

Windows releases of Focus Timer (`FocusTimer.exe`, attached to each [GitHub Release](https://github.com/sirajju/focus-timer/releases)) are built from this repository's source by the [Release workflow](.github/workflows/release.yml) on GitHub-hosted runners, then signed through SignPath. Nothing is built or signed on a personal machine.

## Team roles
Focus Timer is maintained by a single person, who holds every role:

- **Committers and reviewers:** [sirajju](https://github.com/sirajju)
- **Approvers:** [sirajju](https://github.com/sirajju)

Changes from anyone else (pull requests) are reviewed by a committer before they are merged. Every signing request is approved manually by an approver.
Team members use multi-factor authentication for both GitHub and SignPath.

## What gets signed
Only `FocusTimer.exe`, built by the Release workflow from a version tag (`vX.Y.Z`) on this repository. It contains no third-party or proprietary binaries; it uses only the .NET Framework that ships with Windows.

## Privacy policy
This program will not transfer any information to other networked systems unless specifically requested by the user or the person installing or operating it.

Focus Timer makes no network connections at all. It stores its settings locally in `%APPDATA%\FocusTimer\settings.ini`.

## System changes and uninstalling
Focus Timer has no installer. The only change it makes outside its own settings folder is an optional *Launch when Windows starts* entry in the per-user `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` key, and only if you turn that on in Settings.

To uninstall:
1. In Settings, turn off *Launch when Windows starts* (this removes the Run entry).
2. Right-click the tray icon → *Exit*.
3. Delete `FocusTimer.exe` and the `%APPDATA%\FocusTimer` folder.
