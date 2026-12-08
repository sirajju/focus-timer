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

The only network use is the optional automatic update. It is offered as a checkbox when you install, and can be turned on or off any time in *Settings > About*. When it's on, Focus Timer asks `api.github.com` every 3 hours for the latest release of this repository. When there's a newer one, it downloads the new `FocusTimer.exe` and its checksum file from `github.com`, verifies the checksum (and the publisher, once releases are signed), and installs it when the timer is idle. These requests carry nothing about you, your tasks or your history (GitHub sees an ordinary web request from your IP address). With automatic updates off, Focus Timer makes no network connections.

Settings, the task queue and history are stored locally in `%APPDATA%\FocusTimer`.

## System changes and uninstalling
On first run, Focus Timer offers a per-user install (no admin rights). If you accept, it:
- copies itself to `%LOCALAPPDATA%\Programs\FocusTimer\FocusTimer.exe`
- adds a *Focus Timer* shortcut to your Start menu
- adds an uninstall entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Uninstall\FocusTimer` (shown in *Settings > Apps*)
- adds a *Launch when Windows starts* entry under `HKCU\Software\Microsoft\Windows\CurrentVersion\Run`, only if you leave that option on

To uninstall an installed copy, use *Settings > Apps > Focus Timer > Uninstall* (or run `FocusTimer.exe --uninstall`). It removes all of the above and asks whether to delete your data in `%APPDATA%\FocusTimer`.

A portable copy (you chose *Just run it*) changes nothing outside `%APPDATA%\FocusTimer`, apart from the optional Run entry. To remove it: in Settings, turn off *Launch when Windows starts*, right-click the tray icon → *Exit*, and delete `FocusTimer.exe` and the `%APPDATA%\FocusTimer` folder.
