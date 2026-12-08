using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;

namespace FocusTimer
{
    // ------------------------------------------------------------------ global hotkey
    // Modifier + Space starts/pauses, modifier + N skips, from any app.
    static class Hotkeys
    {
        public static readonly string[] Names = { "Off", "Alt+Shift", "Ctrl+Alt", "Ctrl+Shift" };

        public static uint Mods(int i)
        {
            switch (i)
            {
                case 1: return 0x1 | 0x4;   // MOD_ALT | MOD_SHIFT (rarely taken, unlike Ctrl+Alt+N)
                case 2: return 0x2 | 0x1;   // MOD_CONTROL | MOD_ALT
                case 3: return 0x2 | 0x4;   // MOD_CONTROL | MOD_SHIFT
                default: return 0;
            }
        }
    }

    // ------------------------------------------------------------------ ambient sound
    // A looping background sound while you focus. Played through MCI, so it runs alongside
    // the alert sounds (PlaySound) instead of cutting them off, and also plays .mp3 files.
    static class Ambient
    {
        public static readonly string[] Names = { "Off", "Brown", "Pink", "White", "Custom" };
        public const int CustomIndex = 4;
        const string Alias = "focustimer_ambient";

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        static extern int mciSendString(string command, StringBuilder ret, int retLen, IntPtr callback);

        static string openPath;
        static bool playing;
        static int volume = -1;

        static string Dir { get { return Path.Combine(Settings.Dir, "ambient"); } }

        // The file for a choice: a generated noise loop (made on first use) or your own file.
        // Null for "Off" or a custom file that's missing.
        public static string PathFor(int choice, string custom)
        {
            if (choice == CustomIndex) return !string.IsNullOrEmpty(custom) && File.Exists(custom) ? custom : null;
            if (choice < 1 || choice > 3) return null;
            string p = Path.Combine(Dir, Names[choice].ToLowerInvariant() + "-noise.wav");
            try
            {
                if (!File.Exists(p)) { Directory.CreateDirectory(Dir); WriteNoise(p, choice); }
                return p;
            }
            catch { return null; }
        }

        static int Mci(string cmd) { try { return mciSendString(cmd, null, 0, IntPtr.Zero); } catch { return -1; } }

        // Plays path on a loop at volume (0-100); null pauses. Cheap to call repeatedly.
        public static void Set(string path, int vol)
        {
            if (path == null)
            {
                if (playing) { Mci("pause " + Alias); playing = false; }
                return;
            }
            if (!string.Equals(path, openPath, StringComparison.OrdinalIgnoreCase))
            {
                Close();
                if (Mci("open \"" + path + "\" type mpegvideo alias " + Alias) != 0) return;
                openPath = path;
                volume = -1;
            }
            vol = Math.Max(0, Math.Min(100, vol));
            if (vol != volume) { Mci("setaudio " + Alias + " volume to " + (vol * 10)); volume = vol; }
            if (!playing) { Mci("play " + Alias + " repeat"); playing = true; }
        }

        public static bool Playing { get { return playing; } }
        public static string OpenPath { get { return openPath; } }

        public static void Close()
        {
            if (openPath != null) Mci("close " + Alias);
            openPath = null;
            playing = false;
        }

