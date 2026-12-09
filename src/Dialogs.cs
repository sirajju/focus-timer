using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

namespace FocusTimer
{
    // Dialogs always use the fixed dark chrome (Ui), whatever theme the timer uses.
    class DarkDialog : Form
    {
        // Where Lbl/Btn put new controls; the settings tabs point this at their page.
        protected Control Host;

        public DarkDialog()
        {
            AutoScaleDimensions = new SizeF(96f, 96f);
            AutoScaleMode = AutoScaleMode.Dpi;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            ShowInTaskbar = false;
            ShowIcon = false;
            TopMost = true;
            BackColor = Ui.Bg;
            ForeColor = Ui.Text;
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
            Host = this;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle);
        }

        protected Label Lbl(string text, int x, int y, Color c, float size, bool bold)
        {
            var l = new Label { Text = text, AutoSize = true, Location = new Point(x, y), ForeColor = c, BackColor = Ui.Bg };
            if (size != 9f || bold) l.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            Host.Controls.Add(l);
            return l;
        }

        protected Button Btn(string text, bool primary, Color accent, int x, int y, int w)
        {
            var b = new Button
            {
                Text = text,
                FlatStyle = FlatStyle.Flat,
                Location = new Point(x, y),
                Size = new Size(w, 32),
                Cursor = Cursors.Hand,
                UseVisualStyleBackColor = false,
            };
            b.FlatAppearance.BorderSize = 0;
            StyleBtn(b, primary, accent);
            Host.Controls.Add(b);
            return b;
        }

