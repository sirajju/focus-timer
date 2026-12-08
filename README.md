# Focus Timer

A tiny floating countdown that keeps you on **one task at a time**.
It's a single ~100 KB `.exe` with nothing to install, and it idles at only a few MB of RAM.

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

## Rebuild
Run `build.cmd`. It uses the C# compiler built into Windows (.NET Framework 4.x), so there's nothing to install.
