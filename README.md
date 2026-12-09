# Focus Timer

<p align="center">
  <a href="https://github.com/sirajju/focus-timer/releases/latest/download/FocusTimer.exe"><img src="https://img.shields.io/badge/%E2%AC%87%20Download-FocusTimer.exe%20%C2%B7%20210%20KB%20%C2%B7%20Windows%2010%2F11-8B7CF6?style=for-the-badge" alt="Download FocusTimer.exe (210 KB, Windows 10/11)" height="40"></a>
  <br><sub>Always the latest version · <a href="https://github.com/sirajju/focus-timer/releases">all releases and checksums</a></sub>
</p>

[![Latest release](https://img.shields.io/github/v/release/sirajju/focus-timer?label=download)](https://github.com/sirajju/focus-timer/releases/latest)
[![Release build](https://github.com/sirajju/focus-timer/actions/workflows/release.yml/badge.svg)](https://github.com/sirajju/focus-timer/actions/workflows/release.yml)
![Windows 10/11](https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4)
![Size](https://img.shields.io/badge/exe-~210%20KB-informational)
[![License: MIT](https://img.shields.io/badge/license-MIT-green)](LICENSE)

A tiny floating countdown that keeps you on **one task at a time**.
It's a single ~210 KB `.exe` that installs itself in a click (or runs portable), and it idles at about 4 MB of RAM (Task Manager's *Memory* column).

![Demo: the timer floats above a document and counts down with a wave, docks into a tab on the right edge, becomes an island at the top of the screen that opens on hover and slides along the top, then a sprout character celebrates the finished session](docs/demo.gif)

![Focus Timer styles: full timer with wave, ring and bar progress; mini pill; docked edge tabs](docs/screenshot.png)

## Download
[Download `FocusTimer.exe`](https://github.com/sirajju/focus-timer/releases/latest/download/FocusTimer.exe) (always the latest release) and run it. It needs only the .NET Framework 4.x that ships with Windows 10/11.
On first run it offers to **install** itself for your Windows account (no admin rights): it goes to `%LOCALAPPDATA%\Programs\FocusTimer`, with a Start menu entry and an uninstall entry in *Settings > Apps*. Choose *Just run it* to keep it portable; you can install later from the right-click menu or *Settings > About*.
Windows SmartScreen may warn the first time because the exe isn't code-signed yet: click *More info → Run anyway*.

**Smart App Control (Windows 11):** when it's on, Windows blocks unsigned apps outright, with no *Run anyway* option. Code signing through SignPath is being set up (see the [Code signing policy](CODE_SIGNING_POLICY.md)). Until a signed release is out, PCs with Smart App Control on can't run the exe. You could turn Smart App Control off (Windows Security → App & browser control → Smart App Control settings), but on some Windows versions it can't be turned back on without resetting Windows.
Each release also lists SHA-256 checksums.

## Use it
- **Start:** Start Menu → *Focus Timer*, or run `FocusTimer.exe`.
- **Set your task:** click the line under FOCUS and type the one thing you're working on.
- **Change the length:** click the big time, scroll over it (Shift+scroll = ±5), or right-click → *Focus length*.
- **Move it:** drag from anywhere. It stays on top of every window and remembers where you left it.
- **Dock to the edge:** the dock button in the header, `D`, or right-click → *Dock to … edge*. The timer slides into a slim tab on the right (or left) edge of the screen showing the time, progress and play/pause. Drag the tab up or down to move it. Click the chevron (or double-click, or `D`) to slide it back out to where it was. It stays docked across restarts. Pick the **Slim strip** style to shrink it to a thin progress line that slides out when you hover it.
- **Island at the top:** set *Settings > Collapsed > Screen edge* to **Top** and docking turns the timer into a pill hanging from the top of the screen: time, progress and play/pause. Hover it and it opens to show the status, your task, reset and expand. Drag it left or right along the top (or onto another monitor). It opens for a few seconds by itself when a session ends or you use the global hotkey.
- **Mini mode:** the ⤡ button, `M`, or double-click an empty area. Double-click again to expand it.
- **Presets:** right-click and pick one, or press `1`-`9`. Each preset is a focus/break pair, `15/5, 25/5, 50/10` by default; edit the list in *Settings > Timer*. Every 4th focus session earns a **long break** (15 minutes); both numbers are adjustable, and 0 turns long breaks off.
- **Task queue:** press `Q` (or right-click → *Task queue*) to line up what comes next. When a task is finished, click the **✓** on the task line (or press `C`): it's logged as done and the next task moves up. The `+2` next to it shows how many are waiting.
- **Global hotkey:** `Alt+Shift+Space` starts or pauses and `Alt+Shift+N` skips, from any app (change the modifier to `Ctrl+Alt` or `Ctrl+Shift`, or turn it off, in *Settings > Focus*). If another app already uses the keys, the timer tells you.
- **Ambient sound:** brown, pink or white noise, or your own `.wav`/`.mp3`, loops softly while a focus session is counting and stops on pause or break (*Settings > Focus*, with volume). The noise files are generated on your PC the first time you pick one.
- **Auto-pause when you step away:** if there's no mouse or keyboard input for 5 minutes during focus (2 or 10, or off, in *Settings > Focus*), the timer pauses as of the moment you left, so that time isn't counted. When you're back, a small *Welcome back* box offers **Resume**, or **Count it too** if you were working away from the keyboard (reading, a call).
- **Distraction guard** (off by default, *Settings > Focus*): list the apps and sites that pull you away (`YouTube, Instagram, discord, steam`). During focus, opening one gets a gentle reminder with **Back to work** (minimises it) or **Allow 5 min**, or, in *Minimise it* mode, it's minimised straight away. Entries match window titles, so browser tabs count, and app names. It only looks at the active window, once a second, and only while a focus session is counting.
- **Session notes:** when a focus session ends, a small "What did you get done?" box appears (without stealing focus from what you're typing). Enter saves it to History, Esc skips it, and it disappears by itself after 3 minutes. Turn it off in *Settings > Focus*.
- **History & streaks:** press `H` for today's and this week's focus time, your current and best streak, a 14-day chart, your top tasks, and recently finished tasks and session notes. **Export CSV...** saves everything (date, time, type, minutes, task, note) as a spreadsheet.
- **Weekly summary:** on Monday (the first time the timer runs that week) a notification sums up last week: total focus, sessions, your best day and tasks done. Click it to open History. The header shows today's count and your streak (e.g. *3 today · 5-day streak*).
- **×** hides it to the tray (the tray icon is a live progress ring). Right-click the tray icon → *Exit* to quit.

When time is up you get:
- a **sound**: Alarm, Chimes, Tada, Ring, or any `.wav` of your own (*Settings > Alerts*). Focus ending and break ending each get their own sound, and there's an optional heads-up a minute before focus ends (a soft built-in cue or your own `.wav`)
- a **Windows notification**
- the timer window **flashing** and jumping to the front
- a **celebration**: a shaded, pseudo-3D sprout character pops up from the bottom-centre of the screen (clear of Windows notifications), bounces, waves and throws flipping confetti with a speech bubble. Click it to dismiss it. It runs for about 7 seconds, then its window is destroyed, so idle RAM is unaffected.

Then it moves to a break (and back to focus afterwards). The sound and the celebration can each be turned off in Settings, which also has a **Test** button for sounds and a **Preview** link for the celebration.

**Gentle nudges** (off by default, *Settings > Alerts*): if the timer has sat idle for 5, 10 or 20 minutes while you're at the PC, the play button pulses softly for a few seconds. Nothing pops up, and it stays quiet while you're away.

| Key | Action |
|---|---|
| Space | Start / pause |
| R | Reset |
| N | Skip to break / focus |
| M | Mini mode |
| D | Dock to edge / expand |
| T | Edit task |
| C | Mark task done, move to the next |
| Q | Task queue |
| H | History & streaks |
| 1-9 | Presets |
| ↑ / ↓ | ±1 minute (when not running) |
| Esc | Hide to tray |
| Alt+Shift+Space | Start / pause, from any app |
| Alt+Shift+N | Skip, from any app |

## Settings (gear icon)
Every change previews live on the timer. **Cancel** undoes it.

- **Timer:** focus, break and long-break length, how often long breaks come, your presets, start counting when the app opens, auto-start the next session, launch with Windows, always on top.
- **Focus:** ambient sound and its volume, auto-pause when you step away, the distraction guard and its list, the global hotkey.
- **Alerts:** separate sounds for *focus done*, *break over* and the heads-up (built-in or your own `.wav`, each with **Test**), the celebration (with **Preview**), ask what you got done after each session, the weekly summary, gentle nudges.
- **Appearance:**
  - **Theme:** Dark, Midnight (OLED black), Slate or Light.
  - **Accent:** 8 accent colours, or pick any colour with **+**.
  - **Background:** keep the theme's, pick one of six (navy, forest, plum, espresso, paper, sky), or any colour with **+**. Text switches between light and dark to stay readable.
  - **Size:** Small, Normal or Large.
  - **Clock font:** Thin, Classic, Bold or Mono.
  - **Progress:** a bar, a **wave** (an animated squiggle that flattens when paused), a ring around the play button, or hidden.
  - **Corners:** Round, Soft or Square.
  - **Opacity.**
  - **Show/hide:** the task line, the reset button, sessions done today, and seconds (whole minutes is calmer).
  - **Fade when the mouse is away.**
- **Collapsed:**
  - Show your task next to the time in the mini pill.
  - Dock to the right or left edge, or to the top as an island.
  - Tab or Slim strip dock style.
  - Show or hide play/pause on the tab.

- **About:** version, install, automatic updates (with **Check now**), links.

Right-click → *Theme* switches themes quickly.

Settings, the task queue (`tasks.txt`) and history (`history.tsv`) are stored in `%APPDATA%\FocusTimer`. *Launch with Windows* uses the per-user
`HKCU\...\Run` key, so it needs no admin rights.

## Updates
With *Install updates automatically* on (you're asked when installing; it's in *Settings > About*), Focus Timer asks GitHub for the latest release shortly after it starts and then every 3 hours. When there's a newer one, it downloads the new `FocusTimer.exe` in the background and checks it against the release's SHA-256 checksum (and, once releases are signed, that it's signed by the same publisher). It installs it at a quiet moment: when the timer isn't counting, no Focus Timer window is open and the mouse isn't on it (if you never stop the timer, it updates after 3 hours anyway). It restarts in a second, keeps your current session, and a notification says what version you're on. *Check now* in *Settings > About* installs a newer version straight away.

## Uninstall
- **Installed:** *Settings > Apps > Focus Timer > Uninstall* (or run `FocusTimer.exe --uninstall`). It asks whether to keep your settings, task queue and history.
- **Portable:** in Settings, turn off *Launch when Windows starts*, right-click the tray icon → *Exit*, then delete `FocusTimer.exe` and the `%APPDATA%\FocusTimer` folder.

`FocusTimer.exe --quit` asks a running timer to exit (your session is saved).

## Privacy
Focus Timer's only network use is the optional automatic update (asking `api.github.com` for the latest release, and downloading it from `github.com`). Nothing about you, your tasks or your history is sent. Turn update checks off and it makes no network connections at all. Everything else stays on your PC in `%APPDATA%\FocusTimer`.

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
