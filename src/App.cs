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
[assembly: System.Reflection.AssemblyVersion("1.4.0.0")]
[assembly: System.Reflection.AssemblyFileVersion("1.4.0.0")]

namespace FocusTimer
{
    static class Program
    {
        public static int WM_SHOWME, WM_QUITAPP;
        public static bool JustUpdated;
        const string MutexName = "Local\\FocusTimer.SingleInstance.7f3a";

        // Command line:
        //   --quit              ask a running Focus Timer to exit (its session is saved)
        //   --uninstall [--quiet]   remove the per-user install (used by Settings > Apps)
        //   --wait <pid>        start once that process has exited (used for restarts)
        //   --updated           show the "updated" note after an update restart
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
            WM_QUITAPP = Native.RegisterWindowMessage("FocusTimer.Quit.7f3a");
            var a = new List<string>(args);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (a.Contains("--quit")) { QuitRunning(8000); return; }
            if (a.Contains("--uninstall")) { Uninstall(a.Contains("--quiet")); return; }
            int wi = a.IndexOf("--wait"), pid;
            if (wi >= 0 && wi + 1 < a.Count && int.TryParse(a[wi + 1], out pid))
                try { System.Diagnostics.Process.GetProcessById(pid).WaitForExit(15000); } catch { }
            JustUpdated = a.Contains("--updated");

            bool created;
            using (var mtx = new System.Threading.Mutex(true, MutexName, out created))
            {
                if (!created)
                {
                    // Already running: ask the existing instance to show itself.
                    PostToRunning(WM_SHOWME);
                    return;
                }
                Updater.CleanUp(Application.ExecutablePath);
                if (OfferInstall()) return; // the installed copy starts instead
                Application.Run(new TimerForm());
                GC.KeepAlive(mtx);
            }
        }

        // First run of a downloaded exe: offer a per-user install. Asked once.
        static bool OfferInstall()
        {
            if (Installer.IsInstalledCopy || Installer.IsInstalled) return false;
            var s = Settings.Load();
            if (s.InstallPrompted) return false;
            bool install, startup, updates;
            using (var d = new InstallDialog())
            {
                install = d.ShowDialog() == DialogResult.Yes;
                startup = d.Startup.Checked;
                updates = d.Updates.Checked;
            }
            s.InstallPrompted = true;
            s.CheckUpdates = updates;
            s.Save();
            if (!install) return false;
            try { Installer.Install(startup); }
            catch (Exception ex)
            {
                MessageBox.Show("Focus Timer couldn't be installed:\n" + ex.Message + "\n\nIt will run from here instead.", "Focus Timer",
                    MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return false;
            }
            try { System.Diagnostics.Process.Start(Installer.ExePath, "--wait " + System.Diagnostics.Process.GetCurrentProcess().Id); }
            catch { return false; }
            return true;
        }

        // Asks a running copy to exit gracefully, then waits until it has.
        // The timer window is owned (ShowInTaskbar = false), and HWND_BROADCAST skips owned windows,
        // so find it by the property it sets on itself and post to it directly.
        public const string WindowTag = "FocusTimer.Window.7f3a";

        static void PostToRunning(int msg)
        {
            Native.EnumWindows((h, l) =>
            {
                if (Native.GetProp(h, WindowTag) != IntPtr.Zero) Native.PostMessage(h, msg, IntPtr.Zero, IntPtr.Zero);
                return true;
            }, IntPtr.Zero);
        }

        static void QuitRunning(int ms)
        {
            PostToRunning(WM_QUITAPP);
            var sw = System.Diagnostics.Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                try { using (System.Threading.Mutex.OpenExisting(MutexName)) { } }
                catch { return; } // no instance left
                System.Threading.Thread.Sleep(100);
            }
        }

        static void Uninstall(bool quiet)
        {
            if (!quiet && MessageBox.Show("Uninstall Focus Timer?", "Focus Timer", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                return;
            bool removeData = !quiet && MessageBox.Show(
                "Also delete your settings, task queue and history?\n\n" + Settings.Dir, "Focus Timer",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
            QuitRunning(8000);
            Installer.Uninstall(removeData);
            if (!quiet) MessageBox.Show("Focus Timer has been uninstalled.", "Focus Timer", MessageBoxButtons.OK, MessageBoxIcon.Information);
            Installer.ScheduleFolderRemoval();
        }
    }

    // ------------------------------------------------------------------ native
    static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern int RegisterWindowMessage(string s);
        [DllImport("user32.dll")] public static extern bool PostMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        public delegate bool EnumWindowsProc(IntPtr h, IntPtr l);
        [DllImport("user32.dll")] public static extern bool EnumWindows(EnumWindowsProc cb, IntPtr l);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr GetProp(IntPtr h, string name);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern bool SetProp(IntPtr h, string name, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] public static extern IntPtr RemoveProp(IntPtr h, string name);
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr h, int id, uint mods, uint vk);
        [DllImport("user32.dll")] public static extern bool UnregisterHotKey(IntPtr h, int id);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int msg, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attr, ref int val, int size);
        [DllImport("kernel32.dll")] public static extern bool SetProcessWorkingSetSize(IntPtr p, IntPtr min, IntPtr max);
        [DllImport("kernel32.dll")] public static extern IntPtr GetCurrentProcess();
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)] public static extern bool PlaySound(string file, IntPtr mod, uint flags);

        [DllImport("user32.dll")] public static extern IntPtr GetDC(IntPtr h);
        [DllImport("user32.dll")] public static extern int ReleaseDC(IntPtr h, IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] public static extern IntPtr SelectObject(IntPtr dc, IntPtr o);
        [DllImport("gdi32.dll")] public static extern bool DeleteObject(IntPtr o);
        [DllImport("gdi32.dll")] public static extern IntPtr CreateDIBSection(IntPtr dc, ref BITMAPINFOHEADER bi, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("user32.dll")] public static extern bool UpdateLayeredWindow(IntPtr h, IntPtr dst, ref POINT ptDst, ref SIZE size, IntPtr src, ref POINT ptSrc, int key, ref BLENDFUNCTION blend, int flags);

        [StructLayout(LayoutKind.Sequential)] public struct POINT { public int X, Y; public POINT(int x, int y) { X = x; Y = y; } }
        [StructLayout(LayoutKind.Sequential)] public struct SIZE { public int CX, CY; public SIZE(int x, int y) { CX = x; CY = y; } }
        [StructLayout(LayoutKind.Sequential, Pack = 1)] public struct BLENDFUNCTION { public byte BlendOp, BlendFlags, SourceConstantAlpha, AlphaFormat; }
        [StructLayout(LayoutKind.Sequential)]
        public struct BITMAPINFOHEADER
        {
            public int biSize, biWidth, biHeight;
            public short biPlanes, biBitCount;
            public int biCompression, biSizeImage, biXPelsPerMeter, biYPelsPerMeter, biClrUsed, biClrImportant;
        }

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

        [StructLayout(LayoutKind.Sequential)] struct LASTINPUTINFO { public uint cbSize, dwTime; }
        [DllImport("user32.dll")] static extern bool GetLastInputInfo(ref LASTINPUTINFO info);

        // Seconds since the last keyboard or mouse input anywhere in the session.
        public static double IdleSeconds()
        {
            var i = new LASTINPUTINFO { cbSize = 8 };
            if (!GetLastInputInfo(ref i)) return 0;
            return unchecked((uint)Environment.TickCount - i.dwTime) / 1000.0;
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
}
