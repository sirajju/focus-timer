# Focus Timer

[![Latest release](https://img.shields.io/github/v/release/sirajju/focus-timer?label=download)](https://github.com/sirajju/focus-timer/releases/latest)
[![Release build](https://github.com/sirajju/focus-timer/actions/workflows/release.yml/badge.svg)](https://github.com/sirajju/focus-timer/actions/workflows/release.yml)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
![Size](https://img.shields.io/badge/exe-~130%20KB-informational)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

A tiny floating countdown that keeps you on **one task at a time**.
It's a single ~130 KB `.exe` with nothing to install, and it idles at only a few MB of RAM.

![Focus Timer styles: full timer with wave, ring and bar progress; mini pill; docked edge tabs](docs/screenshot.png)

## Download
Grab `FocusTimer.exe` from the [latest release](https://github.com/sirajju/focus-timer/releases/latest) and run it. There's no installer; it needs only the .NET Framework 4.x that ships with Windows 10/11.
Windows SmartScreen may warn the first time because the exe isn't code-signed yet: click *More info → Run anyway*.

**Smart App Control (Windows 11):** when it's on, Windows blocks unsigned apps outright, with no *Run anyway* option. Code signing through SignPath is being set up (see the [Code signing policy](CODE_SIGNING_POLICY.md)). Until a signed release is out, PCs with Smart App Control on can't run the exe. You could turn Smart App Control off (Windows Security → App & browser control → Smart App Control settings), but on some Windows versions it can't be turned back on without resetting Windows.
Each release also lists SHA-256 checksums.

## Use it
- **Start:** Start Menu → *Focus Timer*, or run `FocusTimer.exe`.
- **Set your task:** click the line under FOCUS and type the one thing you're working on.
- **Change the length:** click the big time, scroll over it (Shift+scroll = ±5), or right-click → *Focus length*.
- **Move it:** drag from anywhere. It stays on top of every window and remembers where you left it.
- **Dock to the edge:** the dock button in the header, `D`, or right-click → *Dock to … edge*. The timer slides into a slim tab on the right (or left) edge of the screen showing the time, progress and play/pause. Drag the tab up or down to move it. Click the chevron (or double-click, or `D`) to slide it back out to where it was. It stays docked across restarts. Pick the **Slim strip** style to shrink it to a thin progress line that slides out when you hover it.
- **Mini mode:** the ⤡ button, `M`, or double-click an empty area. Double-click again to expand it.
- **×** hides it to the tray (the tray icon is a live progress ring). Right-click the tray icon → *Exit* to quit.

When time is up you get:
- a **chime** (Windows "Alarm01" sound)
- a **Windows notification**
- the timer window **flashing** and jumping to the front
- a **celebration**: a shaded, pseudo-3D sprout character pops up from the bottom-centre of the screen (clear of Windows notifications), bounces, waves and throws flipping confetti with a speech bubble. Click it to dismiss it. It runs for about 7 seconds, then its window is destroyed, so idle RAM is unaffected.

Then it moves to a break (and back to focus afterwards). The chime and the celebration can each be turned off in Settings, which also has a **Preview** link for the celebration.

| Key | Action |
|---|---|
| Space | Start / pause |
| R | Reset |
| N | Skip to break / focus |
| M | Mini mode |
| D | Dock to edge / expand |
| T | Edit task |
| ↑ / ↓ | ±1 minute (when not running) |
| Esc | Hide to tray |

## Settings (gear icon)
Every change previews live on the timer. **Cancel** undoes it.

- **Timer:** focus and break length (set break to 0 to turn breaks off), start counting when the app opens, auto-start the next session, launch with Windows, chime, celebration animation (with a **Preview** link), always on top.
- **Appearance:**
  - **Theme:** Dark, Midnight (OLED black), Slate or Light.
  - **Accent:** 8 accent colours, or pick any colour with **+**.
  - **Size:** Small, Normal or Large.
  - **Clock font:** Thin, Classic, Bold or Mono.
  - **Progress:** a bar, a **wave** (an animated squiggle that flattens when paused), a ring around the play button, or hidden.
  - **Corners:** Round, Soft or Square.
  - **Opacity.**
  - **Show/hide:** the task line, the reset button, sessions done today, and seconds (whole minutes is calmer).
  - **Fade when the mouse is away.**
- **Collapsed:**
  - Show your task next to the time in the mini pill.
  - Dock to the right or left edge.
  - Tab or Slim strip dock style.
  - Show or hide play/pause on the tab.

Right-click → *Theme* switches themes quickly.

Settings are stored in `%APPDATA%\FocusTimer\settings.ini`. *Launch with Windows* uses the per-user
`HKCU\...\Run` key, so it needs no admin rights.

## Uninstall
There's no installer. In Settings, turn off *Launch when Windows starts*, then right-click the tray icon → *Exit*. Delete `FocusTimer.exe` and the `%APPDATA%\FocusTimer` folder.

## Privacy
Focus Timer makes no network connections. Settings stay on your PC in `%APPDATA%\FocusTimer`.

## Rebuild
Run `build.cmd`. It uses the C# compiler built into Windows (.NET Framework 4.x), so there's nothing to install.

## Releasing
Push a version tag, and GitHub Actions builds the exe and publishes a release with it:
```
git tag v1.1.0
git push origin v1.1.0
```
The tag's version is stamped into the exe. To rebuild an existing tag, run the **Release** workflow by hand from the Actions tab.

## Code signing policy
Free code signing provided by [SignPath.io](https://about.signpath.io), certificate by [SignPath Foundation](https://signpath.org). See the full [Code signing policy](CODE_SIGNING_POLICY.md).

## License
[MIT](LICENSE)
