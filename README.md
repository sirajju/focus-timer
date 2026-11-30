# Focus Timer

A tiny floating countdown that keeps you on **one task at a time**.
It's a single ~100 KB `.exe` with nothing to install, and it idles at only a few MB of RAM.

## Use it
- **Start:** Start Menu → *Focus Timer*, or run `FocusTimer.exe`.
- **Set your task:** click the line under FOCUS and type the one thing you're working on.
- **Change the length:** click the big time, scroll over it (Shift+scroll = ±5), or right-click → *Focus length*.
- **Move it:** drag from anywhere. It stays on top of every window and remembers where you left it.
- **Mini mode:** the ⤡ button, `M`, or double-click an empty area. Double-click again to expand it.
- **×** hides it to the tray (the tray icon is a live progress ring). Right-click the tray icon → *Exit* to quit.

When time is up it plays a chime, flashes, shows a Windows notification, and moves to a break (then back to focus).

| Key | Action |
|---|---|
| Space | Start / pause |
| R | Reset |
| N | Skip to break / focus |
| M | Mini mode |
| T | Edit task |
| ↑ / ↓ | ±1 minute (when not running) |
| Esc | Hide to tray |

## Settings (gear icon)
Focus and break length (set break to 0 to turn breaks off), start counting when the app opens,
auto-start the next session, launch with Windows, chime, always on top, opacity, and accent colour.

Settings are stored in `%APPDATA%\FocusTimer\settings.ini`. *Launch with Windows* uses the per-user
`HKCU\...\Run` key, so it needs no admin rights.

## Rebuild
Run `build.cmd`. It uses the C# compiler built into Windows (.NET Framework 4.x), so there's nothing to install.