        protected static void StyleBtn(Button b, bool primary, Color accent)
        {
            b.BackColor = primary ? accent : Ui.Surface;
            b.ForeColor = primary ? Pal.On(accent) : Ui.Text;
            b.FlatAppearance.MouseOverBackColor = primary ? Pal.Mix(accent, Color.White, 0.12f) : Ui.SurfaceHover;
            b.FlatAppearance.MouseDownBackColor = primary ? Pal.Mix(accent, Color.Black, 0.12f) : Ui.Border;
            b.FlatAppearance.BorderColor = b.BackColor; // hide the default-button outline
            if (primary) b.Font = new Font("Segoe UI Semibold", 9f);
        }
    }

    class MinutesDialog : DarkDialog
    {
        readonly Stepper st;
        public int Value { get { return st.Value; } }

        public MinutesDialog(string title, int value, int max, Color accent)
        {
            SuspendLayout();
            Text = title;
            Lbl("Minutes", 20, 25, Ui.Text, 9f, false);
            st = new Stepper(value, 1, max) { Location = new Point(124, 18) };
            Controls.Add(st);
            Lbl("Tip: scroll over the timer to nudge it", 20, 62, Ui.Dim, 8f, false);
            var cancel = Btn("Cancel", false, accent, 20, 92, 106);
            var ok = Btn("Set", true, accent, 134, 92, 106);
            ok.DialogResult = DialogResult.OK;
            cancel.DialogResult = DialogResult.Cancel;
            AcceptButton = ok;
            CancelButton = cancel;
            ClientSize = new Size(260, 142);
            ResumeLayout(false);
            PerformLayout();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            st.FocusBox();
        }
    }

    // Settings in five tabs. Every change is previewed live on the timer;
    // the caller keeps a backup and restores it if the dialog is cancelled.
    class SettingsForm : DarkDialog
    {
        const int W = 470, SegW = 250;
        public readonly Settings Draft;
        readonly Action<Settings> preview;
        readonly Action<Color> celebratePreview;
        readonly Action checkNow, install;
        readonly Segmented tabs;
        readonly Panel[] pages = new Panel[6];
        readonly List<Toggle> toggles = new List<Toggle>();
        readonly List<Segmented> segs = new List<Segmented>();
        readonly List<Swatch> swatches = new List<Swatch>();
        readonly List<Swatch> breakSwatches = new List<Swatch>();   // [0] mint, then accents, then custom
        int breakColor;
        readonly List<Label> links = new List<Label>();
        readonly Button save;
        bool loading = true;
        int accent;

        // Timer tab
        Stepper focus, brk, longBrk, longEvery;
        TextBox presets;
        Toggle tLaunch, tNext, tStartup, tTop;
        // Alerts tab
        Toggle tSound, tHeadsUp, tCelebrate;
        Segmented sNudge;
        SoundSlot focusSound, breakSound, headsUpSound;
        // Focus tab
        SoundSlot ambientSound;
        TrackBar ambVol;
        Label ambVolLbl;
        Toggle tNotes, tWeekly;
        Segmented sHotkey, sAway, sGuard;
        TextBox guardList;
        readonly Timer ambTest = new Timer { Interval = 6000 };

        // One sound picker: built-in choices plus a custom .wav.
        sealed class SoundSlot
        {
            public Segmented Seg;
            public Label FileLbl;
            public string FilePath;
            public int Custom;
            public Func<int, string, string> Resolve;
            public string Filter = "Sounds (*.wav)|*.wav", BuiltIn = "Built-in Windows sound";
            public Action<string> Test;
        }
        static readonly int[] NudgeValues = { 0, 5, 10, 20 };
        static readonly int[] AwayValues = { 0, 2, 5, 10 };
        // Appearance tab
        Segmented sTheme, sScale, sFont, sProgress, sCorners;
        // Stored progress values (0 bar, 1 ring, 2 hidden, 3 wave) vs. the order shown in the picker.
        static readonly int[] ProgressToShown = { 0, 2, 3, 1 }, ShownToProgress = { 0, 3, 1, 2 };
        TrackBar opacity;
        Label opVal;
        Toggle tShowTask, tShowReset, tShowDone, tShowSeconds, tDim;
        // Collapsed tab
        Toggle tMiniTask, tDockPlay;
        Segmented sDockSide, sDockStyle;
        // About tab
        Toggle tUpdates;

        public SettingsForm(Settings draft, Action<Settings> livePreview, Action<Color> celebratePreview,
                            Action checkNow = null, Action install = null)
        {
            Draft = draft;
            preview = livePreview;
            this.celebratePreview = celebratePreview;
            this.checkNow = checkNow;
            this.install = install;
            accent = draft.Accent;
            breakColor = draft.BreakColor;
            bgColor = draft.BgColor;
            ambTest.Tick += delegate { ambTest.Stop(); Ambient.Set(null, 0); if (preview != null) preview(Draft); };
            SuspendLayout();
            Text = "Focus Timer Settings";

            tabs = new Segmented(new[] { "Timer", "Focus", "Alerts", "Appearance", "Collapsed", "About" }, 0) { Location = new Point(20, 16), Size = new Size(W - 40, 34) };
            tabs.Changed += delegate { for (int i = 0; i < pages.Length; i++) pages[i].Visible = i == tabs.Index; };
            Controls.Add(tabs);
            segs.Add(tabs);

            const int top = 62;
            int pageH = 0;
            for (int i = 0; i < pages.Length; i++)
            {
                pages[i] = new Panel { Location = new Point(0, top), BackColor = Ui.Bg, Visible = i == 0 };
                Controls.Add(pages[i]);
                Host = pages[i];
                int h = i == 0 ? BuildTimerPage() : i == 1 ? BuildFocusPage() : i == 2 ? BuildAlertsPage() : i == 3 ? BuildLookPage() : i == 4 ? BuildCollapsedPage() : BuildAboutPage();
                pageH = Math.Max(pageH, h);
            }
            foreach (var p in pages) p.Size = new Size(W, pageH);
            Host = this;

            int y = top + pageH + 4;
            Controls.Add(new Panel { Location = new Point(0, y), Size = new Size(W, 1), BackColor = Ui.Border });
            y += 16;
            Lbl("Changes preview live. Cancel undoes them.", 20, y + 8, Ui.Dim, 8f, false);
            var cancel = Btn("Cancel", false, Pal.Accent(accent), W - 20 - 84 - 8 - 84, y, 84);
            save = Btn("Save", true, Pal.Accent(accent), W - 20 - 84, y, 84);
            cancel.DialogResult = DialogResult.Cancel;
            save.Click += delegate { WriteDraft(); if (tStartup.Checked != Settings.StartupEnabled) Settings.SetStartup(tStartup.Checked); DialogResult = DialogResult.OK; };
            CancelButton = cancel;
            AcceptButton = save;
            y += 32 + 18;

            ClientSize = new Size(W, y);
            ResumeLayout(false);
            PerformLayout();
            SetAccent(accent);
            loading = false;
        }

        // ---------------------------------------------------------- pages
        int BuildTimerPage()
        {
            int y = 4;
            Section("LENGTHS", ref y);
            focus = StepRow("Focus length", "minutes per session", Draft.FocusMinutes, 1, 600, ref y);
            brk = StepRow("Break length", "minutes  ·  0 turns short breaks off", Draft.BreakMinutes, 0, 120, ref y);
            longBrk = StepRow("Long break length", "minutes", Draft.LongBreakMinutes, 1, 120, ref y);
            longEvery = StepRow("Long break every", "focus sessions  ·  0 turns long breaks off", Draft.LongBreakEvery, 0, 12, ref y);
            y += 2;
            Section("PRESETS", ref y);
            presets = TextRow("Presets", "focus/break minutes  ·  keys 1-9", Draft.Presets, ref y);
            y += 2;
            Section("BEHAVIOUR", ref y);
            tLaunch = ToggleRow("Start counting as soon as the app opens", Draft.AutoStartOnLaunch, ref y);
            tNext = ToggleRow("Auto-start the next session (focus ↔ break)", Draft.AutoStartNext, ref y);
            tStartup = ToggleRow("Launch when Windows starts", Settings.StartupEnabled, ref y);
            tTop = ToggleRow("Float on top of every window", Draft.AlwaysOnTop, ref y);
            y += 4;
            Lbl("Keys:  Space start/pause  ·  R reset  ·  N skip  ·  M mini  ·  D dock  ·  T task", 20, y, Ui.Dim, 8f, false);
            y += 18;
            Lbl("C task done  ·  Q task queue  ·  H history  ·  1-9 presets  ·  ↑/↓ ±1 minute", 20, y, Ui.Dim, 8f, false);
            return y + 24;
        }

        int BuildAlertsPage()
        {
            int y = 4;
            Section("WHEN TIME IS UP", ref y);
            tSound = ToggleRow("Play a sound", Draft.PlaySound, ref y);
            focusSound = SoundRow("Focus done", Sounds.Names, Sounds.CustomIndex, Draft.SoundChoice, Draft.SoundFile, Sounds.PathFor, ref y);
            breakSound = SoundRow("Break over", Sounds.Names, Sounds.CustomIndex, Draft.BreakSoundChoice, Draft.BreakSoundFile, Sounds.PathFor, ref y);
            tHeadsUp = ToggleRow("Heads-up sound 1 minute before focus ends", Draft.HeadsUp, ref y);
            headsUpSound = SoundRow("Heads-up", Sounds.HeadsUpNames, Sounds.HeadsUpCustom, Draft.HeadsUpChoice, Draft.HeadsUpFile, Sounds.HeadsUpPath, ref y);
            tCelebrate = ToggleRow("Celebration animation", Draft.Celebrate, ref y);
            Link("Preview", W - 20 - 38 - 64, y - 32, () => { if (celebratePreview != null) celebratePreview(Pal.Accent(accent)); });
            y += 6;

            Section("AFTER EACH SESSION", ref y);
            tNotes = ToggleRow("Ask what I got done (saved in History)", Draft.AskNotes, ref y);
            tWeekly = ToggleRow("Weekly summary on Mondays", Draft.WeeklySummary, ref y);
            y += 4;

            Section("GENTLE NUDGES", ref y);
            int ni = Array.IndexOf(NudgeValues, Draft.NudgeMinutes);
            sNudge = SegRow("When idle for", new[] { "Off", "5 min", "10 min", "20 min" }, ni < 0 ? 0 : ni, ref y);
            Lbl("If the timer sits idle that long while you're at the PC, the play", 20, y - 2, Ui.Dim, 8f, false);
            Lbl("button pulses softly for a few seconds. Nothing pops up.", 20, y + 16, Ui.Dim, 8f, false);
            return y + 44;
        }

        int BuildFocusPage()
        {
            int y = 4;
            Section("AMBIENT SOUND WHILE YOU FOCUS", ref y);
            ambientSound = SoundRow("Sound", Ambient.Names, Ambient.CustomIndex, Draft.Ambient, Draft.AmbientFile, Ambient.PathFor, ref y,
                "Audio (*.wav;*.mp3)|*.wav;*.mp3", "Brown, pink and white noise loop softly", TestAmbient);
            Lbl("Volume", 20, y + 6, Ui.Text, 9f, false);
            ambVol = new TrackBar
            {
                Minimum = 0, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false,
                Location = new Point(W - 20 - SegW, y), Size = new Size(SegW - 46, 30), Value = Draft.AmbientVolume,
                BackColor = Ui.Bg, SmallChange = 5, LargeChange = 10,
            };
            ambVolLbl = Lbl(Draft.AmbientVolume + "%", W - 20 - 40, y + 6, Ui.Muted, 9f, false);
            ambVol.ValueChanged += delegate { ambVolLbl.Text = ambVol.Value + "%"; Changed(); };
            Host.Controls.Add(ambVol);
            y += 40;
            Lbl("Plays only while a focus session is counting.", 20, y - 6, Ui.Dim, 8f, false);
            y += 20;

            Section("WHEN YOU STEP AWAY", ref y);
            int ai = Array.IndexOf(AwayValues, Draft.AwayMinutes);
            sAway = SegRow("Pause focus after", new[] { "Off", "2 min", "5 min", "10 min" }, ai < 0 ? 2 : ai, ref y);
            Lbl("No mouse or keyboard for that long: focus pauses and the time", 20, y - 4, Ui.Dim, 8f, false);
            Lbl("away isn't counted. When you're back you can count it anyway.", 20, y + 14, Ui.Dim, 8f, false);
            y += 42;

            Section("DISTRACTION GUARD", ref y);
            sGuard = SegRow("During focus", Guard.Modes, Draft.GuardMode, ref y);
            Lbl("Apps and sites", 20, y + 6, Ui.Text, 9f, false);
            var gh = new Panel { Location = new Point(W - 20 - SegW - 60, y), Size = new Size(SegW + 60, 30), BackColor = Ui.Surface };
            guardList = new TextBox
            {
                BorderStyle = BorderStyle.None, BackColor = Ui.Surface, ForeColor = Ui.Text,
                Location = new Point(10, 7), Width = SegW + 40, Text = Draft.GuardList ?? "", MaxLength = 400,
            };
            guardList.TextChanged += delegate { Changed(); };
            gh.Controls.Add(guardList);
            Host.Controls.Add(gh);
            y += 40;
            Lbl("Comma-separated. Matches window titles (so browser tabs too)", 20, y - 4, Ui.Dim, 8f, false);
            Lbl("and app names like discord or steam.", 20, y + 14, Ui.Dim, 8f, false);
            y += 42;

            Section("GLOBAL HOTKEY", ref y);
            sHotkey = SegRow("Works in any app", Hotkeys.Names, Draft.Hotkey, ref y);
            Lbl("+ Space  start / pause      + N  skip to the next session", 20, y - 4, Ui.Dim, 8f, false);
            return y + 22;
        }

        // Plays the ambient sound for a few seconds, then hands control back to the timer.
        void TestAmbient(string path)
        {
            if (path == null) return;
            Ambient.Set(path, ambVol != null ? ambVol.Value : Draft.AmbientVolume);
            ambTest.Stop();
            ambTest.Start();
        }

        int BuildLookPage()
        {
            int y = 4;
            Section("COLOURS", ref y);
            sTheme = SegRow("Theme", Pal.ThemeNames, Draft.Theme, ref y);

            Lbl("Accent", 20, y + 5, Ui.Text, 9f, false);
            int count = Pal.Accents.Length + 1, step = 27, size = 22;
            int sx = W - 20 - (count * step - (step - size));
            for (int i = 0; i < count; i++)
            {
                int idx = i;
                bool custom = i == Pal.CustomIndex;
                var sw = new Swatch(custom ? Color.FromArgb(255, Color.FromArgb(Draft.CustomAccent)) : Pal.Accents[i])
                {
                    Location = new Point(sx + i * step, y + 2),
                    Size = new Size(size, size),
                    Plus = custom,
                };
                sw.Click += delegate { if (custom) PickCustom(); else { SetAccent(idx); Changed(); } };
                swatches.Add(sw);
                Host.Controls.Add(sw);
            }
            y += 38;

            // Break colour: mint (default), any accent, or the custom colour.
            Lbl("Break", 20, y + 5, Ui.Text, 9f, false);
            int bcount = count + 1;
            int bx = W - 20 - (bcount * step - (step - size));
            for (int i = 0; i < bcount; i++)
            {
                int val = i - 1;   // -1 mint
                var sw = new Swatch(val < 0 ? Pal.Break : val == Pal.CustomIndex ? Color.FromArgb(255, Color.FromArgb(Draft.CustomAccent)) : Pal.Accents[val])
                {
                    Location = new Point(bx + i * step, y + 2),
                    Size = new Size(size, size),
                };
                sw.Click += delegate { SetBreakColor(val); Changed(); };
                breakSwatches.Add(sw);
                Host.Controls.Add(sw);
            }
            SetBreakColor(breakColor);
            y += 38;

            // Background: the theme's own, a few curated ones, or any colour (+).
            Lbl("Background", 20, y + 5, Ui.Text, 9f, false);
            int gcount = Pal.BgPresets.Length + 2;
            int gx = W - 20 - (gcount * step - (step - size));
            for (int i = 0; i < gcount; i++)
            {
                int gi = i;
                bool themeSw = i == 0, customSw = i == gcount - 1;
                var sw = new Swatch(themeSw ? Color.FromArgb(255, Color.FromArgb(Pal.ThemeBgs[Draft.Theme]))
                                   : customSw ? CustomBgSwatchColor() : Color.FromArgb(255, Color.FromArgb(Pal.BgPresets[i - 1])))
                {
                    Location = new Point(gx + i * step, y + 2),
                    Size = new Size(size, size),
                    Plus = customSw,
                    Outline = true,
                };
                sw.Click += delegate
                {
                    if (customSw) { PickBackground(); return; }
                    SetBg(themeSw ? -1 : Pal.BgPresets[gi - 1]);
                    Changed();
                };
                bgSwatches.Add(sw);
                Host.Controls.Add(sw);
            }
            sTheme.Changed += delegate { bgSwatches[0].Color = Color.FromArgb(255, Color.FromArgb(Pal.ThemeBgs[sTheme.Index])); };
            SetBg(bgColor);
            y += 38;

            y += 4;
            Section("TIMER FACE", ref y);
            sScale = SegRow("Size", new[] { "Small", "Normal", "Large" }, Draft.UiScale, ref y);
            sFont = SegRow("Clock font", new[] { "Thin", "Classic", "Bold", "Mono" }, Draft.TimeFont, ref y);
            sProgress = SegRow("Progress", new[] { "Bar", "Wave", "Ring", "Hidden" }, ProgressToShown[Draft.Progress], ref y);
            sCorners = SegRow("Corners", new[] { "Round", "Soft", "Square" }, Draft.Corners, ref y);

            Lbl("Opacity", 20, y + 6, Ui.Text, 9f, false);
            opacity = new TrackBar
            {
                Minimum = 40, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false,
                Location = new Point(W - 20 - SegW, y), Size = new Size(SegW - 46, 30), Value = Draft.Opacity,
                BackColor = Ui.Bg, SmallChange = 1, LargeChange = 10,
            };
            opVal = Lbl(Draft.Opacity + "%", W - 20 - 40, y + 6, Ui.Muted, 9f, false);
            opacity.ValueChanged += delegate { opVal.Text = opacity.Value + "%"; Changed(); };
            Host.Controls.Add(opacity);
            y += 40;

            y += 4;
            Section("SHOW", ref y);
            tShowTask = ToggleRow("Task line", Draft.ShowTask, ref y);
            tShowReset = ToggleRow("Reset button", Draft.ShowReset, ref y);
            tShowDone = ToggleRow("Sessions done today and your streak", Draft.ShowDone, ref y);
            tShowSeconds = ToggleRow("Seconds (off shows whole minutes: calmer)", Draft.ShowSeconds, ref y);
            tDim = ToggleRow("Fade the timer when the mouse is away", Draft.DimIdle, ref y);
            return y;
        }

        int BuildCollapsedPage()
        {
            int y = 4;
            Section("MINI PILL", ref y);
            tMiniTask = ToggleRow("Show your task next to the time", Draft.MiniShowTask, ref y);
            y += 6;
            Section("EDGE DOCK", ref y);
            sDockSide = SegRow("Screen edge", new[] { "Right", "Left", "Top" }, Draft.DockSide, ref y);
            sDockStyle = SegRow("Style", new[] { "Tab", "Slim strip" }, Draft.DockStyle, ref y);
            tDockPlay = ToggleRow("Play / pause button on the tab", Draft.DockShowPlay, ref y);
            y += 4;
            Lbl("Tab: time, progress and controls stay visible on the edge.", 20, y, Ui.Dim, 8f, false);
            y += 20;
            Lbl("Slim strip: only a thin progress line on the edge. Hover it", 20, y, Ui.Dim, 8f, false);
            y += 18;
            Lbl("and it slides out into the full tab.", 20, y, Ui.Dim, 8f, false);
            y += 26;
            Lbl("Top: a pill at the top of the screen, like an island. Hover it", 20, y, Ui.Dim, 8f, false);
            y += 18;
            Lbl("and it opens to show your task. (Style applies to the side edges.)", 20, y, Ui.Dim, 8f, false);
            y += 26;
            Lbl("Dock with the dock button in the timer's header, D, or the", 20, y, Ui.Dim, 8f, false);
            y += 18;
            Lbl("right-click menu. Drag it to move it along the edge.", 20, y, Ui.Dim, 8f, false);
            return y + 24;
        }

        int BuildAboutPage()
        {
            int y = 4;
            Lbl("Focus Timer", 20, y, Ui.Text, 13f, true);
            y += 30;
            bool installed = Installer.IsInstalledCopy;
            Lbl(Updater.CurrentText + "  ·  " + (installed ? "installed for this Windows account" : "portable copy (not installed)"), 20, y, Ui.Muted, 9f, false);
            y += 30;
            if (!installed && install != null)
            {
                var b = Btn("Install for this account...", false, Pal.Accent(accent), 20, y, 190);
                b.Click += delegate { install(); };
                Lbl("Start menu entry + uninstall in Settings > Apps", 220, y + 8, Ui.Dim, 8f, false);
                y += 46;
            }
            y += 4;
            Section("UPDATES", ref y);
            tUpdates = ToggleRow("Install updates automatically", Draft.CheckUpdates, ref y);
            Lbl("Checks github.com every few hours and installs new versions when", 20, y - 4, Ui.Dim, 8f, false);
            Lbl("the timer is idle. Nothing about you or your tasks is sent.", 20, y + 12, Ui.Dim, 8f, false);
            y += 38;
            var check = Btn("Check now", false, Pal.Accent(accent), 20, y, 110);
            check.Click += delegate { if (checkNow != null) checkNow(); };
            y += 46;
            Section("LINKS", ref y);
            Link("Project page", 20, y, () => Open(Updater.ProjectUrl));
            Link("Release notes", 130, y, () => Open(Updater.ProjectUrl + "/releases"));
            Link("Privacy & code signing", 240, y, () => Open(Updater.ProjectUrl + "/blob/main/CODE_SIGNING_POLICY.md"));
            y += 26;
            Link("Open data folder", 20, y, () => Open(Settings.Dir));
            Lbl("settings, task queue and history live there", 130, y, Ui.Dim, 8f, false);
            return y + 30;
        }

        static void Open(string target)
        {
            try { System.Diagnostics.Process.Start(target); } catch { }
        }

        // ---------------------------------------------------------- row helpers
        void Section(string title, ref int y)
        {
            Lbl(title, 18, y, Ui.Dim, 7.5f, true);
            y += 24;
        }

        Label Link(string text, int x, int y, Action click)
        {
            var l = Lbl(text, x, y, Pal.Accent(accent), 9f, false);
            l.UseMnemonic = false;
            l.Cursor = Cursors.Hand;
            l.Click += delegate { click(); };
            links.Add(l);
            return l;
        }

        Stepper StepRow(string title, string hint, int value, int min, int max, ref int y)
        {
            Lbl(title, 20, y, Ui.Text, 9.5f, false);
            Lbl(hint, 20, y + 20, Ui.Dim, 8f, false);
            var st = new Stepper(value, min, max) { Location = new Point(W - 20 - 120, y + 2) };
            Host.Controls.Add(st);
            y += 48;
            return st;
        }

        TextBox TextRow(string title, string hint, string value, ref int y)
        {
            Lbl(title, 20, y, Ui.Text, 9.5f, false);
            Lbl(hint, 20, y + 20, Ui.Dim, 8f, false);
            var host = new Panel { Location = new Point(W - 20 - 180, y + 2), Size = new Size(180, 30), BackColor = Ui.Surface };
            var tb = new TextBox
            {
                BorderStyle = BorderStyle.None, BackColor = Ui.Surface, ForeColor = Ui.Text,
                Location = new Point(10, 7), Width = 160, Text = value, MaxLength = 80,
            };
            tb.TextChanged += delegate { Changed(); };
            host.Controls.Add(tb);
            Host.Controls.Add(host);
            y += 48;
            return tb;
        }

        Toggle ToggleRow(string title, bool on, ref int y)
        {
            var tg = new Toggle { Location = new Point(W - 20 - 38, y + 1), Checked = on };
            tg.Changed += delegate { Changed(); };
            var l = Lbl(title, 20, y, Ui.Text, 9f, false);
            l.Cursor = Cursors.Hand;
            l.Click += delegate { tg.Flip(); };
            Host.Controls.Add(tg);
            toggles.Add(tg);
            y += 32;
            return tg;
        }

        Segmented SegRow(string title, string[] items, int index, ref int y)
        {
            Lbl(title, 20, y + 6, Ui.Text, 9f, false);
            var s = new Segmented(items, index) { Location = new Point(W - 20 - SegW, y), Size = new Size(SegW, 30) };
            s.Changed += delegate { Changed(); };
            Host.Controls.Add(s);
            segs.Add(s);
            y += 40;
            return s;
        }

        // ---------------------------------------------------------- behaviour
        SoundSlot SoundRow(string title, string[] names, int custom, int choice, string file, Func<int, string, string> resolve, ref int y,
                           string filter = null, string builtIn = null, Action<string> testAction = null)
        {
            var s = new SoundSlot { FilePath = file ?? "", Custom = custom, Resolve = resolve, Test = testAction };
            if (filter != null) s.Filter = filter;
            if (builtIn != null) s.BuiltIn = builtIn;
            s.Seg = SegRow(title, names, choice, ref y);
            y -= 4;
            s.Seg.Changed += delegate { if (!loading && s.Seg.Index == s.Custom && !File.Exists(s.FilePath)) PickSound(s); UpdateSoundFile(s); };
            s.FileLbl = Lbl("", 20, y + 7, Ui.Dim, 8f, false);
            s.FileLbl.AutoSize = false;
            s.FileLbl.Size = new Size(W - 40 - 200, 18);
            s.FileLbl.AutoEllipsis = true;
            s.FileLbl.UseMnemonic = false;
            var choose = Btn(s.Filter.Contains("mp3") ? "Choose file..." : "Choose .wav...", false, Pal.Accent(accent), W - 20 - 76 - 8 - 112, y, 112);
            choose.Click += delegate { PickSound(s); };
            var test = Btn("Test", false, Pal.Accent(accent), W - 20 - 76, y, 76);
            test.Click += delegate { if (s.Test != null) s.Test(s.Resolve(s.Seg.Index, s.FilePath)); else Sounds.Play(s.Resolve(s.Seg.Index, s.FilePath)); };
            UpdateSoundFile(s);
            y += 44;
            return s;
        }

        void PickSound(SoundSlot s)
        {
            using (var fd = new OpenFileDialog { Filter = s.Filter, Title = "Choose a sound" })
            {
                try { if (!string.IsNullOrEmpty(s.FilePath)) fd.InitialDirectory = Path.GetDirectoryName(s.FilePath); } catch { }
                if (fd.ShowDialog(this) == DialogResult.OK)
                {
                    s.FilePath = fd.FileName;
                    if (s.Seg.Index != s.Custom) s.Seg.Index = s.Custom;
                }
                else if (!File.Exists(s.FilePath) && s.Seg.Index == s.Custom) s.Seg.Index = 0;
            }
            UpdateSoundFile(s);
            Changed();
        }

        static void UpdateSoundFile(SoundSlot s)
        {
            if (s.FileLbl == null) return;
            s.FileLbl.Text = s.Seg.Index == s.Custom && !string.IsNullOrEmpty(s.FilePath)
                ? Path.GetFileName(s.FilePath) : s.BuiltIn;
        }

        void PickCustom()
        {
            using (var cd = new ColorDialog { FullOpen = true, AnyColor = true, Color = Color.FromArgb(255, Color.FromArgb(Draft.CustomAccent)) })
            {
                if (cd.ShowDialog(this) != DialogResult.OK) return;
                Draft.CustomAccent = cd.Color.ToArgb() & 0xFFFFFF;
                Pal.CustomAccent = Color.FromArgb(255, cd.Color);
                swatches[Pal.CustomIndex].Color = Pal.CustomAccent;
                breakSwatches[Pal.CustomIndex + 1].Color = Pal.CustomAccent;
                SetAccent(Pal.CustomIndex);
                Changed();
            }
        }

        readonly List<Swatch> bgSwatches = new List<Swatch>();
        int bgColor;

        Color CustomBgSwatchColor()
        {
            return bgColor >= 0 && Array.IndexOf(Pal.BgPresets, bgColor) < 0 ? Color.FromArgb(255, Color.FromArgb(bgColor)) : Color.FromArgb(60, 60, 72);
        }

        void SetBg(int rgb)
        {
            bgColor = rgb;
            int pi = Array.IndexOf(Pal.BgPresets, rgb);
            int sel = rgb < 0 ? 0 : pi >= 0 ? pi + 1 : bgSwatches.Count - 1;
            for (int j = 0; j < bgSwatches.Count; j++) { bgSwatches[j].Selected = j == sel; bgSwatches[j].Invalidate(); }
        }

        void PickBackground()
        {
            int start = bgColor >= 0 ? bgColor : Pal.ThemeBgs[sTheme.Index];
            using (var cd = new ColorDialog { FullOpen = true, AnyColor = true, Color = Color.FromArgb(255, Color.FromArgb(start)) })
            {
                if (cd.ShowDialog(this) != DialogResult.OK) return;
                int rgb = cd.Color.ToArgb() & 0xFFFFFF;
                bgSwatches[bgSwatches.Count - 1].Color = Color.FromArgb(255, cd.Color);
                SetBg(rgb);
                Changed();
            }
        }

        void SetBreakColor(int v)
        {
            breakColor = v;
            for (int j = 0; j < breakSwatches.Count; j++) { breakSwatches[j].Selected = j == v + 1; breakSwatches[j].Invalidate(); }
        }

        void SetAccent(int i)
        {
            accent = i;
            Color c = Pal.Accent(i);
            for (int j = 0; j < swatches.Count; j++) { swatches[j].Selected = j == i; swatches[j].Invalidate(); }
            foreach (var t in toggles) { t.Accent = c; t.Invalidate(); }
            foreach (var s in segs) { s.Accent = c; s.Invalidate(); }
            foreach (var l in links) l.ForeColor = c;
            StyleBtn(save, true, c);
        }

        void Changed()
        {
            if (loading) return;
            WriteDraft();
            var had = ActiveControl;
            if (preview != null) preview(Draft);
            if (Visible && !ContainsFocus) // the preview must never pull focus out of what you're typing in
            {
                Activate();
                if (had != null && had.CanFocus) had.Focus();
            }
        }

        void WriteDraft()
        {
            Draft.FocusMinutes = focus.Value;
            Draft.BreakMinutes = brk.Value;
            Draft.LongBreakMinutes = longBrk.Value;
            Draft.LongBreakEvery = longEvery.Value;
            Draft.Presets = Preset.Format(Preset.Parse(presets.Text, brk.Value));
            Draft.AutoStartOnLaunch = tLaunch.Checked;
            Draft.AutoStartNext = tNext.Checked;
            Draft.AlwaysOnTop = tTop.Checked;

            Draft.PlaySound = tSound.Checked;
            Draft.SoundChoice = focusSound.Seg.Index;
            Draft.SoundFile = focusSound.FilePath ?? "";
            Draft.BreakSoundChoice = breakSound.Seg.Index;
            Draft.BreakSoundFile = breakSound.FilePath ?? "";
            Draft.HeadsUpChoice = headsUpSound.Seg.Index;
            Draft.HeadsUpFile = headsUpSound.FilePath ?? "";
            Draft.Ambient = ambientSound.Seg.Index;
            Draft.AmbientFile = ambientSound.FilePath ?? "";
            Draft.AmbientVolume = ambVol.Value;
            Draft.AskNotes = tNotes.Checked;
            Draft.WeeklySummary = tWeekly.Checked;
            Draft.Hotkey = sHotkey.Index;
            Draft.AwayMinutes = AwayValues[sAway.Index];
            Draft.GuardMode = sGuard.Index;
            Draft.GuardList = string.Join(", ", Guard.Terms(guardList.Text).ToArray());
            Draft.HeadsUp = tHeadsUp.Checked;
            Draft.Celebrate = tCelebrate.Checked;
            Draft.NudgeMinutes = NudgeValues[sNudge.Index];

            Draft.Theme = sTheme.Index;
            Draft.Accent = accent;
            Draft.BreakColor = breakColor;
            Draft.BgColor = bgColor;
            Draft.UiScale = sScale.Index;
            Draft.TimeFont = sFont.Index;
            Draft.Progress = ShownToProgress[sProgress.Index];
            Draft.Corners = sCorners.Index;
            Draft.Opacity = opacity.Value;
            Draft.ShowTask = tShowTask.Checked;
            Draft.ShowReset = tShowReset.Checked;
            Draft.ShowDone = tShowDone.Checked;
            Draft.ShowSeconds = tShowSeconds.Checked;
            Draft.DimIdle = tDim.Checked;

            Draft.MiniShowTask = tMiniTask.Checked;
            Draft.DockSide = sDockSide.Index;
            Draft.DockStyle = sDockStyle.Index;
            Draft.DockShowPlay = tDockPlay.Checked;

            Draft.CheckUpdates = tUpdates.Checked;
        }
    }
}
