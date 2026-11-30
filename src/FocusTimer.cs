// Focus Timer - a tiny always-on-top single-task countdown for Windows.
// Build: build.cmd (uses the C# compiler that ships with Windows / .NET Framework 4.x)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Globalization;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: System.Reflection.AssemblyTitle("Focus Timer")]
[assembly: System.Reflection.AssemblyProduct("Focus Timer")]
[assembly: System.Reflection.AssemblyDescription("Floating single-task focus countdown")]
[assembly: System.Reflection.AssemblyVersion("1.0.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.0.0.0")]

namespace FocusTimer
{
    static class Program
    {
        public static int WM_SHOWME;

        [STAThread]
        static void Main(string[] args)
        {
            if (args.Length == 2 && args[0] == "--write-icon")
            {
                IconArt.WriteIco(args[1], Pal.Accent(0));
                return;
            }
            try { Native.SetProcessDPIAware(); } catch { }
            WM_SHOWME = Native.RegisterWindowMessage("FocusTimer.ShowMe.7f3a");
            bool created;
            using (var mtx = new System.Threading.Mutex(true, "Local\\FocusTimer.SingleInstance.7f3a", out created))
            {
                if (!created)
                {
                    // Already running: ask the existing instance to show itself.
                    Native.PostMessage(new IntPtr(0xffff), WM_SHOWME, IntPtr.Zero, IntPtr.Zero);
                    return;
                }
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TimerForm());
                GC.KeepAlive(mtx);
            }
        }
    }

    // ------------------------------------------------------------------ native
    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] public static extern bool PlaySound(string file, IntPtr mod, uint flags);

        public static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        public static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        public const uint SWP_NOSIZE = 1, SWP_NOMOVE = 2, SWP_NOACTIVATE = 0x10;

        // Hand unused pages back to Windows so the idle footprint stays tiny.
        public static void TrimMemory()
        {
            try
            {
                GC.Collect();
                GC.WaitForPendingFinalizers();
                SetProcessWorkingSetSize(GetCurrentProcess(), new IntPtr(-1), new IntPtr(-1));
            }
            catch { }
        }

        public static void DarkTitle(IntPtr h)
        {
            try
            {
                int on = 1;
                if (DwmSetWindowAttribute(h, 20, ref on, 4) != 0) DwmSetWindowAttribute(h, 19, ref on, 4);
            }
            catch { }
        }

        public static void PlayChime()
        {
            try
            {
                string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Alarm01.wav");
                if (File.Exists(f)) PlaySound(f, IntPtr.Zero, 0x20000 | 0x0001 | 0x0002); // FILENAME | ASYNC | NODEFAULT
                else SystemSounds.Exclamation.Play();
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ palette
    static class Pal
    {
        public static readonly Color Bg = Color.FromArgb(23, 23, 29);
        public static readonly Color Surface = Color.FromArgb(36, 36, 46);
        public static readonly Color SurfaceHover = Color.FromArgb(50, 50, 63);
        public static readonly Color Border = Color.FromArgb(54, 54, 68);
        public static readonly Color Text = Color.FromArgb(238, 238, 244);
        public static readonly Color Muted = Color.FromArgb(150, 150, 167);
        public static readonly Color Dim = Color.FromArgb(104, 104, 122);
        public static readonly Color Track = Color.FromArgb(40, 40, 51);
        public static readonly Color Break = Color.FromArgb(52, 211, 153);
        public static readonly Color Paused = Color.FromArgb(251, 191, 36);
        public static readonly Color Danger = Color.FromArgb(226, 70, 84);

        public static readonly Color[] Accents =
        {
            Color.FromArgb(139, 124, 246), // violet
            Color.FromArgb(76, 154, 255),  // blue
            Color.FromArgb(45, 212, 191),  // teal
            Color.FromArgb(244, 114, 182), // pink
            Color.FromArgb(251, 146, 60),  // orange
        };

        public static Color Accent(int i)
        {
            if (i < 0 || i >= Accents.Length) i = 0;
            return Accents[i];
        }

        public static Color Mix(Color a, Color b, float t)
        {
            return Color.FromArgb(
                (int)(a.R + (b.R - a.R) * t),
                (int)(a.G + (b.G - a.G) * t),
                (int)(a.B + (b.B - a.B) * t));
        }

        // Readable glyph colour on top of a filled colour.
        public static Color On(Color c)
        {
            double lum = (0.299 * c.R + 0.587 * c.G + 0.114 * c.B) / 255.0;
            return lum > 0.6 ? Color.FromArgb(20, 20, 26) : Color.White;
        }
    }

    static class Gfx
    {
        public static GraphicsPath Round(RectangleF r, float rad)
        {
            var p = new GraphicsPath();
            float d = Math.Min(rad * 2, Math.Min(r.Width, r.Height));
            if (d <= 0.5f) { p.AddRectangle(r); return p; }
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static void FillRound(Graphics g, RectangleF r, float rad, Color c)
        {
            using (var p = Round(r, rad))
            using (var b = new SolidBrush(c))
                g.FillPath(b, p);
        }

        public static FontFamily Family(params string[] names)
        {
            foreach (var n in names)
            {
                try { return new FontFamily(n); } catch { }
            }
            return FontFamily.GenericSansSerif;
        }

        public static void Glyph(Graphics g, string glyph, Font f, Color c, RectangleF r)
        {
            using (var b = new SolidBrush(c))
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(glyph, f, b, r, sf);
            }
        }
    }

    // ------------------------------------------------------------------ icon art
    static class IconArt
    {
        public static Bitmap Draw(int s, Color ring, float frac)
        {
            var bmp = new Bitmap(s, s, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                float pad = s * 0.03f;
                Gfx.FillRound(g, new RectangleF(pad, pad, s - 2 * pad, s - 2 * pad), s * 0.24f, Color.FromArgb(28, 28, 36));
                float pw = Math.Max(1.7f, s * 0.13f);
                float rad = s * 0.27f;
                var rr = new RectangleF(s / 2f - rad, s / 2f - rad, rad * 2, rad * 2);
                using (var tp = new Pen(Color.FromArgb(64, 64, 80), pw)) g.DrawEllipse(tp, rr);
                if (frac > 0.001f)
                {
                    using (var ap = new Pen(ring, pw))
                    {
                        ap.StartCap = LineCap.Round;
                        ap.EndCap = LineCap.Round;
                        if (frac >= 0.999f) g.DrawEllipse(ap, rr);
                        else g.DrawArc(ap, rr, -90, 360 * frac);
                    }
                }
            }
            return bmp;
        }

        public static void WriteIco(string path, Color c)
        {
            int[] sizes = { 16, 20, 24, 32, 40, 48, 64, 256 };
            var images = new List<byte[]>();
            foreach (int s in sizes)
                using (var bmp = Draw(s, c, 0.75f))
                    images.Add(s >= 256 ? Png(bmp) : Dib(bmp));

            using (var fs = File.Create(path))
            using (var w = new BinaryWriter(fs))
            {
                w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
                int offset = 6 + 16 * sizes.Length;
                for (int i = 0; i < sizes.Length; i++)
                {
                    int s = sizes[i];
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)(s >= 256 ? 0 : s));
                    w.Write((byte)0); w.Write((byte)0);
                    w.Write((short)1); w.Write((short)32);
                    w.Write(images[i].Length); w.Write(offset);
                    offset += images[i].Length;
                }
                foreach (var img in images) w.Write(img);
            }
        }

        static byte[] Png(Bitmap b)
        {
            using (var ms = new MemoryStream()) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); }
        }

        static byte[] Dib(Bitmap b)
        {
            int s = b.Width;
            int maskStride = ((s + 31) / 32) * 4;
            using (var ms = new MemoryStream())
            using (var w = new BinaryWriter(ms))
            {
                w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32);
                w.Write(0); w.Write(s * s * 4 + maskStride * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
                for (int y = s - 1; y >= 0; y--)
                    for (int x = 0; x < s; x++)
                    {
                        var px = b.GetPixel(x, y);
                        w.Write(px.B); w.Write(px.G); w.Write(px.R); w.Write(px.A);
                    }
                w.Write(new byte[maskStride * s]);
                w.Flush();
                return ms.ToArray();
            }
        }
    }

    // ------------------------------------------------------------------ settings
    class Settings
    {
        public int FocusMinutes = 15, BreakMinutes = 5;
        public bool AutoStartOnLaunch = false, AutoStartNext = false, PlaySound = true, AlwaysOnTop = true, Compact = false, TrayHinted = false;
        public int Opacity = 97, Accent = 0, X = int.MinValue, Y = int.MinValue, DoneToday = 0;
        public string Task = "", DoneDate = "";

        public static string Dir
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FocusTimer"); }
        }
        static string FilePath { get { return Path.Combine(Dir, "settings.ini"); } }

        public static Settings Load()
        {
            var s = new Settings();
            try
            {
                if (!File.Exists(FilePath)) return s;
                foreach (var raw in File.ReadAllLines(FilePath, Encoding.UTF8))
                {
                    int i = raw.IndexOf('=');
                    if (i <= 0) continue;
                    string k = raw.Substring(0, i).Trim(), v = raw.Substring(i + 1);
                    switch (k)
                    {
                        case "FocusMinutes": s.FocusMinutes = Clamp(Int(v, 15), 1, 600); break;
                        case "BreakMinutes": s.BreakMinutes = Clamp(Int(v, 5), 0, 120); break;
                        case "AutoStartOnLaunch": s.AutoStartOnLaunch = Bool(v); break;
                        case "AutoStartNext": s.AutoStartNext = Bool(v); break;
                        case "PlaySound": s.PlaySound = Bool(v); break;
                        case "AlwaysOnTop": s.AlwaysOnTop = Bool(v); break;
                        case "Compact": s.Compact = Bool(v); break;
                        case "TrayHinted": s.TrayHinted = Bool(v); break;
                        case "Opacity": s.Opacity = Clamp(Int(v, 97), 40, 100); break;
                        case "Accent": s.Accent = Clamp(Int(v, 0), 0, Pal.Accents.Length - 1); break;
                        case "X": s.X = Int(v, int.MinValue); break;
                        case "Y": s.Y = Int(v, int.MinValue); break;
                        case "DoneToday": s.DoneToday = Math.Max(0, Int(v, 0)); break;
                        case "DoneDate": s.DoneDate = v.Trim(); break;
                        case "Task": s.Task = v.Trim(); break;
                    }
                }
            }
            catch { }
            return s;
        }

        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Dir);
                var sb = new StringBuilder();
                sb.AppendLine("FocusMinutes=" + FocusMinutes);
                sb.AppendLine("BreakMinutes=" + BreakMinutes);
                sb.AppendLine("AutoStartOnLaunch=" + B(AutoStartOnLaunch));
                sb.AppendLine("AutoStartNext=" + B(AutoStartNext));
                sb.AppendLine("PlaySound=" + B(PlaySound));
                sb.AppendLine("AlwaysOnTop=" + B(AlwaysOnTop));
                sb.AppendLine("Compact=" + B(Compact));
                sb.AppendLine("TrayHinted=" + B(TrayHinted));
                sb.AppendLine("Opacity=" + Opacity);
                sb.AppendLine("Accent=" + Accent);
                sb.AppendLine("X=" + X);
                sb.AppendLine("Y=" + Y);
                sb.AppendLine("DoneToday=" + DoneToday);
                sb.AppendLine("DoneDate=" + DoneDate);
                sb.AppendLine("Task=" + (Task ?? "").Replace("\r", " ").Replace("\n", " "));
                File.WriteAllText(FilePath, sb.ToString(), Encoding.UTF8);
            }
            catch { }
        }

        public void RollDate()
        {
            string today = DateTime.Now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            if (DoneDate != today) { DoneDate = today; DoneToday = 0; }
        }

        static string B(bool b) { return b ? "1" : "0"; }
        static bool Bool(string v) { v = v.Trim().ToLowerInvariant(); return v == "1" || v == "true"; }
        static int Int(string v, int d)
        {
            int r;
            return int.TryParse(v.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out r) ? r : d;
        }
        public static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }

        // ---- launch with Windows (per-user Run key, no admin needed)
        const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        const string RunName = "FocusTimer";

        public static bool StartupEnabled
        {
            get
            {
                try
                {
                    using (var k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                        return k != null && k.GetValue(RunName) != null;
                }
                catch { return false; }
            }
        }

        public static void SetStartup(bool on)
        {
            try
            {
                using (var k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue(RunName, "\"" + Application.ExecutablePath + "\"");
                    else if (k.GetValue(RunName) != null) k.DeleteValue(RunName, false);
                }
            }
            catch { }
        }
    }

    // ------------------------------------------------------------------ main window
    class TimerForm : Form
    {
        enum Mode { Focus, Break }

        readonly Settings S;
        readonly float k;
        Mode mode = Mode.Focus;
        bool running, compact, dwmRounded, editing, exiting, dialogOpen;
        DateTime endUtc;
        TimeSpan remaining, total;
        readonly Timer tick = new Timer();
        readonly Timer flashTimer = new Timer();
        int flashLeft, lastSec = -1, trayBucket = -1;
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
        readonly Font fTime, fTimeSmall, fLabel, fSmall, fTask, fTaskHint, fIcon, fIconMid, fIconBig;

        public TimerForm()
        {
            S = Settings.Load();
            S.RollDate();
            using (var g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;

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

            var timeFam = Gfx.Family("Segoe UI Variable Display Semil", "Segoe UI Semilight", "Segoe UI");
            fTime = new Font(timeFam, 31f);
            fTimeSmall = new Font(timeFam, 17f);
            fLabel = new Font("Segoe UI", 7.5f, FontStyle.Bold);
            fSmall = new Font("Segoe UI", 7.5f);
            fTask = new Font("Segoe UI", 10f);
            fTaskHint = new Font("Segoe UI", 10f, FontStyle.Italic);
            var icoFam = Gfx.Family("Segoe Fluent Icons", "Segoe MDL2 Assets");
            fIcon = new Font(icoFam, 8f);
            fIconMid = new Font(icoFam, 10f);
            fIconBig = new Font(icoFam, 12f);

            total = remaining = Length(mode);
            compact = S.Compact;

            tick.Interval = 200;
            tick.Tick += delegate { OnTick(); };
            flashTimer.Interval = 280;
            flashTimer.Tick += delegate
            {
                flashOn = !flashOn;
                if (--flashLeft <= 0) { flashOn = false; flashTimer.Stop(); }
                Invalidate();
            };

            taskBox.Visible = false;
            taskBox.BorderStyle = BorderStyle.None;
            taskBox.BackColor = Pal.Surface;
            taskBox.ForeColor = Pal.Text;
            taskBox.Font = fTask;
            taskBox.MaxLength = 90;
            taskBox.KeyDown += TaskBoxKeyDown;
            taskBox.LostFocus += delegate { CommitTask(true); };
            Controls.Add(taskBox);

            menu.Renderer = new DarkRenderer();
            menu.Font = new Font("Segoe UI", 9f);
            menu.Opening += delegate { BuildMenu(); };
            BuildMenu();

            tray.ContextMenuStrip = menu;
            tray.MouseClick += (s, e) => { if (e.Button == MouseButtons.Left) ToggleVisible(); };
            tray.BalloonTipClicked += delegate { ShowFront(); };

            tip.InitialDelay = 700;
            tip.ShowAlways = true;

            ApplySize(false);
            PlaceInitial();
            UpdateTray(true);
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
            try
            {
                int pref = 2; // DWMWCP_ROUND (Windows 11)
                dwmRounded = Native.DwmSetWindowAttribute(Handle, 33, ref pref, 4) == 0;
                int col = Pal.Border.R | (Pal.Border.G << 8) | (Pal.Border.B << 16);
                Native.DwmSetWindowAttribute(Handle, 34, ref col, 4);
            }
            catch { dwmRounded = false; }
            ApplyRegion();
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            if (Settings.StartupEnabled) Settings.SetStartup(true); // keep the path fresh if the exe moved
            if (S.AutoStartOnLaunch) Start();
            var t = new Timer { Interval = 1500 };
            t.Tick += delegate { t.Stop(); t.Dispose(); Native.TrimMemory(); };
            t.Start();
        }

        protected override void WndProc(ref Message m)
        {
            if (Program.WM_SHOWME != 0 && m.Msg == Program.WM_SHOWME) { ShowFront(); return; }
            base.WndProc(ref m);
        }

        // ---------------------------------------------------------- layout
        int Px(float v) { return (int)Math.Round(v * k); }

        void ApplySize(bool keepAnchor)
        {
            var ns = compact ? new Size(Px(184), Px(54)) : new Size(Px(308), Px(132));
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
            if (dwmRounded) { Region = null; return; }
            using (var p = Gfx.Round(new RectangleF(0, 0, Width, Height), 12 * k)) Region = new Region(p);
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

        void SavePos() { S.X = Left; S.Y = Top; S.Save(); }

        // ---------------------------------------------------------- state helpers
        Color ModeColor { get { return mode == Mode.Break ? Pal.Break : Pal.Accent(S.Accent); } }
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
            return TimeSpan.FromMinutes(m == Mode.Focus ? S.FocusMinutes : Math.Max(1, S.BreakMinutes));
        }

        static string Format(TimeSpan t)
        {
            int secs = (int)Math.Ceiling(Math.Max(0, t.TotalSeconds));
            int h = secs / 3600, m = (secs % 3600) / 60, s = secs % 60;
            return h > 0 ? string.Format("{0}:{1:00}:{2:00}", h, m, s) : string.Format("{0:00}:{1:00}", m, s);
        }

        // ---------------------------------------------------------- timer logic
        void Start()
        {
            if (remaining <= TimeSpan.Zero) remaining = total;
            endUtc = DateTime.UtcNow + remaining;
            running = true;
            tick.Start();
            Refresh2();
        }

        void Pause()
        {
            remaining = endUtc - DateTime.UtcNow;
            if (remaining < TimeSpan.Zero) remaining = TimeSpan.Zero;
            running = false;
            tick.Stop();
            Refresh2();
        }

        void Toggle() { if (running) Pause(); else Start(); }

        void Reset()
        {
            running = false;
            tick.Stop();
            total = remaining = Length(mode);
            Refresh2();
        }

        void Skip()
        {
            running = false;
            tick.Stop();
            mode = (mode == Mode.Focus && S.BreakMinutes > 0) ? Mode.Break : Mode.Focus;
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
            running = false;
            tick.Stop();
            Mode finished = mode;
            if (finished == Mode.Focus)
            {
                S.RollDate();
                S.DoneToday++;
                S.Save();
            }
            mode = (finished == Mode.Focus && S.BreakMinutes > 0) ? Mode.Break : Mode.Focus;
            total = remaining = Length(mode);

            if (S.PlaySound) Native.PlayChime();
            string title, body;
            if (finished == Mode.Focus)
            {
                title = "Focus session complete";
                body = mode == Mode.Break
                    ? "Nice work. Take a " + S.BreakMinutes + "-minute break."
                    : "Nice work. Ready for the next one?";
            }
            else
            {
                title = "Break's over";
                body = string.IsNullOrEmpty(S.Task) ? "Pick one task and start the next session." : "Back to: " + S.Task;
            }
            try { tray.ShowBalloonTip(6000, title, body, ToolTipIcon.Info); } catch { }

            ShowFront();
            flashLeft = 10;
            flashOn = true;
            flashTimer.Start();

            if (S.AutoStartNext) Start();
            else Refresh2();
        }

        void Refresh2()
        {
            lastSec = -1;
            Invalidate();
            UpdateTray(true);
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
                try { tray.ShowBalloonTip(4000, "Still running", "Focus Timer lives in the tray. Click the icon to bring it back.", ToolTipIcon.None); } catch { }
            }
            Native.TrimMemory();
        }

        void ToggleVisible() { if (Visible) HideToTray(); else ShowFront(); }

        void ToggleCompact()
        {
            CommitTask(true);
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

        void ExitApp()
        {
            exiting = true;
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
            try
            {
                bool idle = !running && remaining == total;
                using (var d = new SettingsForm(S, v => { Opacity = v / 100.0; }))
                {
                    if (d.ShowDialog(Visible ? this : null) == DialogResult.OK)
                    {
                        TopMost = S.AlwaysOnTop;
                        if (idle)
                        {
                            if (mode == Mode.Break && S.BreakMinutes == 0) mode = Mode.Focus;
                            total = remaining = Length(mode);
                        }
                        S.Save();
                    }
                }
                Opacity = S.Opacity / 100.0;
                Refresh2();
            }
            finally { dialogOpen = false; }
            Native.TrimMemory();
        }

        // ---------------------------------------------------------- task editing
        void BeginEditTask()
        {
            if (compact || editing) return;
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
            Color c = IsPaused ? Pal.Paused : ModeColor;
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

        void BuildMenu()
        {
            while (menu.Items.Count > 0) menu.Items[0].Dispose();

            MenuItem(running ? "Pause" : (IsPaused ? "Resume" : "Start"), "Space", Toggle);
            MenuItem("Reset", "R", Reset);
            if (mode == Mode.Break || S.BreakMinutes > 0)
                MenuItem(mode == Mode.Focus ? "Skip to break" : "Skip to focus", "N", Skip);
            menu.Items.Add(new ToolStripSeparator());

            var len = new ToolStripMenuItem(mode == Mode.Focus ? "Focus length" : "Break length");
            int cur = (int)Math.Round(total.TotalMinutes);
            int[] presets = mode == Mode.Focus ? new[] { 5, 10, 15, 20, 25, 30, 45, 60, 90 } : new[] { 1, 3, 5, 10, 15, 20 };
            foreach (int p in presets)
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

            MenuItem("Mini mode", "M", ToggleCompact).Checked = compact;
            MenuItem("Always on top", null, ToggleTopMost).Checked = S.AlwaysOnTop;
            MenuItem("Settings...", null, OpenSettings);
            menu.Items.Add(new ToolStripSeparator());
            MenuItem(Visible ? "Hide to tray" : "Show timer", Visible ? "Esc" : null, ToggleVisible);
            MenuItem("Exit", null, ExitApp);
        }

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
            if (compact) PaintCompact(g, mc); else PaintFull(g, mc);
            if (!dwmRounded)
                using (var p = new Pen(Pal.Border))
                using (var path = Gfx.Round(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 12 * k))
                    g.DrawPath(p, path);
        }

        void StatusLabel(out string label, out Color color)
        {
            label = mode == Mode.Focus ? "FOCUS" : "BREAK";
            color = running ? ModeColor : Pal.Muted;
            if (IsPaused) { label = "PAUSED"; color = Pal.Paused; }
        }

        void PaintFull(Graphics g, Color mc)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            float pad = 18 * k;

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
                if (S.DoneToday > 0)
                    using (var b = new SolidBrush(Pal.Dim))
                        g.DrawString("·  " + S.DoneToday + " done today", fSmall, b, lx + lw + 7 * k, rowY + 0.5f * k, sf);
            }

            // ---- small icon buttons (top right)
            float ib = 26 * k, ix = W - 10 * k - ib, iy = rowY - ib / 2;
            IconButton(g, "close", "", ix, iy, ib, true); ix -= ib;
            IconButton(g, "settings", "", ix, iy, ib, false); ix -= ib;
            IconButton(g, "compact", "", ix, iy, ib, false);

            // ---- task row
            var tr = new RectangleF(pad - 8 * k, 35 * k, W - 2 * pad + 16 * k, 26 * k);
            taskRect = Rectangle.Round(tr);
            AddZone("task", taskRect);
            if (editing || hover == "task") Gfx.FillRound(g, tr, 7 * k, Pal.Surface);
            if (!editing)
            {
                bool empty = string.IsNullOrEmpty(S.Task);
                using (var sf = new StringFormat(StringFormat.GenericTypographic))
                using (var b = new SolidBrush(empty ? Pal.Dim : Pal.Text))
                {
                    sf.LineAlignment = StringAlignment.Center;
                    sf.Trimming = StringTrimming.EllipsisCharacter;
                    sf.FormatFlags |= StringFormatFlags.NoWrap;
                    g.DrawString(empty ? "What's the one thing you're doing?" : S.Task,
                        empty ? fTaskHint : fTask, b, new RectangleF(pad, tr.Y, tr.Width - 16 * k, tr.Height), sf);
                }
            }

            // ---- big time
            string t = Format(remaining);
            float cy = 92 * k;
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
            float px = W - pad - pd;
            CircleButton(g, "play", running ? "" : "", px, cy - pd / 2, pd, mc, true);
            CircleButton(g, "reset", "", px - 10 * k - rd, cy - rd / 2, rd, mc, false);

            // ---- progress
            float bh = 4 * k, by = H - 16 * k;
            var track = new RectangleF(pad, by, W - 2 * pad, bh);
            Gfx.FillRound(g, track, bh / 2, Pal.Track);
            float frac = Elapsed;
            if (frac > 0)
                Gfx.FillRound(g, new RectangleF(pad, by, Math.Max(bh, track.Width * frac), bh), bh / 2, IsPaused ? Pal.Paused : mc);
        }

        void PaintCompact(Graphics g, Color mc)
        {
            int W = ClientSize.Width, H = ClientSize.Height;
            float pad = 15 * k, cy = (H - 4 * k) / 2f;
            string label; Color lc;
            StatusLabel(out label, out lc);

            float dotD = 7 * k;
            using (var b = new SolidBrush(lc)) g.FillEllipse(b, pad, cy - dotD / 2, dotD, dotD);

            string t = Format(remaining);
            using (var sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.LineAlignment = StringAlignment.Center;
                using (var b = new SolidBrush(Pal.Text)) g.DrawString(t, fTimeSmall, b, pad + dotD + 9 * k, cy + 1 * k, sf);
            }
            AddZone("time", new Rectangle(0, 0, W - Px(48), H));

            float pd = 32 * k;
            CircleButton(g, "play", running ? "" : "", W - 12 * k - pd, cy - pd / 2, pd, mc, true);

            float bh = 3 * k, by = H - 7 * k;
            var track = new RectangleF(pad, by, W - 2 * pad, bh);
            Gfx.FillRound(g, track, bh / 2, Pal.Track);
            float frac = Elapsed;
            if (frac > 0)
                Gfx.FillRound(g, new RectangleF(pad, by, Math.Max(bh, track.Width * frac), bh), bh / 2, IsPaused ? Pal.Paused : mc);
        }

        void IconButton(Graphics g, string id, string glyph, float x, float y, float d, bool danger)
        {
            var r = new RectangleF(x, y, d, d);
            AddZone(id, Rectangle.Round(r));
            bool hot = hover == id;
            if (hot)
            {
                var inner = RectangleF.Inflate(r, -2 * k, -2 * k);
                Gfx.FillRound(g, inner, 6 * k, danger ? Pal.Danger : Pal.SurfaceHover);
            }
            Gfx.Glyph(g, glyph, fIcon, hot ? Color.White : Pal.Dim, r);
        }

        void CircleButton(Graphics g, string id, string glyph, float x, float y, float d, Color mc, bool primary)
        {
            var r = new RectangleF(x, y, d, d);
            AddZone(id, Rectangle.Round(r));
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
            Gfx.Glyph(g, glyph, primary ? (compact ? fIconMid : fIconBig) : fIcon, fg, gr);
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
            return z == "play" || z == "reset" || z == "close" || z == "settings" || z == "compact";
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
                case "task": return "Click to set your one task (T)";
                case "time": return compact ? "Double-click to expand - scroll to change minutes" : "Click or scroll to change minutes";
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
            if (mouseDown && !IsButton(downZone) &&
                (Math.Abs(e.X - downPt.X) > 4 * k || Math.Abs(e.Y - downPt.Y) > 4 * k))
            {
                // Drag the window from anywhere that isn't a button.
                mouseDown = false;
                downZone = null;
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, new IntPtr(2), IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
                SavePos();
                return;
            }
            string z = ZoneAt(e.Location);
            if (z != hover)
            {
                hover = z;
                Cursor = z != null ? Cursors.Hand : Cursors.Default;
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
            if (compact || z == null) ToggleCompact();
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
                case "task": BeginEditTask(); break;
                case "time": if (!running && !compact) AskMinutes(); break;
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
                case Keys.T: BeginEditTask(); break;
                case Keys.Escape: HideToTray(); break;
                case Keys.Up: if (!running) SetMinutes((int)Math.Round(total.TotalMinutes) + 1, false); break;
                case Keys.Down: if (!running) SetMinutes((int)Math.Round(total.TotalMinutes) - 1, false); break;
            }
        }

        protected override bool ProcessDialogKey(Keys keyData)
        {
            // Let Space/arrows reach OnKeyDown instead of being eaten as dialog keys.
            if (!editing && (keyData == Keys.Space || keyData == Keys.Up || keyData == Keys.Down)) return false;
            return base.ProcessDialogKey(keyData);
        }
    }

    // ------------------------------------------------------------------ dark menu
    class DarkColors : ProfessionalColorTable
    {
        static readonly Color Bgm = Color.FromArgb(30, 30, 38), Sel = Color.FromArgb(52, 52, 66), Brd = Color.FromArgb(58, 58, 72);
        public override Color ToolStripDropDownBackground { get { return Bgm; } }
        public override Color ImageMarginGradientBegin { get { return Bgm; } }
        public override Color ImageMarginGradientMiddle { get { return Bgm; } }
        public override Color ImageMarginGradientEnd { get { return Bgm; } }
        public override Color MenuBorder { get { return Brd; } }
        public override Color MenuItemBorder { get { return Sel; } }
        public override Color MenuItemSelected { get { return Sel; } }
        public override Color MenuItemSelectedGradientBegin { get { return Sel; } }
        public override Color MenuItemSelectedGradientEnd { get { return Sel; } }
        public override Color MenuItemPressedGradientBegin { get { return Sel; } }
        public override Color MenuItemPressedGradientEnd { get { return Sel; } }
        public override Color SeparatorDark { get { return Brd; } }
        public override Color SeparatorLight { get { return Bgm; } }
        public override Color CheckBackground { get { return Bgm; } }
        public override Color CheckSelectedBackground { get { return Sel; } }
        public override Color CheckPressedBackground { get { return Sel; } }
    }

    class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColors()) { RoundedEdges = false; }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Pal.Text : Pal.Dim;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Pal.Muted;
            base.OnRenderArrow(e);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            var r = e.ImageRectangle;
            using (var p = new Pen(Pal.Text, 1.7f))
            {
                g.DrawLines(p, new[]
                {
                    new PointF(r.X + r.Width * 0.22f, r.Y + r.Height * 0.52f),
                    new PointF(r.X + r.Width * 0.42f, r.Y + r.Height * 0.72f),
                    new PointF(r.X + r.Width * 0.80f, r.Y + r.Height * 0.30f),
                });
            }
        }
    }

    // ------------------------------------------------------------------ dialogs
    class DarkDialog : Form
    {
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
            BackColor = Pal.Bg;
            ForeColor = Pal.Text;
            Font = new Font("Segoe UI", 9f);
            StartPosition = FormStartPosition.CenterScreen;
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Native.DarkTitle(Handle);
        }

        protected Label Lbl(string text, int x, int y, Color c, float size, bool bold)
        {
            var l = new Label { Text = text, AutoSize = true, Location = new Point(x, y), ForeColor = c, BackColor = Pal.Bg };
            if (size != 9f || bold) l.Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
            Controls.Add(l);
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
            Controls.Add(b);
            return b;
        }

        protected static void StyleBtn(Button b, bool primary, Color accent)
        {
            b.BackColor = primary ? accent : Pal.Surface;
            b.ForeColor = primary ? Pal.On(accent) : Pal.Text;
            b.FlatAppearance.MouseOverBackColor = primary ? Pal.Mix(accent, Color.White, 0.12f) : Pal.SurfaceHover;
            b.FlatAppearance.MouseDownBackColor = primary ? Pal.Mix(accent, Color.Black, 0.12f) : Pal.Border;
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
            Lbl("Minutes", 20, 25, Pal.Text, 9f, false);
            st = new Stepper(value, 1, max) { Location = new Point(124, 18) };
            Controls.Add(st);
            Lbl("Tip: scroll over the timer to nudge it", 20, 62, Pal.Dim, 8f, false);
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

    class SettingsForm : DarkDialog
    {
        const int W = 400;
        readonly Settings S;
        readonly Action<int> preview;
        readonly Stepper focus, brk;
        readonly Toggle tLaunch, tNext, tStartup, tSound, tTop;
        readonly TrackBar opacity;
        readonly Label opVal;
        readonly List<Swatch> swatches = new List<Swatch>();
        readonly List<Toggle> toggles = new List<Toggle>();
        readonly Button save;
        int accent;

        public SettingsForm(Settings s, Action<int> opacityPreview)
        {
            S = s;
            preview = opacityPreview;
            accent = s.Accent;
            SuspendLayout();
            Text = "Focus Timer Settings";
            int y = 18;

            Section("TIMER", ref y);
            focus = StepRow("Focus length", "minutes per session", s.FocusMinutes, 1, 600, ref y);
            brk = StepRow("Break length", "minutes  ·  0 turns breaks off", s.BreakMinutes, 0, 120, ref y);

            y += 6;
            Section("BEHAVIOUR", ref y);
            tLaunch = ToggleRow("Start counting as soon as the app opens", s.AutoStartOnLaunch, ref y);
            tNext = ToggleRow("Auto-start the next session (focus ↔ break)", s.AutoStartNext, ref y);
            tStartup = ToggleRow("Launch when Windows starts", Settings.StartupEnabled, ref y);
            tSound = ToggleRow("Play a chime when time is up", s.PlaySound, ref y);
            tTop = ToggleRow("Float on top of every window", s.AlwaysOnTop, ref y);

            y += 6;
            Section("APPEARANCE", ref y);
            Lbl("Opacity", 20, y + 6, Pal.Text, 9f, false);
            opacity = new TrackBar
            {
                Minimum = 40, Maximum = 100, TickStyle = TickStyle.None, AutoSize = false,
                Location = new Point(150, y), Size = new Size(184, 30), Value = s.Opacity,
                BackColor = Pal.Bg, SmallChange = 1, LargeChange = 10,
            };
            opVal = Lbl(s.Opacity + "%", 342, y + 6, Pal.Muted, 9f, false);
            opacity.ValueChanged += delegate
            {
                opVal.Text = opacity.Value + "%";
                if (preview != null) preview(opacity.Value);
            };
            Controls.Add(opacity);
            y += 40;

            Lbl("Accent", 20, y + 4, Pal.Text, 9f, false);
            int sx = W - 20 - (Pal.Accents.Length * 32 - 8);
            for (int i = 0; i < Pal.Accents.Length; i++)
            {
                int idx = i;
                var sw = new Swatch(Pal.Accents[i]) { Location = new Point(sx + i * 32, y), Size = new Size(24, 24), Selected = i == accent };
                sw.Click += delegate { SetAccent(idx); };
                swatches.Add(sw);
                Controls.Add(sw);
            }
            y += 44;

            Lbl("Shortcuts:  Space start/pause  ·  R reset  ·  N skip  ·  M mini  ·  T task", 20, y - 6, Pal.Dim, 8f, false);
            y += 20;
            var line = new Panel { Location = new Point(0, y), Size = new Size(W, 1), BackColor = Pal.Border };
            Controls.Add(line);
            y += 16;

            var cancel = Btn("Cancel", false, Pal.Accent(accent), W - 20 - 84 - 8 - 84, y, 84);
            save = Btn("Save", true, Pal.Accent(accent), W - 20 - 84, y, 84);
            cancel.DialogResult = DialogResult.Cancel;
            save.Click += delegate { Commit(); };
            CancelButton = cancel;
            AcceptButton = save;
            y += 32 + 18;

            ClientSize = new Size(W, y);
            ResumeLayout(false);
            PerformLayout();
            SetAccent(accent);
        }

        void Section(string title, ref int y)
        {
            Lbl(title, 18, y, Pal.Dim, 7.5f, true);
            y += 24;
        }

        Stepper StepRow(string title, string hint, int value, int min, int max, ref int y)
        {
            Lbl(title, 20, y, Pal.Text, 9.5f, false);
            Lbl(hint, 20, y + 20, Pal.Dim, 8f, false);
            var st = new Stepper(value, min, max) { Location = new Point(W - 20 - 120, y + 2) };
            Controls.Add(st);
            y += 48;
            return st;
        }

        Toggle ToggleRow(string title, bool on, ref int y)
        {
            var tg = new Toggle { Location = new Point(W - 20 - 38, y + 1), Checked = on };
            var l = Lbl(title, 20, y, Pal.Text, 9f, false);
            l.Cursor = Cursors.Hand;
            l.Click += delegate { tg.Flip(); };
            Controls.Add(tg);
            toggles.Add(tg);
            y += 32;
            return tg;
        }

        void SetAccent(int i)
        {
            accent = i;
            Color c = Pal.Accent(i);
            for (int j = 0; j < swatches.Count; j++) { swatches[j].Selected = j == i; swatches[j].Invalidate(); }
            foreach (var t in toggles) { t.Accent = c; t.Invalidate(); }
            StyleBtn(save, true, c);
        }

        void Commit()
        {
            S.FocusMinutes = focus.Value;
            S.BreakMinutes = brk.Value;
            S.AutoStartOnLaunch = tLaunch.Checked;
            S.AutoStartNext = tNext.Checked;
            S.PlaySound = tSound.Checked;
            S.AlwaysOnTop = tTop.Checked;
            S.Opacity = opacity.Value;
            S.Accent = accent;
            if (tStartup.Checked != Settings.StartupEnabled) Settings.SetStartup(tStartup.Checked);
            S.Save();
            DialogResult = DialogResult.OK;
        }
    }

    // ------------------------------------------------------------------ custom controls
    class Toggle : Control
    {
        bool on;
        public Color Accent = Pal.Accent(0);

        public bool Checked { get { return on; } set { on = value; Invalidate(); } }

        public Toggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Size = new Size(38, 20);
            Cursor = Cursors.Hand;
            BackColor = Pal.Bg;
            TabStop = true;
        }

        public void Flip() { Checked = !on; }

        protected override void OnClick(EventArgs e) { base.OnClick(e); Focus(); Flip(); }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Space) Flip();
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(BackColor);
            float s = Height / 20f;
            var r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Gfx.FillRound(g, r, r.Height / 2, on ? Accent : Pal.SurfaceHover);
            if (Focused)
                using (var p = new Pen(Color.FromArgb(120, Pal.Text), 1f))
                using (var path = Gfx.Round(r, r.Height / 2))
                    g.DrawPath(p, path);
            float d = r.Height - 6 * s;
            float x = on ? r.Right - 3 * s - d : r.X + 3 * s;
            using (var b = new SolidBrush(on ? Pal.On(Accent) : Pal.Muted)) g.FillEllipse(b, x, r.Y + 3 * s, d, d);
        }
    }

    class Swatch : Control
    {
        public bool Selected;
        readonly Color c;

        public Swatch(Color color)
        {
            c = color;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Pal.Bg;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            float s = Width / 24f;
            if (Selected)
                using (var p = new Pen(Pal.Text, 2f * s))
                    g.DrawEllipse(p, 1.5f * s, 1.5f * s, Width - 3f * s - 1, Height - 3f * s - 1);
            float inset = (Selected ? 5f : 3f) * s;
            using (var b = new SolidBrush(c)) g.FillEllipse(b, inset, inset, Width - 2 * inset - 1, Height - 2 * inset - 1);
        }
    }

    class Stepper : Control
    {
        readonly TextBox box = new TextBox();
        readonly Timer rep = new Timer();
        readonly int min, max;
        readonly Font glyphFont = new Font("Segoe UI", 12f);
        int val, hot, repDir;

        public Stepper(int value, int mn, int mx)
        {
            min = mn; max = mx; val = Clamp(value);
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Pal.Bg;
            Size = new Size(120, 32);

            box.BorderStyle = BorderStyle.None;
            box.BackColor = Pal.Surface;
            box.ForeColor = Pal.Text;
            box.TextAlign = HorizontalAlignment.Center;
            box.Font = new Font("Segoe UI Semibold", 10.5f);
            box.MaxLength = 3;
            box.Text = val.ToString(CultureInfo.InvariantCulture);
            box.KeyPress += (s, e) => { if (!char.IsDigit(e.KeyChar) && !char.IsControl(e.KeyChar)) e.Handled = true; };
            box.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Up) { Step(1); e.Handled = true; }
                else if (e.KeyCode == Keys.Down) { Step(-1); e.Handled = true; }
            };
            box.Leave += delegate { Commit(); };
            box.MouseWheel += (s, e) => Step(e.Delta > 0 ? 1 : -1);
            Controls.Add(box);

            rep.Tick += delegate { rep.Interval = 55; Step(repDir); };
        }

        int Clamp(int v) { return v < min ? min : v > max ? max : v; }

        public int Value { get { Commit(); return val; } }

        public void FocusBox() { box.Focus(); box.SelectAll(); }

        void Commit()
        {
            int v;
            if (int.TryParse(box.Text, NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) val = Clamp(v);
            box.Text = val.ToString(CultureInfo.InvariantCulture);
        }

        void Step(int d)
        {
            Commit();
            int step = (ModifierKeys & Keys.Shift) != 0 ? 5 : 1;
            val = Clamp(val + d * step);
            box.Text = val.ToString(CultureInfo.InvariantCulture);
            box.SelectionStart = box.Text.Length;
        }

        int Part(Point p)
        {
            if (p.X < Height) return -1;
            if (p.X > Width - Height) return 1;
            return 0;
        }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int th = box.PreferredHeight;
            box.Bounds = new Rectangle(Height, (Height - th) / 2, Width - 2 * Height, th);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int p = Part(e.Location);
            if (p != hot) { hot = p; Cursor = p != 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = 0; rep.Stop(); Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            int p = Part(e.Location);
            if (p == 0) return;
            Step(p);
            repDir = p;
            rep.Interval = 420;
            rep.Start();
        }

        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); rep.Stop(); }

        protected override void OnMouseWheel(MouseEventArgs e) { base.OnMouseWheel(e); Step(e.Delta > 0 ? 1 : -1); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(BackColor);
            float h = Height;
            Gfx.FillRound(g, new RectangleF(0, 0, Width - 1, h - 1), 8 * h / 32f, Pal.Surface);
            var lr = new RectangleF(0, 0, h, h);
            var rr = new RectangleF(Width - h, 0, h, h);
            if (hot != 0)
            {
                var hr = hot < 0 ? lr : rr;
                hr.Inflate(-4 * h / 32f, -4 * h / 32f);
                Gfx.FillRound(g, hr, 6 * h / 32f, Pal.SurfaceHover);
            }
            Gfx.Glyph(g, "−", glyphFont, hot < 0 ? Pal.Text : Pal.Muted, lr);
            Gfx.Glyph(g, "+", glyphFont, hot > 0 ? Pal.Text : Pal.Muted, rr);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { rep.Dispose(); glyphFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
