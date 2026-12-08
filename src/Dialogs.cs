using System;
using System.Collections.Generic;
using System.Drawing;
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

    // Settings with three tabs. Every change is previewed live on the timer;
    // the caller keeps a backup and restores it if the dialog is cancelled.
    class SettingsForm : DarkDialog
    {
        const int W = 440, SegW = 250;
        public readonly Settings Draft;
        readonly Action<Settings> preview;
        readonly Action<Color> celebratePreview;
        readonly Segmented tabs;
        readonly Panel[] pages = new Panel[3];
        readonly List<Toggle> toggles = new List<Toggle>();
        readonly List<Segmented> segs = new List<Segmented>();
        readonly List<Swatch> swatches = new List<Swatch>();
        readonly Button save;
        bool loading = true;
        int accent;

        // Timer tab
        Stepper focus, brk;
        Toggle tLaunch, tNext, tStartup, tSound, tCelebrate, tTop;
        Label previewLink;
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

        public SettingsForm(Settings draft, Action<Settings> livePreview, Action<Color> celebratePreview)
        {
            Draft = draft;
            preview = livePreview;
            this.celebratePreview = celebratePreview;
            accent = draft.Accent;
            SuspendLayout();
            Text = "Focus Timer Settings";

            tabs = new Segmented(new[] { "Timer", "Appearance", "Collapsed" }, 0) { Location = new Point(20, 16), Size = new Size(W - 40, 34) };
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
                int h = i == 0 ? BuildTimerPage() : i == 1 ? BuildLookPage() : BuildCollapsedPage();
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
            Section("TIMER", ref y);
            focus = StepRow("Focus length", "minutes per session", Draft.FocusMinutes, 1, 600, ref y);
            brk = StepRow("Break length", "minutes  ·  0 turns breaks off", Draft.BreakMinutes, 0, 120, ref y);
            y += 6;
            Section("BEHAVIOUR", ref y);
            tLaunch = ToggleRow("Start counting as soon as the app opens", Draft.AutoStartOnLaunch, ref y);
            tNext = ToggleRow("Auto-start the next session (focus ↔ break)", Draft.AutoStartNext, ref y);
            tStartup = ToggleRow("Launch when Windows starts", Settings.StartupEnabled, ref y);
            tSound = ToggleRow("Play a chime when time is up", Draft.PlaySound, ref y);
            tCelebrate = ToggleRow("Celebration animation when time is up", Draft.Celebrate, ref y);
            previewLink = Lbl("Preview", W - 20 - 38 - 64, y - 32, Pal.Accent(accent), 9f, false);
            previewLink.Cursor = Cursors.Hand;
            previewLink.Click += delegate { if (celebratePreview != null) celebratePreview(Pal.Accent(accent)); };
            tTop = ToggleRow("Float on top of every window", Draft.AlwaysOnTop, ref y);
            y += 6;
            Lbl("Shortcuts:  Space start/pause  ·  R reset  ·  N skip  ·  M mini  ·  D dock  ·  T task", 20, y, Ui.Dim, 8f, false);
            return y + 24;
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
            tShowDone = ToggleRow("Sessions done today", Draft.ShowDone, ref y);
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
            sDockSide = SegRow("Screen edge", new[] { "Right", "Left" }, Draft.DockSide, ref y);
            sDockStyle = SegRow("Style", new[] { "Tab", "Slim strip" }, Draft.DockStyle, ref y);
            tDockPlay = ToggleRow("Play / pause button on the tab", Draft.DockShowPlay, ref y);
            y += 4;
            Lbl("Tab: time, progress and controls stay visible on the edge.", 20, y, Ui.Dim, 8f, false);
            y += 20;
            Lbl("Slim strip: only a thin progress line on the edge. Hover it", 20, y, Ui.Dim, 8f, false);
            y += 18;
            Lbl("and it slides out into the full tab.", 20, y, Ui.Dim, 8f, false);
            y += 26;
            Lbl("Dock with the dock button in the timer's header, D, or the", 20, y, Ui.Dim, 8f, false);
            y += 18;
            Lbl("right-click menu. Drag the tab to move it along the edge.", 20, y, Ui.Dim, 8f, false);
            return y + 24;
        }

        // ---------------------------------------------------------- row helpers
        void Section(string title, ref int y)
        {
            Lbl(title, 18, y, Ui.Dim, 7.5f, true);
            y += 24;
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
        void PickCustom()
        {
            using (var cd = new ColorDialog { FullOpen = true, AnyColor = true, Color = Color.FromArgb(255, Color.FromArgb(Draft.CustomAccent)) })
            {
                if (cd.ShowDialog(this) != DialogResult.OK) return;
                Draft.CustomAccent = cd.Color.ToArgb() & 0xFFFFFF;
                Pal.CustomAccent = Color.FromArgb(255, cd.Color);
                swatches[Pal.CustomIndex].Color = Pal.CustomAccent;
                SetAccent(Pal.CustomIndex);
                Changed();
            }
        }

        void SetAccent(int i)
        {
            accent = i;
            Color c = Pal.Accent(i);
            for (int j = 0; j < swatches.Count; j++) { swatches[j].Selected = j == i; swatches[j].Invalidate(); }
            foreach (var t in toggles) { t.Accent = c; t.Invalidate(); }
            foreach (var s in segs) { s.Accent = c; s.Invalidate(); }
            StyleBtn(save, true, c);
            if (previewLink != null) previewLink.ForeColor = c;
        }

        void Changed()
        {
            if (loading) return;
            WriteDraft();
            if (preview != null) preview(Draft);
        }

        void WriteDraft()
        {
            Draft.FocusMinutes = focus.Value;
            Draft.BreakMinutes = brk.Value;
            Draft.AutoStartOnLaunch = tLaunch.Checked;
            Draft.AutoStartNext = tNext.Checked;
            Draft.PlaySound = tSound.Checked;
            Draft.Celebrate = tCelebrate.Checked;
            Draft.AlwaysOnTop = tTop.Checked;

            Draft.Theme = sTheme.Index;
            Draft.Accent = accent;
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
        }
    }
}