        // 20 seconds of noise whose end is cross-faded into its start, so it loops without a click.
        // kind: 1 brown (deep, like steady rain), 2 pink (softer, like a waterfall), 3 white (hiss).
        public static void WriteNoise(string path, int kind)
        {
            const int rate = 22050, n = rate * 20, fade = rate;
            var buf = new double[n + fade];
            var rnd = new Random(7919 + kind);
            double last = 0, b0 = 0, b1 = 0, b2 = 0, b3 = 0, b4 = 0, b5 = 0, b6 = 0;
            for (int i = 0; i < buf.Length; i++)
            {
                double w = rnd.NextDouble() * 2 - 1, v;
                if (kind == 1) { last = (last + 0.02 * w) / 1.02; v = last; }
                else if (kind == 2)
                {
                    b0 = 0.99886 * b0 + w * 0.0555179; b1 = 0.99332 * b1 + w * 0.0750759;
                    b2 = 0.96900 * b2 + w * 0.1538520; b3 = 0.86650 * b3 + w * 0.3104856;
                    b4 = 0.55000 * b4 + w * 0.5329522; b5 = -0.7616 * b5 - w * 0.0168980;
                    v = b0 + b1 + b2 + b3 + b4 + b5 + b6 + w * 0.5362;
                    b6 = w * 0.115926;
                }
                else v = w;
                buf[i] = v;
            }
            for (int j = 0; j < fade; j++)
            {
                double t = j / (double)fade;
                buf[j] = buf[j] * t + buf[n + j] * (1 - t);
            }
            double sum = 0;
            for (int i = 0; i < n; i++) sum += buf[i] * buf[i];
            double gain = 0.12 / Math.Max(1e-9, Math.Sqrt(sum / n)); // calm level, lots of headroom
            using (var f = new FileStream(path + ".tmp", FileMode.Create))
            using (var wr = new BinaryWriter(f))
            {
                wr.Write(Encoding.ASCII.GetBytes("RIFF")); wr.Write(36 + n * 2); wr.Write(Encoding.ASCII.GetBytes("WAVE"));
                wr.Write(Encoding.ASCII.GetBytes("fmt ")); wr.Write(16); wr.Write((short)1); wr.Write((short)1);
                wr.Write(rate); wr.Write(rate * 2); wr.Write((short)2); wr.Write((short)16);
                wr.Write(Encoding.ASCII.GetBytes("data")); wr.Write(n * 2);
                for (int i = 0; i < n; i++)
                    wr.Write((short)Math.Max(-32767, Math.Min(32767, Math.Round(buf[i] * gain * 32767))));
            }
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
        }
    }

    // ------------------------------------------------------------------ session note
    // "What did you get done?" after a focus session. Doesn't take focus from the app you're
    // in; click into it to type. Enter saves, Esc skips, and it closes itself after 3 minutes.
    class NoteForm : DarkDialog
    {
        const int W = 380;
        readonly TextBox box;
        readonly Timer expire = new Timer { Interval = 3 * 60 * 1000 };
        public event Action<string> Saved;

        public NoteForm(string subtitle, Color accent)
        {
            SuspendLayout();
            Text = "Focus Timer";
            StartPosition = FormStartPosition.Manual;
            Lbl("What did you get done?", 20, 16, Ui.Text, 11f, true);
            var sub = Lbl(subtitle, 20, 44, Ui.Muted, 8.5f, false);
            sub.AutoSize = false; sub.Size = new Size(W - 40, 18); sub.AutoEllipsis = true; sub.UseMnemonic = false;
            var host = new Panel { Location = new Point(20, 72), Size = new Size(W - 40, 30), BackColor = Ui.Surface };
            box = new TextBox
            {
                BorderStyle = BorderStyle.None, BackColor = Ui.Surface, ForeColor = Ui.Text,
                Location = new Point(10, 7), Width = W - 60, MaxLength = 140,
            };
            host.Controls.Add(box);
            Controls.Add(host);
            var skip = Btn("Skip", false, accent, W - 20 - 90 - 8 - 90, 118, 90);
            var save = Btn("Save", true, accent, W - 20 - 90, 118, 90);
            skip.Click += delegate { Close(); };
            save.Click += delegate { Save(); };
            AcceptButton = save;
            CancelButton = skip;
            ClientSize = new Size(W, 118 + 32 + 18);
            expire.Tick += delegate { expire.Stop(); Close(); };
            expire.Start();
            ResumeLayout(false);
            PerformLayout();
        }

        public string Note { get { return box.Text.Trim(); } }

        void Save()
        {
            if (Note.Length > 0 && Saved != null) Saved(Note);
            Close();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void Dispose(bool disposing)
        {
            if (disposing) expire.Dispose();
            base.Dispose(disposing);
        }
    }

