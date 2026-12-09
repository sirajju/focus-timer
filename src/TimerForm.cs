using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FocusTimer
{
    class TimerForm : Form
    {
        enum Mode { Focus, Break }

        static readonly float[] Scales = { 0.85f, 1f, 1.2f };
        static readonly int[] CornerRadius = { 12, 6, 0 };

        readonly Settings S;
        readonly float dpiK;   // monitor DPI factor
        float k;               // dpiK x the chosen UI size
        Mode mode = Mode.Focus;
        bool running, compact, docked, dockDrag, dwmCorners, editing, exiting, dialogOpen;
        DateTime endUtc;
        TimeSpan remaining, total;
        readonly Timer tick = new Timer();
        readonly Timer flashTimer = new Timer();
        int flashLeft, lastSec = -1, trayBucket = -1, dragGrabY;
        bool flashOn;
        Color trayColor;
        IntPtr trayHicon = IntPtr.Zero;
        readonly NotifyIcon tray = new NotifyIcon();
        readonly ContextMenuStrip menu = new ContextMenuStrip();
        readonly TextBox taskBox = new TextBox();
        readonly ToolTip tip = new ToolTip();
        readonly List<KeyValuePair<string, Rectangle>> zones = new List<KeyValuePair<string, Rectangle>>();
        string hover, downZone;
        bool mouseDown;
        Point downPt;
        Rectangle taskRect;
        Font fTime, fTimeSmall, fLabel, fSmall, fTask, fTaskHint, fIcon, fIconMid, fIconBig, fDockMin, fDockSec;

        // slide animation (dock / undock / strip peek)
        readonly Timer slideTimer = new Timer();
        readonly System.Diagnostics.Stopwatch slideClock = new System.Diagnostics.Stopwatch();
        Point slideFrom, slideTo;
        Action slideDone;

        // pointer polling (fade-when-away, slim strip peek) + opacity fade
        readonly Timer pollTimer = new Timer();
        readonly Timer fadeTimer = new Timer();
        bool pointerOver, peek, collapsing;
        int leaveTicks;
        DateTime peekUntil = DateTime.MinValue;
        // top island, hotkeys, session notes, weekly summary
        bool islandOpen, weeklyBalloon;
        int dragGrabX;
        string hotkeyError;
        DateTime noteWhen, noteDue;
        int noteMinutes;
        string noteTask;
        NoteForm noteForm;
        readonly Timer noteTimer = new Timer { Interval = 500 };
        // auto-pause when away, distraction guard
        readonly Timer watchTimer = new Timer { Interval = 1000 };
        bool awayPaused;
        DateTime awayFromUtc, guardShownUtc, guardSnoozeUtc;
        IntPtr guardHwnd;
        PromptBubble awayBubble, guardBubble;
        Size slideFromSize, slideToSize;

        // history, task queue, long breaks, nudges, updates
        readonly History history = History.Load();
        readonly TaskQueue queue = TaskQueue.Load();
        bool longBreak, headsUpDone, nudging, updating;
        DateTime idleSince = DateTime.UtcNow, lastNudge = DateTime.MinValue, pulseStart, streakDay;
        readonly Timer nudgeTimer = new Timer(), pulseTimer = new Timer(), updateTimer = new Timer();
        Rectangle pulseRect;
        UpdateInfo staged;            // downloaded + verified, waiting for a quiet moment to restart into
        bool stagedNow;               // the user asked (Check now / menu): install as soon as no window is open
        DateTime stagedAt, lastComplete;
        string failedTag;             // a release that failed to download/verify: don't retry it until restart
        const int CheckEveryHours = 3, ForceAfterHours = 3;
        int streakCache = -1, streakCount = -1;

        public TimerForm()
        {
            S = Settings.Load();
            S.RollDate();
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) dpiK = g.DpiX / 96f;
            Pal.CustomAccent = Color.FromArgb(255, Color.FromArgb(S.CustomAccent));
            Pal.ApplyTheme(S.Theme);
            Pal.ApplyBackground(S.BgColor);
            k = dpiK * Scales[S.UiScale];

            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Text = "Focus Timer";
            BackColor = Pal.Bg;
            KeyPreview = true;
            TopMost = S.AlwaysOnTop;
            Opacity = S.Opacity / 100.0;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);

            taskBox.Visible = false;
            taskBox.BorderStyle = BorderStyle.None;
            taskBox.BackColor = Pal.Surface;
            taskBox.ForeColor = Pal.Text;
            taskBox.MaxLength = 90;
            taskBox.KeyDown += TaskBoxKeyDown;
            taskBox.LostFocus += delegate { CommitTask(true); };
            Controls.Add(taskBox);
            BuildFonts();

            total = remaining = Length(mode);
            RestoreSession();
            compact = S.Compact;
            docked = S.Docked;

            slideTimer.Interval = 15;
            slideTimer.Tick += delegate { SlideStep(); };
            pollTimer.Interval = 150;
            pollTimer.Tick += delegate { Poll(); };
            fadeTimer.Interval = 15;
            fadeTimer.Tick += delegate { FadeStep(); };

            waveTimer.Interval = 33;
            waveTimer.Tick += delegate { WaveStep(); };
            tick.Interval = 200;
            tick.Tick += delegate { OnTick(); };
            nudgeTimer.Interval = 20000;
            nudgeTimer.Tick += delegate { NudgeCheck(); };
            pulseTimer.Interval = 40;
            pulseTimer.Tick += delegate { PulseStep(); };
            updateTimer.Interval = 60 * 1000;
            updateTimer.Tick += delegate { if (staged != null) TryApplyStaged(); else MaybeCheckUpdates(); MaybeWeekly(); };
            noteTimer.Tick += delegate { NoteTick(); };
            watchTimer.Tick += delegate { WatchTick(); };
            flashTimer.Interval = 280;
            flashTimer.Tick += delegate
            {
                flashOn = !flashOn;
                if (--flashLeft <= 0) { flashOn = false; flashTimer.Stop(); UpdateOpacity(false); }
                Invalidate();
            };

            menu.Renderer = new DarkRenderer();
            menu.Font = new Font("Segoe UI", 9f);
            menu.Opening += delegate { BuildMenu(); };
            BuildMenu();

            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };
            tray.BalloonTipClicked += delegate { if (weeklyBalloon) { weeklyBalloon = false; OpenHistory(); } else ShowFront(); };
            tray.BalloonTipClosed += delegate { weeklyBalloon = false; };

            tip.InitialDelay = 700;
            tip.ShowAlways = true;

            ApplySize(false);
            PlaceInitial();
            if (docked) Bounds = DockedBounds(Screen.FromRectangle(Bounds), DockPos);
            SystemEvents.DisplaySettingsChanged += OnDisplayChanged;
            UpdateTray(true);
            UpdatePoll();
            UpdateNudge();
            tray.Visible = true;
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80;        // WS_EX_TOOLWINDOW: no taskbar button, no Alt+Tab clutter
                cp.ClassStyle |= 0x20000;  // CS_DROPSHADOW
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            ApplyCorners();
            Native.SetProp(Handle, Program.WindowTag, new IntPtr(1));   // lets --quit and a second launch find us
            ApplyHotkeys();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            Native.RemoveProp(Handle, Program.WindowTag);
            Native.UnregisterHotKey(Handle, 1);
            Native.UnregisterHotKey(Handle, 2);
            base.OnHandleDestroyed(e);
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateWave();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            // keep the launch-at-startup path fresh if the exe moved (but a portable copy never takes over an install)
            if (Settings.StartupEnabled && (Installer.IsInstalledCopy || !Installer.IsInstalled)) Settings.SetStartup(true);
            if (Installer.IsInstalledCopy) Installer.Register(Application.ExecutablePath); // keeps the version in Settings > Apps current
            if (resumeRunning || S.AutoStartOnLaunch) Start();
            if (Program.JustUpdated) Balloon("Focus Timer updated", "You're on " + Updater.CurrentText + " now. Your session carried on.");
            updateTimer.Start();
            var first = new Timer { Interval = 30000 };
            first.Tick += delegate { first.Stop(); first.Dispose(); MaybeCheckUpdates(); };
            first.Start();
            var wk = new Timer { Interval = 15000 };
            wk.Tick += delegate
            {
                wk.Stop(); wk.Dispose();
                if (hotkeyError != null) Balloon("Global hotkey not available", hotkeyError);
                else MaybeWeekly();
            };
            wk.Start();
            var t = new Timer { Interval = 1500 };
            t.Tick += delegate { t.Stop(); t.Dispose(); Native.TrimMemory(); };
            t.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (Program.WM_SHOWME != 0 && m.Msg == Program.WM_SHOWME) { ShowFront(); return; }
            if (Program.WM_QUITAPP != 0 && m.Msg == Program.WM_QUITAPP) { ExitApp(); return; }
            if (m.Msg == 0x0312) // WM_HOTKEY
            {
                if (m.WParam.ToInt32() == 1) Toggle(); else if (m.WParam.ToInt32() == 2) Skip();
                if (IsStrip || Island) peekUntil = DateTime.UtcNow.AddSeconds(3); // show what happened
                return;
            }
            base.WndProc(ref m);
        }

        // ---------------------------------------------------------- style
        static FontFamily TimeFamily(int style)
        {
            switch (style)
            {
                case 0: return Gfx.Family("Segoe UI Variable Display Light", "Segoe UI Light", "Segoe UI");
                case 2: return Gfx.Family("Segoe UI Variable Display Semib", "Segoe UI Semibold", "Segoe UI");
                case 3: return Gfx.Family("Cascadia Mono", "Consolas", "Courier New");
                default: return Gfx.Family("Segoe UI Variable Display Semil", "Segoe UI Semilight", "Segoe UI");
            }
        }

        void BuildFonts()
        {
            float s = Scales[S.UiScale];
            var old = new[] { fTime, fTimeSmall, fLabel, fSmall, fTask, fTaskHint, fIcon, fIconMid, fIconBig, fDockMin, fDockSec };
            var timeFam = TimeFamily(S.TimeFont);
            bool mono = S.TimeFont == 3;
            fTime = new Font(timeFam, (mono ? 27f : 31f) * s);
            fTimeSmall = new Font(timeFam, (mono ? 15f : 17f) * s);
            fDockMin = new Font(timeFam, (mono ? 12.5f : 14f) * s);
            fDockSec = new Font("Segoe UI", 8.5f * s);
            fLabel = new Font("Segoe UI", 7.5f * s, FontStyle.Bold);
            fSmall = new Font("Segoe UI", 7.5f * s);
            fTask = new Font("Segoe UI", 10f * s);
            fTaskHint = new Font("Segoe UI", 10f * s, FontStyle.Italic);
            var icoFam = Gfx.Family("Segoe Fluent Icons", "Segoe MDL2 Assets");
            fIcon = new Font(icoFam, 8f * s);
            fIconMid = new Font(icoFam, 10f * s);
            fIconBig = new Font(icoFam, 12f * s);
            // Control.Font ignores a font that's equal by value and keeps the old object, which we
            // dispose next: clear it first so the task box always holds the new one.
            taskBox.Font = null;
            taskBox.Font = fTask;
            foreach (var f in old) if (f != null && !ReferenceEquals(f, taskBox.Font)) f.Dispose();
        }

        // Re-applies every appearance preference. Used after Settings and for live preview.
        void ApplyStyle()
        {
            Pal.CustomAccent = Color.FromArgb(255, Color.FromArgb(S.CustomAccent));
            Pal.ApplyTheme(S.Theme);
            Pal.ApplyBackground(S.BgColor);
            k = dpiK * Scales[S.UiScale];
            BuildFonts();
            BackColor = Pal.Bg;
            taskBox.BackColor = Pal.Surface;
            taskBox.ForeColor = Pal.Text;
            if (TopMost != S.AlwaysOnTop) TopMost = S.AlwaysOnTop; // re-setting it activates the window
            if (!IsStrip) peek = false;
            ApplyCorners();
            if (docked) Bounds = DockedBounds(Screen.FromRectangle(Bounds), DockPos);
            else ApplySize(true);
            UpdatePoll();
            UpdateAmbient();
            UpdatePoll();
            UpdateWave();
            UpdateOpacity(true);
            trayBucket = -1;
            UpdateTray(true);
            Invalidate();
        }

        void ApplyCorners()
        {
            if (!IsHandleCreated) return;
            int[] prefs = { 2, 3, 1 }; // DWMWCP_ROUND, ROUNDSMALL, DONOTROUND
            try
            {
                int pref = prefs[S.Corners];
                dwmCorners = Native.DwmSetWindowAttribute(Handle, 33, ref pref, 4) == 0;
                int col = Pal.Border.R | (Pal.Border.G << 8) | (Pal.Border.B << 16);
                Native.DwmSetWindowAttribute(Handle, 34, ref col, 4);
            }
            catch { dwmCorners = false; }
            ApplyRegion();
        }

        // ---------------------------------------------------------- layout
        int Px(float v) { return (int)Math.Round(v * k); }

        Size NormalSize()
        {
            if (compact) return new Size(Px(S.MiniShowTask ? 300 : 184), Px(54));
            return new Size(Px(308), Px(S.ShowTask ? 132 : 106));
        }

        void ApplySize(bool keepAnchor)
        {
            var ns = NormalSize();
            if (keepAnchor && IsHandleCreated)
            {
                var wa = Screen.FromControl(this).WorkingArea;
                bool right = Left + Width / 2 > wa.Left + wa.Width / 2;
                bool bottom = Top + Height / 2 > wa.Top + wa.Height / 2;
                int nx = right ? Right - ns.Width : Left;
                int ny = bottom ? Bottom - ns.Height : Top;
                Bounds = new Rectangle(nx, ny, ns.Width, ns.Height);
            }
            else Size = ns;
            ApplyRegion();
            Invalidate();
        }

        void ApplyRegion()
        {
            if (!IsHandleCreated) return;
            int rad = CornerRadius[S.Corners];
            if (dwmCorners || rad == 0) { Region = null; return; }
            using (var p = Gfx.Round(new RectangleF(0, 0, Width, Height), rad * k)) Region = new Region(p);
        }

        void PlaceInitial()
        {
            bool ok = false;
            if (S.X != int.MinValue && S.Y != int.MinValue)
            {
                var probe = new Rectangle(S.X + 20, S.Y + 10, 40, 20);
                foreach (var sc in Screen.AllScreens)
                    if (sc.WorkingArea.Contains(probe)) { ok = true; break; }
            }
            if (ok) Location = new Point(S.X, S.Y);
            else
            {
                var wa = Screen.PrimaryScreen.WorkingArea;
                Location = new Point(wa.Right - Width - Px(24), wa.Top + Px(24));
            }
        }

        void SavePos()
        {
            if (docked) { if (Island) S.IslandX = Left; else S.DockY = Top; }
            else { S.X = Left; S.Y = Top; }
            S.Save();
        }

        // ---------------------------------------------------------- state helpers
        Color ModeColor { get { return mode == Mode.Break ? Pal.BreakColor(S.BreakColor) : Pal.Accent(S.Accent); } }
        Color ProgressColor { get { return IsPaused ? Pal.Paused : ModeColor; } }
        bool IsPaused { get { return !running && remaining > TimeSpan.Zero && remaining < total; } }
        float Elapsed
        {
            get
            {
                if (total.Ticks <= 0) return 0f;
                double f = 1.0 - remaining.Ticks / (double)total.Ticks;
                return (float)Math.Max(0, Math.Min(1, f));
            }
        }

        TimeSpan Length(Mode m)
        {
            if (m == Mode.Focus) return TimeSpan.FromMinutes(S.FocusMinutes);
            return TimeSpan.FromMinutes(longBreak ? S.LongBreakMinutes : Math.Max(1, S.BreakMinutes));
        }

        static string Format(TimeSpan t)
        {
            int secs = (int)Math.Ceiling(Math.Max(0, t.TotalSeconds));
            int h = secs / 3600, m = (secs % 3600) / 60, s = secs % 60;
            return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, s) : string.Format("{0:00}:{1:00}", m, s);
        }

        int MinutesLeft { get { return ((int)Math.Ceiling(Math.Max(0, remaining.TotalSeconds)) + 59) / 60; } }

        // What the timer face shows: mm:ss, or whole minutes when seconds are hidden.
        string FaceText()
        {
            if (S.ShowSeconds) return Format(remaining);
            int m = MinutesLeft;
            return m >= 60 ? string.Format("{0}h {1:00}m", m / 60, m % 60) : m + "m";
        }

        // ---------------------------------------------------------- session resume
        bool resumeRunning;

        // Picks up a session saved on the last exit: a running countdown keeps counting
        // against its original end time, a paused one comes back paused.
        void RestoreSession()
        {
            if (S.SessTotal <= 0) return;
            Mode m = S.SessMode >= 1 ? Mode.Break : Mode.Focus;
            TimeSpan t = TimeSpan.FromSeconds(S.SessTotal), left;
            if (S.SessEnd > 0)
            {
                left = new DateTime(S.SessEnd, DateTimeKind.Utc) - DateTime.UtcNow;
                resumeRunning = left > TimeSpan.Zero;
            }
            else left = TimeSpan.FromSeconds(Math.Min(S.SessLeft, S.SessTotal));
            if (left > TimeSpan.Zero)
            {
                mode = m;
                longBreak = S.SessMode == 2;
                total = t;
                remaining = left > t ? t : left;
            }
            S.SessTotal = 0; S.SessEnd = 0; S.SessLeft = 0;
        }

        void CaptureSession()
        {
            bool active = running || IsPaused;
            S.SessTotal = active ? (int)Math.Ceiling(total.TotalSeconds) : 0;
            S.SessMode = mode == Mode.Break ? (longBreak ? 2 : 1) : 0;
            S.SessEnd = running ? endUtc.Ticks : 0;
            S.SessLeft = running ? 0 : (int)Math.Ceiling(remaining.TotalSeconds);
        }

        // ---------------------------------------------------------- timer logic
        void Start()
        {
            awayPaused = false;
            if (awayBubble != null && !awayBubble.IsDisposed) awayBubble.Close();
            if (remaining <= TimeSpan.Zero) remaining = total;
            endUtc = DateTime.UtcNow + remaining;
            running = true;
            headsUpDone = remaining.TotalSeconds <= 60;
            StopPulse();
            tick.Start();
            Refresh2();
        }

        void Pause()
        {
            remaining = endUtc - DateTime.UtcNow;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            running = false;
            tick.Stop();
            idleSince = DateTime.UtcNow;
            Refresh2();
        }

        void Toggle() { if (running) Pause(); else Start(); }

        void Reset()
        {
            running = false;
            tick.Stop();
            total = remaining = Length(mode);
            headsUpDone = false;
            idleSince = DateTime.UtcNow;
            Refresh2();
        }

        void Skip()
        {
            running = false;
            tick.Stop();
            mode = (mode == Mode.Focus && S.BreakMinutes > 0) ? Mode.Break : Mode.Focus;
            longBreak = false;
            Reset();
        }

        void SetMinutes(int minutes, bool keepRunning)
        {
            if (mode == Mode.Focus) S.FocusMinutes = Settings.Clamp(minutes, 1, 600);
            else S.BreakMinutes = Settings.Clamp(minutes, 1, 120);
            S.Save();
            bool was = running && keepRunning;
            Reset();
            if (was) Start();
        }

        void OnTick()
        {
            if (!running) { tick.Stop(); return; }
            remaining = endUtc - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) { remaining = TimeSpan.Zero; Complete(); return; }
            if (S.HeadsUp && !headsUpDone && mode == Mode.Focus && total.TotalSeconds > 120 && remaining.TotalSeconds <= 60)
            {
                headsUpDone = true;
                Sounds.PlayHeadsUp(S);
            }
            int sec = (int)Math.Ceiling(remaining.TotalSeconds);
            if (sec != lastSec)
            {
                lastSec = sec;
                if (Visible) Invalidate();
                UpdateTray(false);
            }
        }

        void Complete()
        {
            lastComplete = DateTime.UtcNow;
            running = false;
            tick.Stop();
            Mode finished = mode;
            bool wasLong = longBreak;
            if (finished == Mode.Focus)
            {
                S.RollDate();
                S.DoneToday++;
                var doneAt = DateTime.Now;
                int doneMin = Math.Max(1, (int)Math.Round(total.TotalMinutes));
                history.Add("focus", doneMin, S.Task, doneAt);
                if (S.AskNotes) { noteWhen = doneAt; noteMinutes = doneMin; noteTask = S.Task; noteDue = DateTime.UtcNow.AddSeconds(1.5); noteTimer.Start(); }
                S.CycleCount++;
                longBreak = S.LongBreakEvery > 0 && S.CycleCount >= S.LongBreakEvery;
                if (longBreak) S.CycleCount = 0;
                S.Save();
                mode = (S.BreakMinutes > 0 || longBreak) ? Mode.Break : Mode.Focus;
            }
            else mode = Mode.Focus;
            if (mode == Mode.Focus) longBreak = false;
            total = remaining = Length(mode);
            headsUpDone = false;
            idleSince = DateTime.UtcNow;

            if (S.PlaySound) Sounds.PlayEnd(S, finished == Mode.Focus);
            int breakMin = (int)Math.Round(total.TotalMinutes);
            string breakText = "a " + breakMin + "-minute " + (longBreak ? "long break" : "break");
            string next = queue.Next;
            string title, body;
            if (finished == Mode.Focus)
            {
                title = longBreak ? "Focus cycle complete" : "Focus session complete";
                body = mode == Mode.Break ? "Nice work. Take " + breakText + "." : "Nice work. Ready for the next one?";
                if (next != null) body += " Task finished? Press ✓ for the next one: " + Short(next);
            }
            else
            {
                title = wasLong ? "Long break's over" : "Break's over";
                body = string.IsNullOrEmpty(S.Task) ? "Pick one task and start the next session." : "Back to: " + S.Task;
            }
            Balloon(title, body);
            if (S.Celebrate)
            {
                bool focusDone = finished == Mode.Focus;
                string ct = focusDone ? (longBreak ? "Cycle complete!" : "Session complete!") : "Break's over!";
                string cs = focusDone
                    ? (mode == Mode.Break ? "Great focus. Enjoy " + breakText + "." : "Great focus. Ready for the next one?")
                    : (string.IsNullOrEmpty(S.Task) ? "Pick one task and dive back in." : "Back to: " + S.Task);
                try { Celebration.Play(Screen.FromControl(this), focusDone ? Pal.Accent(S.Accent) : Pal.BreakColor(S.BreakColor), ct, cs, dpiK); } catch { }
            }

            ShowFront();
            if (IsStrip || Island) peekUntil = DateTime.UtcNow.AddSeconds(6); // slide out / open so you see it
            flashLeft = 10;
            flashOn = true;
            flashTimer.Start();
            UpdateOpacity(false);

            if (S.AutoStartNext) Start();
            else Refresh2();
        }

        void Refresh2()
        {
            UpdateAmbient();
            UpdateWatch();
            lastSec = -1;
            Invalidate();
            UpdateTray(true);
            UpdateWave();
        }

        // ---------------------------------------------------------- window actions
        void ShowFront()
        {
            if (!Visible) Show();
            // Raise without stealing keyboard focus from whatever you're working in.
            Native.SetWindowPos(Handle, Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            if (!S.AlwaysOnTop)
                Native.SetWindowPos(Handle, Native.HWND_NOTOPMOST, 0, 0, 0, 0, Native.SWP_NOMOVE | Native.SWP_NOSIZE | Native.SWP_NOACTIVATE);
            Invalidate();
        }

        void HideToTray()
        {
            CommitTask(true);
            Hide();
            if (!S.TrayHinted)
            {
                S.TrayHinted = true;
                S.Save();
                Balloon("Still running", "Focus Timer lives in the tray. Click the icon to bring it back.");
            }
            Native.TrimMemory();
        }

        void ToggleVisible() { if (Visible) HideToTray(); else ShowFront(); }

        void ToggleCompact()
        {
            CommitTask(true);
            if (docked)
            {
                // From the edge, "mini mode" means: come back out as the mini pill.
                compact = true;
                S.Compact = true;
                Undock();
                return;
            }
            compact = !compact;
            S.Compact = compact;
            hover = null;
            ApplySize(true);
            SavePos();
        }

        void ToggleTopMost()
        {
            S.AlwaysOnTop = !S.AlwaysOnTop;
            TopMost = S.AlwaysOnTop;
            S.Save();
        }

        void SetTheme(int t)
        {
            S.Theme = t;
            S.Save();
            ApplyStyle();
        }

        void ExitApp()
        {
            exiting = true;
            Ambient.Close();
            SavePos();
            tray.Visible = false;
            Application.Exit();
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !exiting)
            {
                e.Cancel = true;
                HideToTray();
                return;
            }
            SystemEvents.DisplaySettingsChanged -= OnDisplayChanged;
            CaptureSession();
            S.Save();
            tray.Visible = false;
            tray.Dispose();
            if (trayHicon != IntPtr.Zero) { Native.DestroyIcon(trayHicon); trayHicon = IntPtr.Zero; }
            base.OnFormClosing(e);
        }

        void AskMinutes()
        {
            if (dialogOpen) return;
            dialogOpen = true;
            try
            {
                int cur = (int)Math.Round(total.TotalMinutes);
                string title = mode == Mode.Focus ? "Focus length" : "Break length";
                using (var d = new MinutesDialog(title, cur, mode == Mode.Focus ? 600 : 120, Pal.Accent(S.Accent)))
                {
                    if (d.ShowDialog(Visible ? this : null) == DialogResult.OK) SetMinutes(d.Value, true);
                }
            }
            finally { dialogOpen = false; }
            Native.TrimMemory();
        }

        void OpenSettings()
        {
            if (dialogOpen) return;
            dialogOpen = true;
            var backup = S.Clone();
            try
            {
                bool idle = !running && remaining == total;
                using (var d = new SettingsForm(S.Clone(),
                    draft => { S.CopyPrefsFrom(draft); ApplyStyle(); },  // live preview
                    c => Celebration.Play(Screen.FromControl(this), c, "Session complete!", "This is what you'll see when time is up.", dpiK),
                    () => CheckForUpdates(true),
                    InstallFromMenu))
                {
                    if (d.ShowDialog(Visible ? this : null) == DialogResult.OK)
                    {
                        S.CopyPrefsFrom(d.Draft);
                        if (idle)
                        {
                            if (mode == Mode.Break && S.BreakMinutes == 0) mode = Mode.Focus;
                            total = remaining = Length(mode);
                        }
                        S.Save();
                    }
                    else S.CopyPrefsFrom(backup); // Cancel undoes the preview
                }
                ApplyStyle();
                UpdateNudge();
                Refresh2();
                int oldHotkey = backup.Hotkey;
                ApplyHotkeys();
                if (hotkeyError != null && S.Hotkey != oldHotkey) Balloon("Global hotkey not available", hotkeyError);
            }
            finally { dialogOpen = false; }
            Native.TrimMemory();
            if (staged != null) TryApplyStaged(); else MaybeCheckUpdates();
        }

        // ---------------------------------------------------------- presets + long breaks
        List<Preset> Presets { get { return Preset.Parse(S.Presets, S.BreakMinutes); } }

        void ApplyPreset(int index)
        {
            var list = Presets;
            if (index < 0 || index >= list.Count) return;
            var p = list[index];
            bool was = running && mode == Mode.Focus;
            S.FocusMinutes = p.Focus;
            S.BreakMinutes = p.Break;
            S.Save();
            running = false;
            tick.Stop();
            mode = Mode.Focus;
            longBreak = false;
            total = remaining = Length(mode);
            headsUpDone = false;
            if (was) Start();
            else { idleSince = DateTime.UtcNow; Refresh2(); }
        }

        // ---------------------------------------------------------- task queue + history
        void CompleteTask()
        {
            CommitTask(true);
            if (string.IsNullOrEmpty(S.Task) && queue.Next == null) return;
            if (!string.IsNullOrEmpty(S.Task)) history.Add("task", 0, S.Task, DateTime.Now);
            S.Task = queue.PopNext() ?? "";
            queue.Save();
            S.Save();
            Refresh2();
        }

        void OpenTasks()
        {
            if (dialogOpen) return;
            CommitTask(true);
            dialogOpen = true;
            try
            {
                using (var d = new TasksForm(S.Task, queue.Items, Pal.Accent(S.Accent)))
                {
                    if (d.ShowDialog(Visible ? this : null) == DialogResult.OK)
                    {
                        S.Task = d.CurrentTask;
                        queue.Items.Clear();
                        foreach (var t in d.Items) queue.Add(t);
                        queue.Save();
                        S.Save();
                    }
                }
                Refresh2();
            }
            finally { dialogOpen = false; }
            Native.TrimMemory();
        }

        void OpenHistory()
        {
            if (dialogOpen) return;
            dialogOpen = true;
            try { using (var d = new HistoryForm(history, Pal.Accent(S.Accent))) d.ShowDialog(Visible ? this : null); }
            finally { dialogOpen = false; }
            Native.TrimMemory();
        }

        int Streak
        {
            get
            {
                if (streakDay != DateTime.Today || streakCount != history.Entries.Count)
                {
                    streakDay = DateTime.Today;
                    streakCount = history.Entries.Count;
                    streakCache = history.CurrentStreak(DateTime.Today);
                }
                return streakCache;
            }
        }

        // "3 done today", "3 today  ·  5-day streak", or null when there's nothing to show.
        string DoneText()
        {
            int st = Streak;
            var parts = new List<string>();
            if (S.DoneToday > 0) parts.Add(S.DoneToday + (st >= 2 ? " today" : " done today"));
            if (st >= 2) parts.Add(st + "-day streak");
            return parts.Count == 0 ? null : string.Join("  ·  ", parts.ToArray());
        }

        // ---------------------------------------------------------- gentle nudges
        void UpdateNudge()
        {
            bool on = S.NudgeMinutes > 0;
            if (on && !nudgeTimer.Enabled) nudgeTimer.Start();
            else if (!on && nudgeTimer.Enabled) nudgeTimer.Stop();
            if (!on) StopPulse();
        }

        void NudgeCheck()
        {
            if (running || nudging || awayPaused || !Visible || dialogOpen || editing || (IsStrip && !peek)) return;
            var now = DateTime.UtcNow;
            double need = S.NudgeMinutes;
            if (need <= 0 || (now - idleSince).TotalMinutes < need || (now - lastNudge).TotalMinutes < need) return;
            if (Native.IdleSeconds() > 90) return; // you're away from the PC: nothing to nudge
            lastNudge = now;
            nudging = true;
            pulseStart = now;
            pulseTimer.Start();
            Invalidate();
        }

        void PulseStep()
        {
            if (running || !Visible || (DateTime.UtcNow - pulseStart).TotalSeconds > 6.4) { StopPulse(); return; }
            if (!pulseRect.IsEmpty) Invalidate(pulseRect); else Invalidate();
        }

        void StopPulse()
        {
            if (!nudging) return;
            nudging = false;
            pulseTimer.Stop();
            Invalidate();
        }

        // ---------------------------------------------------------- updates + install
        void Balloon(string title, string body)
        {
            weeklyBalloon = false;
            try { tray.ShowBalloonTip(6000, title, body, ToolTipIcon.Info); } catch { }
        }

        void MaybeCheckUpdates()
        {
            if (!S.CheckUpdates || updating || staged != null) return;
            if ((DateTime.UtcNow - new DateTime(Math.Max(0, S.LastUpdateCheck), DateTimeKind.Utc)).TotalHours < CheckEveryHours) return;
            CheckForUpdates(false);
        }

        void CheckForUpdates(bool manual)
        {
            if (updating) return;
            if (staged != null) { if (manual) { stagedNow = true; TryApplyStaged(); } return; }
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                UpdateInfo u = null; string err = null;
                try { u = Updater.Fetch(Updater.LatestApi); } catch (Exception ex) { err = ex.Message; }
                try { BeginInvoke((Action)(() => OnUpdateChecked(u, err, manual))); } catch { }
            });
        }

        void OnUpdateChecked(UpdateInfo u, string err, bool manual)
        {
            if (err == null) { S.LastUpdateCheck = DateTime.UtcNow.Ticks; S.Save(); }
            if (Updater.IsNewer(u) && (manual || u.Tag != failedTag))
                StageUpdate(u, manual);
            else if (manual)
                MessageBox.Show(err != null ? "Couldn't check for updates:\n" + err : "You're on the latest version (" + Updater.CurrentText + ").",
                    "Focus Timer", MessageBoxButtons.OK, err != null ? MessageBoxIcon.Warning : MessageBoxIcon.Information);
        }

        // Downloads and verifies in the background; the swap waits for a quiet moment (TryApplyStaged).
        void StageUpdate(UpdateInfo u, bool manual)
        {
            updating = true;
            tray.Text = "Focus Timer - downloading " + u.Tag + "...";
            string exe = Application.ExecutablePath;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                string err;
                try { err = Updater.Stage(u, exe); } catch (Exception ex) { err = ex.Message; }
                try
                {
                    BeginInvoke((Action)(() =>
                    {
                        updating = false;
                        UpdateTray(true);
                        if (err != null)
                        {
                            failedTag = u.Tag;
                            if (manual) MessageBox.Show(err, "Focus Timer update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                            return;
                        }
                        staged = u;
                        stagedAt = DateTime.UtcNow;
                        stagedNow = manual;
                        TryApplyStaged();
                    }));
                }
                catch { }
            });
        }

        // A good moment to restart into the update: no window of ours open, no celebration or
        // end-of-session sound playing, the mouse isn't on the timer, and the timer isn't counting
        // (or it has waited ForceAfterHours, for people who never stop it, with time to spare).
        bool ReadyToApply()
        {
            if (staged == null || updating || dialogOpen) return false;
            foreach (Form f in Application.OpenForms) if (f != this && f.Visible) return false;
            if ((DateTime.UtcNow - lastComplete).TotalSeconds < 20) return false;
            if (stagedNow) return true;
            if (Visible && Bounds.Contains(Cursor.Position)) return false;
            if (!running) return true;
            return (DateTime.UtcNow - stagedAt).TotalHours >= ForceAfterHours && remaining.TotalSeconds > 90;
        }

        void TryApplyStaged()
        {
            if (!ReadyToApply()) return;
            var u = staged;
            staged = null;
            string exe = Application.ExecutablePath;
            string err = Updater.Swap(exe);
            if (err != null)
            {
                failedTag = u.Tag;
                if (stagedNow) MessageBox.Show(err, "Focus Timer update", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }
            RestartInto(exe, "--updated");
        }

        void InstallStagedNow() { stagedNow = true; TryApplyStaged(); }

        // Starts exe once this process has exited (it waits on our pid), then exits
        // gracefully so the running session is saved and picked up by the new process.
        void RestartInto(string exe, string extra)
        {
            try
            {
                System.Diagnostics.Process.Start(exe, "--wait " + System.Diagnostics.Process.GetCurrentProcess().Id + (extra != null ? " " + extra : ""));
            }
            catch (Exception ex) { MessageBox.Show("Couldn't restart Focus Timer: " + ex.Message, "Focus Timer"); return; }
            ExitApp();
        }

        void InstallFromMenu()
        {
            if (Installer.IsInstalledCopy) return;
            var r = MessageBox.Show("Install Focus Timer for your Windows account?\n\nIt copies the app to " + Installer.Dir +
                ", adds a Start menu entry and an uninstall entry in Settings > Apps, then restarts from there. Your session carries over.",
                "Install Focus Timer", MessageBoxButtons.OKCancel, MessageBoxIcon.Question);
            if (r != DialogResult.OK) return;
            try { Installer.Install(Settings.StartupEnabled); }
            catch (Exception ex) { MessageBox.Show("Couldn't install: " + ex.Message, "Focus Timer"); return; }
            S.InstallPrompted = true;
            RestartInto(Installer.ExePath, null);
        }

        // ---------------------------------------------------------- edge dock
        const float DockW = 46, StripW = 10, DockOverlap = 10;

        bool IsStrip { get { return docked && S.DockStyle == 1 && S.DockSide != 2; } }
        bool Island { get { return docked && S.DockSide == 2; } }
        int DockPos { get { return S.DockSide == 2 ? S.IslandX : S.DockY; } }
        const float IslandW = 240, IslandH = 40, IslandOpenH = 78, IslandOverlap = 12;
        bool DockBar { get { return BarLike || (S.Progress == 1 && !S.DockShowPlay); } }
        float DockHeight { get { return 108 + (DockBar ? 40 : 0) + (S.DockShowPlay ? 40 : 0) + 4; } }
        float VisibleDockW { get { return IsStrip && !peek ? StripW : DockW; } }

        // The tab is a little wider than what's visible: the extra sits past the screen edge,
        // so only the inner corners look rounded and the tab reads as attached to the edge.
        Rectangle DockedBounds(Screen sc, int y)
        {
            var wa = sc.WorkingArea;
            if (S.DockSide == 2)
            {
                // Island: hangs from the top edge (its top sits just above the screen, so only the
                // lower corners show rounded). `y` is its left edge here; MinValue centres it.
                int iw = Px(IslandW), ih = Px((islandOpen ? IslandOpenH : IslandH) + IslandOverlap);
                int ix = y == int.MinValue ? wa.Left + (wa.Width - iw) / 2 : y;
                ix = Math.Max(wa.Left, Math.Min(wa.Right - iw, ix));
                return new Rectangle(ix, wa.Top - Px(IslandOverlap), iw, ih);
            }
            float vis = VisibleDockW;
            int w = Px(vis + DockOverlap), h = Px(DockHeight);
            if (y == int.MinValue) y = wa.Top + (wa.Height - h) / 2;
            y = Math.Max(wa.Top, Math.Min(wa.Bottom - h, y));
            int x = S.DockSide == 1 ? wa.Left - Px(DockOverlap) : wa.Right - Px(vis);
            return new Rectangle(x, y, w, h);
        }

        void ToggleDock() { if (docked) Undock(); else DockToEdge(); }

        void DockToEdge()
        {
            if (docked) return;
            CommitTask(true);
            SavePos(); // remember where the floating timer was, for expanding later
            var sc = Screen.FromControl(this);
            docked = true;
            S.Docked = true;
            peek = IsStrip;                                     // arrive as a tab first...
            if (IsStrip) peekUntil = DateTime.UtcNow.AddSeconds(1.5); // ...then tuck into the strip
            islandOpen = false;
            var wa = sc.WorkingArea;
            Rectangle target;
            if (S.DockSide == 2)
            {
                target = DockedBounds(sc, Left + Width / 2 - Px(IslandW) / 2); // right above where the timer was
                S.IslandX = target.X;
            }
            else
            {
                target = DockedBounds(sc, Top + Height / 2 - Px(DockHeight) / 2);
                S.DockY = target.Y;
            }
            S.Save();
            hover = null;
            if (S.DockSide == 2) Bounds = new Rectangle(target.X, wa.Top - target.Height, target.Width, target.Height);
            else Bounds = new Rectangle(S.DockSide == 1 ? wa.Left - target.Width : wa.Right, target.Y, target.Width, target.Height);
            ApplyRegion();
            Invalidate();
            UpdatePoll();
            Slide(target.Location, null);
        }

        void Undock()
        {
            if (!docked) return;
            docked = false;
            S.Docked = false;
            peek = collapsing = islandOpen = false;
            hover = null;
            var wa = Screen.FromControl(this).WorkingArea;
            var ns = NormalSize();
            var saved = new Rectangle(S.X, S.Y, ns.Width, ns.Height);
            int nearY = Math.Max(wa.Top, Math.Min(wa.Bottom - ns.Height, Top + Height / 2 - ns.Height / 2));
            bool fromTop = S.DockSide == 2;
            int nearX = Math.Max(wa.Left, Math.Min(wa.Right - ns.Width, Left + Width / 2 - ns.Width / 2));
            Point target = (S.X != int.MinValue && wa.Contains(saved))
                ? saved.Location
                : fromTop ? new Point(nearX, wa.Top + Px(24))
                : new Point(S.DockSide == 1 ? wa.Left + Px(24) : wa.Right - ns.Width - Px(24), nearY);
            if (fromTop) Bounds = new Rectangle(nearX, wa.Top - ns.Height + Px(IslandH), ns.Width, ns.Height);
            else
            {
                int startX = S.DockSide == 1 ? wa.Left + Px(DockW) - ns.Width : wa.Right - Px(DockW);
                Bounds = new Rectangle(startX, target.Y, ns.Width, ns.Height);
            }
            ApplyRegion();
            Invalidate();
            UpdatePoll();
            UpdateOpacity(false);
            Slide(target, null);
        }

        // Slim strip: slide the full tab out on hover, tuck it back in when the pointer leaves.
        void SetPeek(bool on)
        {
            if (!IsStrip || collapsing || peek == on) return;
            var sc = Screen.FromRectangle(Bounds);
            int hidden = Px(DockW - StripW);
            int outward = S.DockSide == 1 ? -hidden : hidden; // towards the screen edge
            hover = null;
            if (on)
            {
                peek = true;
                UpdateWave();
                var target = DockedBounds(sc, Top);
                Bounds = new Rectangle(target.X + outward, target.Y, target.Width, target.Height);
                ApplyRegion();
                Invalidate();
                Slide(target.Location, null);
            }
            else
            {
                collapsing = true; // keep drawing the tab while it slides away
                Slide(new Point(Left + outward, Top), delegate
                {
                    collapsing = false;
                    peek = false;
                    Bounds = DockedBounds(Screen.FromRectangle(Bounds), Top);
                    ApplyRegion();
                    Invalidate();
                });
            }
        }

        // Island: open on hover to show the status and your task, close when the pointer leaves.
        void SetIslandOpen(bool on)
        {
            if (!Island || islandOpen == on) return;
            islandOpen = on;
            hover = null;
            SlideBounds(DockedBounds(Screen.FromRectangle(Bounds), Left), delegate { ApplyRegion(); Invalidate(); });
        }

        void Slide(Point to, Action done) { SlideBounds(new Rectangle(to, Size), done); }

        void SlideBounds(Rectangle to, Action done)
        {
            slideFromSize = Size;
            slideToSize = to.Size;
            slideFrom = Location;
            slideTo = to.Location;
            slideDone = done;
            slideClock.Restart();
            slideTimer.Start();
            SlideStep();
        }

        void SlideStep()
        {
            double e = Math.Min(1.0, slideClock.Elapsed.TotalMilliseconds / 220.0);
            double ease = 1 - Math.Pow(1 - e, 3); // ease-out cubic
            var at = new Point(
                (int)Math.Round(slideFrom.X + (slideTo.X - slideFrom.X) * ease),
                (int)Math.Round(slideFrom.Y + (slideTo.Y - slideFrom.Y) * ease));
            if (slideFromSize == slideToSize) Location = at;
            else
            {
                Bounds = new Rectangle(at, new Size(
                    (int)Math.Round(slideFromSize.Width + (slideToSize.Width - slideFromSize.Width) * ease),
                    (int)Math.Round(slideFromSize.Height + (slideToSize.Height - slideFromSize.Height) * ease)));
                ApplyRegion();
                Invalidate();
            }
            if (e < 1) return;
            slideTimer.Stop();
            var d = slideDone;
            slideDone = null;
            if (d != null) d();
            else SavePos();
        }

        void OnDisplayChanged(object sender, EventArgs e)
        {
            if (IsDisposed) return;
            BeginInvoke((Action)delegate
            {
                if (docked) Bounds = DockedBounds(Screen.FromControl(this), DockPos);
            });
        }

        // ---------------------------------------------------------- pointer poll + fade
        void UpdatePoll()
        {
            if (S.DimIdle || IsStrip || Island) pollTimer.Start();
            else { pollTimer.Stop(); pointerOver = false; }
        }

        void Poll()
        {
            bool over = (Visible && Bounds.Contains(Cursor.Position)) || menu.Visible || dockDrag || editing;
            if (over != pointerOver)
            {
                pointerOver = over;
                if (S.DimIdle) UpdateOpacity(false);
            }
            if (IsStrip && !slideTimer.Enabled)
            {
                bool want = over || DateTime.UtcNow < peekUntil;
                if (want) { leaveTicks = 0; if (!peek) SetPeek(true); }
                else if (peek && ++leaveTicks >= 3) { leaveTicks = 0; SetPeek(false); }
            }
            if (Island && !slideTimer.Enabled)
            {
                bool want = over || DateTime.UtcNow < peekUntil;
                if (want) { leaveTicks = 0; if (!islandOpen) SetIslandOpen(true); }
                else if (islandOpen && ++leaveTicks >= 3) { leaveTicks = 0; SetIslandOpen(false); }
            }
        }

        double TargetOpacity
        {
            get
            {
                double o = S.Opacity / 100.0;
                bool awake = pointerOver || flashTimer.Enabled || dialogOpen || editing || !Visible;
                if (S.DimIdle && !awake) o = Math.Max(0.25, o * 0.45);
                return o;
            }
        }

        void UpdateOpacity(bool instant)
        {
            if (instant) { fadeTimer.Stop(); if (Math.Abs(Opacity - TargetOpacity) > 0.001) Opacity = TargetOpacity; }
            else fadeTimer.Start();
        }

        void FadeStep()
        {
            double t = TargetOpacity, c = Opacity;
            if (Math.Abs(t - c) <= 0.06) { Opacity = t; fadeTimer.Stop(); }
            else Opacity = c + Math.Sign(t - c) * 0.06;
        }

        // ---------------------------------------------------------- task editing
        void BeginEditTask()
        {
            if (compact || docked || editing || !S.ShowTask) return;
            editing = true;
            int th = taskBox.PreferredHeight;
            taskBox.Bounds = new Rectangle(taskRect.X + Px(8), taskRect.Y + (taskRect.Height - th) / 2, taskRect.Width - Px(16), th);
            taskBox.Text = S.Task;
            taskBox.Visible = true;
            Activate();
            taskBox.Focus();
            taskBox.SelectAll();
            Invalidate();
        }

        void CommitTask(bool save)
        {
            if (!editing) return;
            editing = false;
            if (save)
            {
                S.Task = taskBox.Text.Replace("\r", " ").Replace("\n", " ").Trim();
                S.Save();
            }
            taskBox.Visible = false;
            Invalidate();
            UpdateTray(false);
        }

        void TaskBoxKeyDown(object sender, KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; CommitTask(true); }
            else if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; CommitTask(false); }
        }

        // ---------------------------------------------------------- tray + menu
        void UpdateTray(bool force)
        {
            Color c = ProgressColor;
            float rem = 1f - Elapsed;
            int bucket = (int)(rem * 48);
            if (force || bucket != trayBucket || c != trayColor)
            {
                trayBucket = bucket;
                trayColor = c;
                int sz = SystemInformation.SmallIconSize.Width;
                using (var bmp = IconArt.Draw(sz, c, rem))
                {
                    IntPtr h = bmp.GetHicon();
                    IntPtr old = trayHicon;
                    tray.Icon = Icon.FromHandle(h);
                    trayHicon = h;
                    if (old != IntPtr.Zero) Native.DestroyIcon(old);
                }
            }
            string state = running ? "" : (IsPaused ? " (paused)" : " (ready)");
            string txt = (mode == Mode.Focus ? "Focus " : "Break ") + Format(remaining) + state;
            if (!string.IsNullOrEmpty(S.Task)) txt += " - " + S.Task;
            if (txt.Length > 63) txt = txt.Substring(0, 60) + "...";
            tray.Text = txt;
        }

        string SideName { get { return S.DockSide == 2 ? "top" : S.DockSide == 1 ? "left" : "right"; } }

        void BuildMenu()
        {
            while (menu.Items.Count > 0) menu.Items[0].Dispose();

            if (staged != null)
            {
                MenuItem("Restart to update to " + staged.Tag, null, InstallStagedNow).Font = new Font(menu.Font, FontStyle.Bold);
                menu.Items.Add(new ToolStripSeparator());
            }
            MenuItem(running ? "Pause" : (IsPaused ? "Resume" : "Start"), "Space", Toggle);
            MenuItem("Reset", "R", Reset);
            if (mode == Mode.Break || S.BreakMinutes > 0)
                MenuItem(mode == Mode.Focus ? "Skip to break" : "Skip to focus", "N", Skip);
            menu.Items.Add(new ToolStripSeparator());

            var presets = Presets;
            for (int i = 0; i < presets.Count; i++)
            {
                int pi = i;
                var it = MenuItem(presets[i].Label, (i + 1).ToString(CultureInfo.InvariantCulture), () => ApplyPreset(pi));
                it.Checked = presets[i].Focus == S.FocusMinutes && presets[i].Break == S.BreakMinutes;
            }
            var len = new ToolStripMenuItem(mode == Mode.Focus ? "Focus length" : "Break length");
            int cur = (int)Math.Round(total.TotalMinutes);
            int[] lengths = mode == Mode.Focus ? new[] { 5, 10, 15, 20, 25, 30, 45, 60, 90 } : new[] { 1, 3, 5, 10, 15, 20 };
            foreach (int p in lengths)
            {
                int pp = p;
                var it = new ToolStripMenuItem(p + " min");
                it.Checked = cur == p;
                it.Click += delegate { SetMinutes(pp, true); };
                len.DropDownItems.Add(it);
            }
            len.DropDownItems.Add(new ToolStripSeparator());
            var custom = new ToolStripMenuItem("Custom...");
            custom.Click += delegate { AskMinutes(); };
            len.DropDownItems.Add(custom);
            len.DropDown.Renderer = menu.Renderer;
            menu.Items.Add(len);
            menu.Items.Add(new ToolStripSeparator());

            if (!string.IsNullOrEmpty(S.Task) || queue.Next != null)
                MenuItem(queue.Next != null ? "Task done, next: " + Short(queue.Next) : "Mark task done", "C", CompleteTask);
            MenuItem("Task queue..." + (queue.Items.Count > 0 ? "  (" + queue.Items.Count + " waiting)" : ""), "Q", OpenTasks);
            MenuItem("History && streaks...", "H", OpenHistory);
            menu.Items.Add(new ToolStripSeparator());

            var theme = new ToolStripMenuItem("Theme");
            for (int i = 0; i < Pal.ThemeNames.Length; i++)
            {
                int ti = i;
                var it = new ToolStripMenuItem(Pal.ThemeNames[i]);
                it.Checked = S.Theme == i;
                it.Click += delegate { SetTheme(ti); };
                theme.DropDownItems.Add(it);
            }
            theme.DropDown.Renderer = menu.Renderer;
            menu.Items.Add(theme);
            MenuItem(docked ? "Expand from edge" : S.DockSide == 2 ? "Dock to top of screen" : "Dock to " + SideName + " edge", "D", ToggleDock);
            MenuItem("Mini mode", "M", ToggleCompact).Checked = compact && !docked;
            MenuItem("Always on top", null, ToggleTopMost).Checked = S.AlwaysOnTop;
            MenuItem("Settings...", null, OpenSettings);
            if (!Installer.IsInstalledCopy) MenuItem("Install Focus Timer...", null, InstallFromMenu);
            menu.Items.Add(new ToolStripSeparator());
            MenuItem(Visible ? "Hide to tray" : "Show timer", Visible ? "Esc" : null, ToggleVisible);
            MenuItem("Exit", null, ExitApp);
        }

        static string Short(string s) { return s.Length > 32 ? s.Substring(0, 30) + "..." : s; }

        ToolStripMenuItem MenuItem(string text, string keys, Action act)
        {
            var it = new ToolStripMenuItem(text);
            if (keys != null) { it.ShortcutKeyDisplayString = keys; it.ShowShortcutKeys = true; }
            it.Click += delegate { act(); };
            menu.Items.Add(it);
            return it;
        }

        // ---------------------------------------------------------- painting
        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            Color mc = ModeColor;
            g.Clear(flashOn ? Pal.Mix(Pal.Bg, mc, 0.30f) : Pal.Bg);
            zones.Clear();
            if (Island) PaintIsland(g, mc);
            else if (docked) PaintDocked(g, mc);
            else if (compact) PaintCompact(g, mc);
            else PaintFull(g, mc);
            int rad = CornerRadius[S.Corners];
            if (!dwmCorners)
                using (var p = new Pen(Pal.Border))
                using (var path = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), rad * k))
                    g.DrawPath(p, path);
        }

        void StatusLabel(out string label, out Color color)
        {
            label = mode == Mode.Focus ? "FOCUS" : (longBreak ? "LONG BREAK" : "BREAK");
            color = running ? ModeColor : Pal.Muted;
            if (IsPaused) { label = "PAUSED"; color = Pal.Paused; }
        }

        // Thin bar: horizontal (fills left to right) or vertical (fills bottom to top).
        void Bar(Graphics g, RectangleF track, bool vertical, bool allowWave = true)
        {
            if (allowWave && S.Progress == 3) { Wave(g, track, vertical); return; }
            float th = vertical ? track.Width : track.Height;
            Gfx.FillRound(g, track, th / 2, Pal.Track);
            float frac = Elapsed;
            if (frac <= 0) return;
            if (vertical)
            {
                float fh = Math.Max(th, track.Height * frac);
                Gfx.FillRound(g, new RectangleF(track.X, track.Bottom - fh, th, fh), th / 2, ProgressColor);
            }
            else Gfx.FillRound(g, new RectangleF(track.X, track.Y, Math.Max(th, track.Width * frac), th), th / 2, ProgressColor);
        }

        // ---------------------------------------------------------- wave progress
        // Elapsed time is a gently travelling sine line; the rest is a flat track.
        // The wave flattens out when paused. The animation timer only runs while
        // the wave is on screen and moving, and it repaints just the bar.
        readonly Timer waveTimer = new Timer();
        float wavePhase, waveAmp;
        Rectangle waveRect;
        DateTime waveLast;

        bool BarLike { get { return S.Progress == 0 || S.Progress == 3; } }

        bool WaveVisible
        {
            get { return S.Progress == 3 && Visible && (running || IsPaused) && !(IsStrip && !peek && !collapsing); }
        }

        void UpdateWave()
        {
            bool want = WaveVisible && (running || waveAmp > 0.01f);
            if (!want && !running) waveAmp = 0;
            if (want == waveTimer.Enabled) return;
            waveLast = DateTime.UtcNow;
            if (want) waveTimer.Start(); else waveTimer.Stop();
        }

        void WaveStep()
        {
            DateTime now = DateTime.UtcNow;
            float dt = Math.Min(0.1f, (float)(now - waveLast).TotalSeconds);
            waveLast = now;
            if (running) wavePhase = (wavePhase + dt * 5.5f) % (float)(Math.PI * 2);
            float target = running ? 1f : 0f;
            waveAmp += Math.Sign(target - waveAmp) * Math.Min(Math.Abs(target - waveAmp), dt * 3f);
            if (!waveRect.IsEmpty) Invalidate(waveRect);
            if (!WaveVisible || (!running && waveAmp <= 0.001f)) { waveAmp = running ? waveAmp : 0; waveTimer.Stop(); }
        }

        void Wave(Graphics g, RectangleF track, bool vertical)
        {
            float len = vertical ? track.Height : track.Width;
            float th = Math.Max(2f, (vertical ? track.Width : track.Height) * 0.8f);
            float amp = (vertical ? 2f : 2.6f) * k * waveAmp;
            float lambda = (vertical ? 9f : 14f) * k, gap = 4f * k;
            float fl = len * Elapsed;
            float cx = track.X + track.Width / 2, cy = track.Y + track.Height / 2;
            Func<float, float, PointF> at = (t, off) => vertical
                ? new PointF(cx + off, track.Bottom - t)
                : new PointF(track.X + t, cy + off);

            using (var pen = new Pen(Pal.Track, th) { StartCap = LineCap.Round, EndCap = LineCap.Round })
            {
                float rs = fl > 0 ? Math.Min(len, fl + gap + th) : 0;
                if (len - rs > 0.5f) g.DrawLine(pen, at(rs, 0), at(len, 0));
            }
            waveRect = Rectangle.Round(RectangleF.Inflate(track, vertical ? amp + 4 * k : 2 * k, vertical ? 2 * k : amp + 4 * k));
            waveRect.Inflate(Px(3), Px(3));
            if (fl < 0.5f) return;

            float step = Math.Max(1f, 1.5f * k), ramp = lambda / 2;
            int n = Math.Max(2, (int)Math.Ceiling(fl / step) + 1);
            var pts = new PointF[n];
            for (int i = 0; i < n; i++)
            {
                float t = Math.Min(fl, i * step);
                float env = Math.Min(1f, Math.Min(t / ramp, 1f));
                float off = amp * env * (float)Math.Sin(2 * Math.PI * t / lambda - wavePhase);
                pts[i] = at(t, off);
            }
            using (var pen = new Pen(ProgressColor, th) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                g.DrawLines(pen, pts);
        }

        // Progress ring hugging a round button.
        void Ring(Graphics g, RectangleF button)
        {
            float w = 3f * k, gap = 3.5f * k;
            var r = RectangleF.Inflate(button, gap + w / 2, gap + w / 2);
            using (var p = new Pen(Pal.Track, w)) g.DrawEllipse(p, r);
            float frac = Elapsed;
            if (frac <= 0.002f) return;
            using (var p = new Pen(ProgressColor, w))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                if (frac >= 0.999f) g.DrawEllipse(p, r);
                else g.DrawArc(p, r, -90, 360 * frac);
            }
        }

        void PaintFull(Graphics g, Color mc)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            float pad = 18 * k;
            float dy = S.ShowTask ? 0 : -26 * k;

            // ---- status row
            string label; Color lc;
            StatusLabel(out label, out lc);
            float rowY = 21 * k, dotD = 7 * k;
            using (var b = new SolidBrush(lc)) g.FillEllipse(b, pad, rowY - dotD / 2, dotD, dotD);
            float lx = pad + dotD + 7 * k;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.LineAlignment = StringAlignment.Center;
                using (var b = new SolidBrush(lc)) g.DrawString(label, fLabel, b, lx, rowY + 0.5f * k, sf);
                float lw = g.MeasureString(label, fLabel, PointF.Empty, sf).Width;
                string info = S.ShowDone ? DoneText() : null;
                if (info != null)
                {
                    float ix0 = lx + lw + 7 * k, avail = W - 10 * k - 4 * 26 * k - 4 * k - ix0;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    using (var b = new SolidBrush(Pal.Dim))
                        g.DrawString("·  " + info, fSmall, b, new RectangleF(ix0, rowY - 8 * k, Math.Max(0, avail), 17 * k), sf);
                }
            }

            // ---- small icon buttons (top right)
            float ib = 26 * k, ix = W - 10 * k - ib, iy = rowY - ib / 2;
            IconButton(g, "close", "", ix, iy, ib, true); ix -= ib;
            IconButton(g, "settings", "", ix, iy, ib, false); ix -= ib;
            IconButton(g, "compact", "", ix, iy, ib, false); ix -= ib;
            IconButton(g, "dock", S.DockSide == 2 ? "\uE70E" : S.DockSide == 1 ? "" : "", ix, iy, ib, false);

            // ---- task row
            if (S.ShowTask)
            {
                var tr = new RectangleF(pad - 8 * k, 35 * k, W - 2 * pad + 16 * k, 26 * k);
                taskRect = Rectangle.Round(tr);
                AddZone("task", taskRect);
                if (editing || hover == "task") Gfx.FillRound(g, tr, 7 * k, Pal.Surface);
                bool showDone = !editing && (!string.IsNullOrEmpty(S.Task) || queue.Items.Count > 0);
                float doneD = 22 * k, textW = tr.Width - 16 * k;
                if (showDone)
                {
                    var dr = new RectangleF(tr.Right - 3 * k - doneD, tr.Y + (tr.Height - doneD) / 2, doneD, doneD);
                    textW -= doneD + 6 * k;
                    if (queue.Items.Count > 0)
                    {
                        string qn = "+" + queue.Items.Count;
                        using (var sf = new StringFormat(StringFormat.GenericTypographic) { Alignment = StringAlignment.Far, LineAlignment = StringAlignment.Center })
                        using (var b = new SolidBrush(Pal.Dim))
                            g.DrawString(qn, fSmall, b, new RectangleF(dr.X - 34 * k, dr.Y, 31 * k, dr.Height), sf);
                        textW -= 30 * k;
                    }
                    AddZone("taskdone", Rectangle.Round(dr));
                    bool hot = hover == "taskdone";
                    if (hot) Gfx.FillRound(g, dr, 6 * k, Pal.SurfaceHover);
                    Gfx.Glyph(g, "\uE73E", fIcon, hot ? ModeColor : Pal.Dim, dr);
                }
                if (!editing)
                {
                    bool empty = string.IsNullOrEmpty(S.Task);
                    using (var sf = new StringFormat(StringFormat.GenericTypographic))
                    using (var b = new SolidBrush(empty ? Pal.Dim : Pal.Text))
                    {
                        sf.LineAlignment = StringAlignment.Center;
                        sf.Trimming = StringTrimming.EllipsisCharacter;
                        sf.FormatFlags |= StringFormatFlags.NoWrap;
                        g.DrawString(empty ? (queue.Next != null ? "Press ✓ to start: " + queue.Next : "What's the one thing you're doing?") : S.Task,
                            empty ? fTaskHint : fTask, b, new RectangleF(pad, tr.Y, Math.Max(0, textW), tr.Height), sf);
                    }
                }
            }

            // ---- big time
            string t = FaceText();
            float cy = 92 * k + dy;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.LineAlignment = StringAlignment.Center;
                var sz = g.MeasureString(t, fTime, PointF.Empty, sf);
                var timeRect = new RectangleF(pad - 8 * k, cy - 25 * k, sz.Width + 16 * k, 50 * k);
                AddZone("time", Rectangle.Round(timeRect));
                if (hover == "time" && !running) Gfx.FillRound(g, timeRect, 8 * k, Pal.Surface);
                using (var b = new SolidBrush(Pal.Text)) g.DrawString(t, fTime, b, pad, cy - 1 * k, sf);
            }

            // ---- play / reset
            float pd = 46 * k, rd = 36 * k;
            float px = W - pad - pd - (S.Progress == 1 ? 4 * k : 0);
            var playRect = new RectangleF(px, cy - pd / 2, pd, pd);
            if (S.Progress == 1) Ring(g, playRect);
            CircleButton(g, "play", running ? "" : "", px, cy - pd / 2, pd, mc, true);
            if (S.ShowReset)
                CircleButton(g, "reset", "", px - (S.Progress == 1 ? 16 : 10) * k - rd, cy - rd / 2, rd, mc, false);

            // ---- progress bar
            if (BarLike) Bar(g, new RectangleF(pad, H - 16 * k, W - 2 * pad, 4 * k), false);
        }

        void PaintCompact(Graphics g, Color mc)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            bool bar = BarLike;
            float pad = 15 * k, cy = bar ? (H - 4 * k) / 2f : H / 2f;
            string label; Color lc;
            StatusLabel(out label, out lc);

            float dotD = 7 * k;
            using (var b = new SolidBrush(lc)) g.FillEllipse(b, pad, cy - dotD / 2, dotD, dotD);

            float pd = 32 * k;
            float playX = W - (S.Progress == 1 ? 17 : 12) * k - pd;
            string t = FaceText();
            float tx = pad + dotD + 9 * k;
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.LineAlignment = StringAlignment.Center;
                using (var b = new SolidBrush(Pal.Text)) g.DrawString(t, fTimeSmall, b, tx, cy + 1 * k, sf);
                if (S.MiniShowTask)
                {
                    float tw = g.MeasureString(t, fTimeSmall, PointF.Empty, sf).Width;
                    float x0 = tx + tw + 12 * k;
                    bool empty = string.IsNullOrEmpty(S.Task);
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    using (var b = new SolidBrush(empty ? Pal.Dim : Pal.Muted))
                        g.DrawString(empty ? "no task set" : S.Task, empty ? fTaskHint : fTask, b,
                            new RectangleF(x0, cy - 12 * k, Math.Max(0, playX - 10 * k - x0), 24 * k), sf);
                }
            }
            AddZone("time", new Rectangle(0, 0, (int)playX - Px(4), H));

            var playRect = new RectangleF(playX, cy - pd / 2, pd, pd);
            if (S.Progress == 1) Ring(g, playRect);
            CircleButton(g, "play", running ? "" : "", playX, cy - pd / 2, pd, mc, true);

            if (bar) Bar(g, new RectangleF(pad, H - 7 * k, W - 2 * pad, 3 * k), false);
        }

        // Top island: dot, time, progress and play on one line; hovering opens a second line
        // with the status, your task, reset and expand.
        void PaintIsland(Graphics g, Color mc)
        {
            int W = ClientSize.Width;
            float oy = IslandOverlap * k, h0 = IslandH * k, cy = oy + h0 / 2f, pad = 16 * k;
            string label; Color lc;
            StatusLabel(out label, out lc);

            float dotD = 7 * k;
            using (var b = new SolidBrush(lc)) g.FillEllipse(b, pad, cy - dotD / 2, dotD, dotD);
            string t = FaceText();
            float tx = pad + dotD + 9 * k, tw;
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center })
            {
                using (var b = new SolidBrush(Pal.Text)) g.DrawString(t, fDockMin, b, tx, cy + 1 * k, sf);
                tw = g.MeasureString(t, fDockMin, PointF.Empty, sf).Width;
            }

            float pd = 28 * k, playX = W - (S.Progress == 1 ? 12 : 8) * k - pd;
            var playRect = new RectangleF(playX, cy - pd / 2, pd, pd);
            float bx0 = tx + tw + 12 * k, bx1 = playX - 12 * k;
            if ((S.Progress == 0 || S.Progress == 3) && bx1 - bx0 > 16 * k)
            {
                float bh = (S.Progress == 3 ? 10 : 4) * k;
                Bar(g, new RectangleF(bx0, cy - bh / 2, bx1 - bx0, bh), false);
            }
            AddZone("time", new Rectangle(0, (int)oy, (int)playX - Px(4), (int)h0));
            if (S.Progress == 1) Ring(g, playRect);
            CircleButton(g, "play", running ? "\uE769" : "\uE768", playX, cy - pd / 2, pd, mc, true);

            if (ClientSize.Height < Px(IslandH + IslandOverlap + 14)) return; // closed
            float y2 = oy + h0, rowH = (IslandOpenH - IslandH) * k, cy2 = y2 + rowH / 2 - 2 * k;
            using (var p = new Pen(Pal.Border)) g.DrawLine(p, pad, y2, W - pad, y2);
            float eb = 26 * k;
            IconButton(g, "expand", "\uE70D", W - 8 * k - eb, cy2 - eb / 2, eb, false);
            IconButton(g, "reset", "\uE72C", W - 12 * k - 2 * eb, cy2 - eb / 2, eb, false);
            using (var sf = new StringFormat(StringFormat.GenericTypographic) { LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
            {
                float lw;
                using (var b = new SolidBrush(lc)) g.DrawString(label, fLabel, b, pad, cy2, sf);
                lw = g.MeasureString(label, fLabel, PointF.Empty, sf).Width;
                bool empty = string.IsNullOrEmpty(S.Task);
                float x0 = pad + lw + 10 * k, x1 = W - 18 * k - 2 * eb;
                using (var b = new SolidBrush(empty ? Pal.Dim : Pal.Muted))
                    g.DrawString(empty ? "no task set" : S.Task, empty ? fTaskHint : fTask, b, new RectangleF(x0, cy2 - 11 * k, Math.Max(0, x1 - x0), 22 * k), sf);
            }
        }

        // ---------------------------------------------------------- hotkeys, notes, weekly, ambient
        void ApplyHotkeys()
        {
            if (!IsHandleCreated) return;
            Native.UnregisterHotKey(Handle, 1);
            Native.UnregisterHotKey(Handle, 2);
            hotkeyError = null;
            if (S.Hotkey <= 0) return;
            uint mods = Hotkeys.Mods(S.Hotkey) | 0x4000; // MOD_NOREPEAT
            bool a = Native.RegisterHotKey(Handle, 1, mods, (uint)Keys.Space);
            bool b = Native.RegisterHotKey(Handle, 2, mods, (uint)Keys.N);
            if (!a || !b)
                hotkeyError = (a ? "" : Hotkeys.Names[S.Hotkey] + "+Space") + (!a && !b ? " and " : "") + (b ? "" : Hotkeys.Names[S.Hotkey] + "+N") +
                              (!a && !b ? " are" : " is") + " already used by another app. Pick other keys in Settings > Focus.";
        }

        // ---------------------------------------------------------- away pause, distraction guard
        void UpdateWatch()
        {
            bool on = awayPaused || (running && mode == Mode.Focus && (S.AwayMinutes > 0 || S.GuardMode > 0));
            if (on && !watchTimer.Enabled) watchTimer.Start();
            else if (!on && watchTimer.Enabled) watchTimer.Stop();
        }

        void WatchTick()
        {
            if (awayPaused)
            {
                if (running || mode != Mode.Focus) { awayPaused = false; UpdateWatch(); return; }
                if (awayBubble == null && Native.IdleSeconds() < 2) ShowAwayPrompt(); // you're back
                return;
            }
            if (!running || mode != Mode.Focus) return;
            double idle = Native.IdleSeconds();
            if (S.AwayMinutes > 0 && idle >= S.AwayMinutes * 60) { AwayPause(idle); return; }
            if (S.GuardMode > 0 && !dialogOpen && idle < 30) GuardCheck();
        }

        // Pauses as of the moment you left, so the time away doesn't count as focus.
        void AwayPause(double idleSeconds)
        {
            awayFromUtc = DateTime.UtcNow.AddSeconds(-idleSeconds);
            Pause();
            remaining += TimeSpan.FromSeconds(idleSeconds);
            if (remaining > total) remaining = total;
            awayPaused = true;
            Refresh2();
        }

        void ShowAwayPrompt()
        {
            var away = DateTime.UtcNow - awayFromUtc;
            int mins = Math.Max(1, (int)Math.Round(away.TotalMinutes));
            string at = awayFromUtc.ToLocalTime().ToString("t", CultureInfo.CurrentCulture);
            var b = new PromptBubble("Welcome back",
                "Focus paused at " + at + " when you stepped away (" + mins + " min). That time wasn't counted.",
                "Resume", "Count it too", Pal.Accent(S.Accent), 0);
            b.Primary += delegate { Start(); };
            b.Secondary += delegate
            {
                var left = remaining - (DateTime.UtcNow - awayFromUtc);
                remaining = left > TimeSpan.FromSeconds(1) ? left : TimeSpan.FromSeconds(1);
                Start();
            };
            b.FormClosed += delegate { awayBubble = null; awayPaused = false; UpdateWatch(); };
            awayBubble = b;
            PlaceBubble(b, Screen.FromRectangle(Bounds));
            b.Show(this);
        }

        void GuardCheck()
        {
            var now = DateTime.UtcNow;
            if (now < guardSnoozeUtc) return;
            IntPtr h;
            string term = Guard.Match(S.GuardList, out h);
            if (term == null) { guardHwnd = IntPtr.Zero; return; }
            if (h == guardHwnd && (now - guardShownUtc).TotalSeconds < 60) return; // already told you about this one
            if (guardBubble != null && !guardBubble.IsDisposed) guardBubble.Close();
            guardHwnd = h;
            guardShownUtc = now;
            string doing = string.IsNullOrEmpty(S.Task) ? "You're focusing" : "You're focusing on " + S.Task;
            doing += " (" + MinutesLeft + " min left).";
            bool minimise = S.GuardMode == 2;
            if (minimise) Guard.Minimise(h);
            var b = new PromptBubble(minimise ? "Minimised " + term : term + " during focus?",
                minimise ? doing : term + " is on your distraction list. " + doing,
                "Back to work", "Allow 5 min", Pal.Accent(S.Accent), 20);
            var target = h;
            if (!minimise) b.Primary += delegate { Guard.Minimise(target); };
            b.Secondary += delegate
            {
                guardSnoozeUtc = DateTime.UtcNow.AddMinutes(5);
                if (minimise) Guard.Restore(target);
            };
            b.FormClosed += delegate { if (guardBubble == b) guardBubble = null; };
            guardBubble = b;
            Screen sc;
            try { sc = Screen.FromHandle(h); } catch { sc = Screen.PrimaryScreen; }
            var wa = sc.WorkingArea;
            b.Location = new Point(wa.Left + (wa.Width - b.Width) / 2, wa.Top + Px(Island ? IslandOpenH + 16 : 24));
            b.Show(this);
            if (IsStrip || Island) peekUntil = DateTime.UtcNow.AddSeconds(4);
        }

        // Next to the timer if it's showing, otherwise bottom-right.
        void PlaceBubble(Form f, Screen sc)
        {
            var wa = sc.WorkingArea;
            int x, y;
            if (Visible)
            {
                x = Left + Width / 2 - f.Width / 2;
                y = Bottom + Px(8);
                if (y + f.Height > wa.Bottom) y = Top - f.Height - Px(8);
            }
            else { x = wa.Right - f.Width - 16; y = wa.Bottom - f.Height - 16; }
            f.Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - f.Width, x)), Math.Max(wa.Top, Math.Min(wa.Bottom - f.Height, y)));
        }

        void UpdateAmbient()
        {
            bool want = S.Ambient > 0 && running && mode == Mode.Focus;
            Ambient.Set(want ? Ambient.PathFor(S.Ambient, S.AmbientFile) : null, S.AmbientVolume);
        }

        void NoteTick()
        {
            if (DateTime.UtcNow < noteDue || dialogOpen) return;
            foreach (Form f in Application.OpenForms) if (f is Celebration && f.Visible) return; // let it finish
            noteTimer.Stop();
            ShowNotePrompt();
        }

        void ShowNotePrompt()
        {
            if (noteForm != null && !noteForm.IsDisposed) noteForm.Close();
            string sub = noteMinutes + " min of focus" + (string.IsNullOrEmpty(noteTask) ? "" : "  ·  " + noteTask);
            var when = noteWhen;
            var nf = new NoteForm(sub, Pal.Accent(S.Accent));
            nf.Saved += text => history.AddNote(when, text);
            var wa = Screen.FromRectangle(Bounds).WorkingArea;
            int x, y;
            if (Visible)
            {
                x = Left + Width / 2 - nf.Width / 2;
                y = Bottom + Px(8);
                if (y + nf.Height > wa.Bottom) y = Top - nf.Height - Px(8);
            }
            else { x = wa.Right - nf.Width - 16; y = wa.Bottom - nf.Height - 16; }
            nf.Location = new Point(Math.Max(wa.Left, Math.Min(wa.Right - nf.Width, x)), Math.Max(wa.Top, Math.Min(wa.Bottom - nf.Height, y)));
            noteForm = nf;
            nf.Show(this);
        }

        // Once a week (the first time the app runs from Monday on), a note about last week.
        void MaybeWeekly()
        {
            if (!S.WeeklySummary) return;
            DateTime today = DateTime.Today;
            DateTime monday = today.AddDays(-(((int)today.DayOfWeek + 6) % 7));
            string key = monday.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (S.LastWeekly == key) return;
            S.LastWeekly = key;
            S.Save();
            string title, body = history.WeekSummary(monday.AddDays(-7), out title);
            if (body == null) return;
            try { tray.ShowBalloonTip(10000, title, body + "\nClick to open History.", ToolTipIcon.Info); } catch { }
            weeklyBalloon = true;
        }

        void PaintDocked(Graphics g, Color mc)
        {
            if (IsStrip && !peek && !collapsing) { PaintStrip(g, mc); return; }
            float ox = S.DockSide == 1 ? Px(DockOverlap) : 0;
            float vw = DockW * k, cx = ox + vw / 2f;
            string label; Color lc;
            StatusLabel(out label, out lc);

            float eb = 30 * k;
            IconButton(g, "expand", S.DockSide == 1 ? "" : "", cx - eb / 2, 8 * k, eb, false);

            float dd = 6 * k;
            using (var b = new SolidBrush(lc)) g.FillEllipse(b, cx - dd / 2, 48 * k, dd, dd);

            string big, small;
            if (S.ShowSeconds)
            {
                int secs = (int)Math.Ceiling(Math.Max(0, remaining.TotalSeconds));
                big = (secs / 60).ToString("00", CultureInfo.InvariantCulture);
                small = (secs % 60).ToString("00", CultureInfo.InvariantCulture);
            }
            else { big = MinutesLeft.ToString(CultureInfo.InvariantCulture); small = "min"; }
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                using (var b = new SolidBrush(Pal.Text)) g.DrawString(big, fDockMin, b, cx, 74 * k, sf);
                using (var b = new SolidBrush(Pal.Muted)) g.DrawString(small, fDockSec, b, cx, 95 * k, sf);
            }
            AddZone("time", new Rectangle((int)ox, Px(58), Px(DockW), Px(48)));

            float y = 110 * k;
            if (DockBar)
            {
                Bar(g, new RectangleF(cx - 2 * k, y, 4 * k, 32 * k), true);
                y += 40 * k;
            }
            if (S.DockShowPlay)
            {
                float pd = (S.Progress == 1 ? 26 : 30) * k;
                var pr = new RectangleF(cx - pd / 2, y + (32 * k - pd) / 2 + 2 * k, pd, pd);
                if (S.Progress == 1) Ring(g, pr);
                CircleButton(g, "play", running ? "" : "", pr.X, pr.Y, pd, mc, true);
            }
        }

        // Collapsed slim strip: just a progress line hugging the screen edge.
        void PaintStrip(Graphics g, Color mc)
        {
            int H = ClientSize.Height;
            float ox = S.DockSide == 1 ? Px(DockOverlap) : 0;
            float sw = StripW * k;
            var track = new RectangleF(ox + 3 * k, 12 * k, sw - 6 * k, H - 24 * k);
            if (running || IsPaused) Bar(g, track, true, false);
            else Gfx.FillRound(g, track, track.Width / 2, Pal.Track);
            using (var b = new SolidBrush(running ? mc : (IsPaused ? Pal.Paused : Pal.Muted)))
                g.FillEllipse(b, ox + sw / 2 - 2.5f * k, 4 * k, 5 * k, 5 * k);
            AddZone("strip", new Rectangle(0, 0, Width, H));
        }

        void IconButton(Graphics g, string id, string glyph, float x, float y, float d, bool danger)
        {
            var r = new RectangleF(x, y, d, d);
            AddZone(id, Rectangle.Round(r));
            bool hot = hover == id;
            var inner = RectangleF.Inflate(r, -2 * k, -2 * k);
            if (hot) Gfx.FillRound(g, inner, 6 * k, danger ? Pal.Danger : Pal.SurfaceHover);
            else if (id == "expand") Gfx.FillRound(g, inner, 6 * k, Pal.Surface); // keep "expand" discoverable
            Color fg = hot ? (danger ? Color.White : Pal.Text) : (id == "expand" ? Pal.Muted : Pal.Dim);
            Gfx.Glyph(g, glyph, fIcon, fg, r);
        }

        void CircleButton(Graphics g, string id, string glyph, float x, float y, float d, Color mc, bool primary)
        {
            var r = new RectangleF(x, y, d, d);
            AddZone(id, Rectangle.Round(r));
            if (nudging && id == "play")
            {
                float t = (float)(((DateTime.UtcNow - pulseStart).TotalSeconds % 1.6) / 1.6);
                float grow = (2 + 10 * t) * k;
                using (var p = new Pen(Color.FromArgb((int)(170 * (1 - t)), mc), 2.5f * k))
                    g.DrawEllipse(p, RectangleF.Inflate(r, grow, grow));
                pulseRect = Rectangle.Round(RectangleF.Inflate(r, 16 * k, 16 * k));
            }
            bool hot = hover == id, pressed = hot && mouseDown && downZone == id;
            Color fill, fg;
            if (primary)
            {
                fill = pressed ? Pal.Mix(mc, Color.Black, 0.15f) : hot ? Pal.Mix(mc, Color.White, 0.14f) : mc;
                fg = Pal.On(mc);
            }
            else
            {
                fill = pressed ? Pal.Border : hot ? Pal.SurfaceHover : Pal.Surface;
                fg = hot ? Pal.Text : Pal.Muted;
            }
            using (var b = new SolidBrush(fill)) g.FillEllipse(b, r);
            var gr = r;
            if (glyph == "") gr.X += 1.5f * k; // optical centring of the play triangle
            Gfx.Glyph(g, glyph, primary ? (compact || docked ? fIconMid : fIconBig) : fIcon, fg, gr);
        }

        void AddZone(string id, Rectangle r) { zones.Add(new KeyValuePair<string, Rectangle>(id, r)); }

        string ZoneAt(Point p)
        {
            for (int i = zones.Count - 1; i >= 0; i--)
                if (zones[i].Value.Contains(p)) return zones[i].Key;
            return null;
        }

        static bool IsButton(string z)
        {
            return z == "play" || z == "reset" || z == "close" || z == "settings" || z == "compact" || z == "dock" || z == "expand" || z == "taskdone";
        }

        string TipFor(string z)
        {
            switch (z)
            {
                case "play": return running ? "Pause (Space)" : "Start (Space)";
                case "reset": return "Reset (R)";
                case "close": return "Hide to tray (Esc)";
                case "settings": return "Settings";
                case "compact": return "Mini mode (M)";
                case "dock": return S.DockSide == 2 ? "Dock to the top of the screen (D)" : "Dock to the " + SideName + " edge (D)";
                case "expand": return "Expand (D)";
                case "task": return "Click to set your one task (T)";
                case "taskdone": return queue.Next != null ? "Done - next: " + Short(queue.Next) + " (C)" : "Mark this task done (C)";
                case "strip": return "Hover to peek - double-click to expand";
                case "time":
                    if (Island) return "Drag to move along the top - double-click to expand";
                    if (docked) return "Drag to move along the edge - double-click to expand";
                    return compact ? "Double-click to expand - scroll to change minutes" : "Click or scroll to change minutes";
                default: return "";
            }
        }

        // ---------------------------------------------------------- input
        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (editing && !taskRect.Contains(e.Location)) CommitTask(true);
            if (e.Button == MouseButtons.Left)
            {
                mouseDown = true;
                downPt = e.Location;
                downZone = ZoneAt(e.Location);
                Invalidate();
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (dockDrag)
            {
                if (Island)
                {
                    // Island: slide along the top edge, onto another monitor's top if you go there.
                    Bounds = DockedBounds(Screen.FromPoint(Cursor.Position), Cursor.Position.X - dragGrabX);
                    return;
                }
                // Docked: slide along the edge only.
                var wa = Screen.FromControl(this).WorkingArea;
                Top = Math.Max(wa.Top, Math.Min(wa.Bottom - Height, Cursor.Position.Y - dragGrabY));
                return;
            }
            if (mouseDown && !IsButton(downZone) &&
                (Math.Abs(e.X - downPt.X) > 4 * k || Math.Abs(e.Y - downPt.Y) > 4 * k))
            {
                // Drag the window from anywhere that isn't a button.
                mouseDown = false;
                downZone = null;
                if (docked)
                {
                    dockDrag = true;
                    dragGrabY = downPt.Y;
                    dragGrabX = downPt.X;
                    Capture = true;
                    return;
                }
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
                SavePos();
                return;
            }
            string z = ZoneAt(e.Location);
            if (z != hover)
            {
                hover = z;
                Cursor = z != null && z != "strip" ? Cursors.Hand : Cursors.Default;
                tip.SetToolTip(this, TipFor(z));
                Invalidate();
            }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            if (hover != null) { hover = null; Invalidate(); }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (dockDrag)
            {
                dockDrag = false;
                Capture = false;
                SavePos();
                return;
            }
            if (e.Button == MouseButtons.Right) { menu.Show(this, e.Location); return; }
            if (!mouseDown) return;
            mouseDown = false;
            string z = ZoneAt(e.Location), dz = downZone;
            downZone = null;
            Invalidate();
            if (z != null && z == dz && e.Clicks <= 1) ZoneClick(z);
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button != MouseButtons.Left) return;
            string z = ZoneAt(e.Location);
            if (IsButton(z)) return;
            if (docked) Undock();
            else if (compact || z == null) ToggleCompact();
        }

        void ZoneClick(string z)
        {
            switch (z)
            {
                case "play": Toggle(); break;
                case "reset": Reset(); break;
                case "close": HideToTray(); break;
                case "settings": OpenSettings(); break;
                case "compact": ToggleCompact(); break;
                case "dock": DockToEdge(); break;
                case "expand": Undock(); break;
                case "task": BeginEditTask(); break;
                case "taskdone": CompleteTask(); break;
                case "time": if (!running && !compact && !docked) AskMinutes(); break;
            }
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (running || editing) return;
            int step = (ModifierKeys & Keys.Shift) != 0 ? 5 : 1;
            SetMinutes((int)Math.Round(total.TotalMinutes) + (e.Delta > 0 ? step : -step), false);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (editing) return;
            switch (e.KeyCode)
            {
                case Keys.Space: Toggle(); e.Handled = true; break;
                case Keys.R: Reset(); break;
                case Keys.N: Skip(); break;
                case Keys.M: ToggleCompact(); break;
                case Keys.D: ToggleDock(); break;
                case Keys.T: BeginEditTask(); break;
                case Keys.C: CompleteTask(); break;
                case Keys.Q: OpenTasks(); break;
                case Keys.H: OpenHistory(); break;
                case Keys.Escape: HideToTray(); break;
                case Keys.Up: if (!running) SetMinutes((int)Math.Round(total.TotalMinutes) + 1, false); break;
                case Keys.Down: if (!running) SetMinutes((int)Math.Round(total.TotalMinutes) - 1, false); break;
                default:
                    if (e.KeyCode >= Keys.D1 && e.KeyCode <= Keys.D9) ApplyPreset(e.KeyCode - Keys.D1);
                    else if (e.KeyCode >= Keys.NumPad1 && e.KeyCode <= Keys.NumPad9) ApplyPreset(e.KeyCode - Keys.NumPad1);
                    break;
            }
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            // Let Space/arrows reach OnKeyDown instead of being eaten as dialog keys.
            if (!editing && (keyData == Keys.Space || keyData == Keys.Up || keyData == Keys.Down)) return false;
            return base.ProcessDialogKey(keyData);
        }
    }
}