    // ------------------------------------------------------------------ distraction guard
    // Matches the window you're using against your list: a word in its title (so browser
    // tabs like "YouTube" count) or an app's process name (like "steam" or "discord.exe").
    static class Guard
    {
        public static readonly string[] Modes = { "Off", "Remind me", "Minimise it" };
        public const string DefaultList = "YouTube, Instagram, Facebook, Netflix, Reddit";

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr h, StringBuilder sb, int max);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint pid);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int cmd);
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);

        public static Func<IntPtr> Foreground = GetForegroundWindow; // replaceable in tests
        static readonly int ownPid = Process.GetCurrentProcess().Id;
        static uint lastPid;
        static string lastProc = "";

        public static List<string> Terms(string list)
        {
            return (list ?? "").Split(new[] { ',', ';', '\n', '\r' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(t => t.Trim()).Where(t => t.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        // The list entry the foreground window matches, or null.
        public static string Match(string list, out IntPtr hwnd)
        {
            hwnd = Foreground();
            if (hwnd == IntPtr.Zero) return null;
            var terms = Terms(list);
            if (terms.Count == 0) return null;
            uint pid;
            GetWindowThreadProcessId(hwnd, out pid);
            if (pid == 0 || pid == ownPid) return null;
            if (pid != lastPid)
            {
                lastPid = pid;
                lastProc = "";
                try { using (var pr = Process.GetProcessById((int)pid)) lastProc = pr.ProcessName; } catch { }
            }
            var sb = new StringBuilder(512);
            GetWindowText(hwnd, sb, sb.Capacity);
            return MatchText(terms, sb.ToString(), lastProc);
        }

        public static string MatchText(List<string> terms, string title, string proc)
        {
            foreach (var t in terms)
            {
                string bare = t.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? t.Substring(0, t.Length - 4) : t;
                if (proc.Length > 0 && string.Equals(proc, bare, StringComparison.OrdinalIgnoreCase)) return t;
                if (title.IndexOf(t, StringComparison.OrdinalIgnoreCase) >= 0) return t;
            }
            return null;
        }

        public static void Minimise(IntPtr h) { if (IsWindow(h)) ShowWindow(h, 6); }           // SW_MINIMIZE
        public static void Restore(IntPtr h) { if (IsWindow(h)) { ShowWindow(h, 9); SetForegroundWindow(h); } } // SW_RESTORE
    }

    // ------------------------------------------------------------------ small prompt
    // A title, a line or two of text and up to two buttons. Doesn't take focus from the app
    // you're in. Closing it (X or Esc) picks neither button.
    class PromptBubble : DarkDialog
    {
        const int W = 380;
        readonly Timer expire = new Timer();
        public event Action Primary, Secondary;

        public PromptBubble(string title, string body, string primary, string secondary, Color accent, int autoCloseSeconds)
        {
            SuspendLayout();
            Text = "Focus Timer";
            StartPosition = FormStartPosition.Manual;
            Lbl(title, 20, 16, Ui.Text, 11f, true);
            var b = Lbl(body, 20, 46, Ui.Muted, 9f, false);
            b.AutoSize = false; b.Size = new Size(W - 40, 40); b.UseMnemonic = false;
            var ok = Btn(primary, true, accent, W - 20 - 120, 98, 120);
            ok.Click += delegate { Close(); if (Primary != null) Primary(); };
            if (secondary != null)
            {
                var alt = Btn(secondary, false, accent, W - 20 - 120 - 8 - 120, 98, 120);
                alt.Click += delegate { Close(); if (Secondary != null) Secondary(); };
            }
            ClientSize = new Size(W, 98 + 32 + 18);
            if (autoCloseSeconds > 0)
            {
                expire.Interval = autoCloseSeconds * 1000;
                expire.Tick += delegate { expire.Stop(); Close(); };
                expire.Start();
            }
            ResumeLayout(false);
            PerformLayout();
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override bool ProcessDialogKey(Keys k)
        {
            if (k == Keys.Escape) { Close(); return true; }
            return base.ProcessDialogKey(k);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) expire.Dispose();
            base.Dispose(disposing);
        }
    }
}
