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

namespace FocusTimer
{
    // ------------------------------------------------------------------ celebration
    // A shaded, pseudo-3D mascot that pops up from the bottom-centre of the screen when time is up.
    // It's a per-pixel-alpha layered window that only exists for a few seconds, so idle RAM is unaffected.
    class Celebration : Form
    {
        const float DW = 360, DH = 400, Life = 6.8f, ExitLen = 0.6f;
        const float Ground = 390, R = 58, CX = 262;
        static Celebration current;

        readonly float k;
        readonly int pw, ph;
        readonly Color body;
        readonly string title, sub;
        readonly System.Diagnostics.Stopwatch clock = new System.Diagnostics.Stopwatch();
        readonly Timer frame = new Timer();
        readonly List<Piece> confetti = new List<Piece>();
        readonly Random rnd = new Random();
        readonly Font fTitle = new Font("Segoe UI Semibold", 13f), fSub = new Font("Segoe UI", 9.5f);
        IntPtr screenDC, memDC, hbmp, oldObj;
        Bitmap canvas;
        bool burst, closing;
        double lastT, exitAt = -1;
        float headX = CX, headY = 260;

        class Piece
        {
            public float x, y, vx, vy, rot, vrot, flip, vflip, w, h, phase;
            public Color c;
            public bool round;
        }

        public static void Play(Screen screen, Color body, string title, string sub, float k)
        {
            if (current != null && !current.IsDisposed) current.Close();
            current = new Celebration(screen.WorkingArea, body, title, sub, k);
            current.Show();
        }

        Celebration(Rectangle wa, Color body, string title, string sub, float k)
        {
            this.k = k;
            this.body = body;
            this.title = title;
            this.sub = sub;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            TopMost = true;
            Text = "Focus Timer Celebration";
            Cursor = Cursors.Hand;
            pw = (int)(DW * k);
            ph = (int)(DH * k);
            // Bottom-centre: Windows toasts live in the bottom-right corner, so stay clear of them.
            Bounds = new Rectangle(wa.Left + (wa.Width - pw) / 2, wa.Bottom - ph, pw, ph);
            frame.Interval = 15;
            frame.Tick += delegate { Advance(clock.Elapsed.TotalSeconds); };
        }

        protected override CreateParams CreateParams
        {
            get
            {
                var cp = base.CreateParams;
                cp.ExStyle |= 0x80000 | 0x80 | 0x08000000 | 0x8; // LAYERED | TOOLWINDOW | NOACTIVATE | TOPMOST
                return cp;
            }
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            screenDC = Native.GetDC(IntPtr.Zero);
            memDC = Native.CreateCompatibleDC(screenDC);
            var bi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = pw, biHeight = -ph, biPlanes = 1, biBitCount = 32 };
            IntPtr bits;
            hbmp = Native.CreateDIBSection(screenDC, ref bi, 0, out bits, IntPtr.Zero, 0);
            oldObj = Native.SelectObject(memDC, hbmp);
            canvas = new Bitmap(pw, ph, pw * 4, PixelFormat.Format32bppPArgb, bits);
            Render(0);
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            clock.Start();
            frame.Start();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            double t = clock.Elapsed.TotalSeconds;
            if (exitAt < 0 && t < ExitStart) exitAt = Math.Max(t, 0.8);
        }

        double ExitStart { get { return exitAt >= 0 ? exitAt : Life - ExitLen; } }

        // Advances the simulation to time t (seconds since start) and draws a frame.
        void Advance(double t)
        {
            if (closing) return;
            float dt = (float)Math.Max(0, Math.Min(0.05, t - lastT));
            lastT = t;
            if (!burst && t >= 0.42) { burst = true; SpawnConfetti(); }
            for (int i = confetti.Count - 1; i >= 0; i--)
            {
                var p = confetti[i];
                p.vy += 820f * dt;
                if (p.vy > 230f) p.vy = 230f;
                p.vx *= (1f - 1.1f * dt);
                if (p.vy > 0) p.vx += (float)Math.Sin(t * 6 + p.phase) * 60f * dt;
                p.x += p.vx * dt;
                p.y += p.vy * dt;
                p.rot += p.vrot * dt;
                p.flip += p.vflip * dt;
                if (p.y > DH + 20) confetti.RemoveAt(i);
            }
            if (t >= ExitStart + ExitLen) { closing = true; Close(); return; }
            Render(t);
        }

        void SpawnConfetti()
        {
            Color[] cols =
            {
                Pal.Accents[0], Pal.Accents[1], Pal.Accents[2], Pal.Accents[3], Pal.Accents[4],
                Pal.Break, Color.FromArgb(255, 214, 90), body,
            };
            for (int i = 0; i < 90; i++)
            {
                double a = (-90 + (rnd.NextDouble() * 2 - 1) * 70) * Math.PI / 180;
                float sp = 260 + (float)rnd.NextDouble() * 300;
                confetti.Add(new Piece
                {
                    x = headX + (float)(rnd.NextDouble() * 30 - 15),
                    y = headY,
                    vx = (float)Math.Cos(a) * sp,
                    vy = (float)Math.Sin(a) * sp,
                    rot = (float)rnd.NextDouble() * 360,
                    vrot = (float)(rnd.NextDouble() * 2 - 1) * 540,
                    flip = (float)rnd.NextDouble() * 6.28f,
                    vflip = 4 + (float)rnd.NextDouble() * 10,
                    w = 5 + (float)rnd.NextDouble() * 5,
                    h = 8 + (float)rnd.NextDouble() * 6,
                    phase = (float)rnd.NextDouble() * 6.28f,
                    c = cols[rnd.Next(cols.Length)],
                    round = rnd.NextDouble() < 0.25,
                });
            }
        }

        static float Clamp01(double v) { return (float)(v < 0 ? 0 : v > 1 ? 1 : v); }
        static float OutBack(float x) { const float c1 = 1.70158f, c3 = c1 + 1; float m = x - 1; return 1 + c3 * m * m * m + c1 * m * m; }
        static float InBack(float x) { const float c1 = 1.70158f, c3 = c1 + 1; return c3 * x * x * x - c1 * x * x; }

        void Render(double td)
        {
            float t = (float)td;
            float exitE = Clamp01((td - ExitStart) / ExitLen);

            // ---- choreography
            float enter = Clamp01(t / 0.7f);
            float yoff = (1 - OutBack(enter)) * 250;
            float sx = 1, sy = 1 + 0.14f * (1 - enter);
            float settle = t - 0.7f;
            if (settle > 0)
            {
                float sq = 0.10f * (float)(Math.Exp(-5 * settle) * Math.Sin(18 * settle));
                sx += sq; sy -= sq;
            }
            float hop = 0;
            bool happy = false;
            if (t > 1.4f && t < 2.6f)
            {
                float p = ((t - 1.4f) % 0.6f) / 0.6f;
                float s = (float)Math.Sin(p * Math.PI);
                hop = s * 38;
                sy += 0.08f * s; sx -= 0.06f * s;
                happy = true;
            }
            if (t >= 2.6f && t < 2.8f) happy = true;
            float bob = t > 0.7f ? (float)Math.Sin(t * 3.2) * 3 : 0;
            yoff += InBack(exitE) * 320;
            float wave = (float)Math.Sin(t * 11) * 28;

            float cy = Ground - R * sy - 10 + yoff - hop - bob;
            headX = CX; headY = cy - R * sy;

            using (var g = Graphics.FromImage(canvas))
            {
                g.Clear(Color.Transparent);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
                g.ScaleTransform(k, k);

                DrawShadow(g, enter * (1 - exitE), hop);
                DrawBubble(g, t, exitE);
                DrawMascot(g, CX, cy, sx, sy, t, happy, wave);
                if (t > 0.8f && exitE <= 0) DrawSparkles(g, cy, t);
                DrawConfetti(g);
            }

            byte alpha = (byte)(255 * (1 - Clamp01((exitE - 0.4f) / 0.6f)));
            Push(alpha);
        }

        void Push(byte alpha)
        {
            if (!IsHandleCreated) return;
            var dst = new Native.POINT(Left, Top);
            var src = new Native.POINT(0, 0);
            var size = new Native.SIZE(pw, ph);
            var blend = new Native.BLENDFUNCTION { BlendOp = 0, BlendFlags = 0, SourceConstantAlpha = alpha, AlphaFormat = 1 };
            Native.UpdateLayeredWindow(Handle, screenDC, ref dst, ref size, memDC, ref src, 0, ref blend, 2);
        }

        void DrawShadow(Graphics g, float vis, float hop)
        {
            if (vis <= 0.01f) return;
            float w = R * 1.7f * (1 - hop / 140f), h = R * 0.34f * (1 - hop / 140f);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(CX - w / 2, Ground - 8 - h / 2, w, h);
                using (var b = new PathGradientBrush(path))
                {
                    b.CenterColor = Color.FromArgb((int)(110 * vis), 0, 0, 0);
                    b.SurroundColors = new[] { Color.FromArgb(0, 0, 0, 0) };
                    g.FillPath(b, path);
                }
            }
        }

        void DrawMascot(Graphics g, float cx, float cy, float sx, float sy, float t, bool happy, float wave)
        {
            float rx = R * sx, ry = R * sy;
            Color dark = Pal.Mix(body, Color.Black, 0.42f);
            Color light = Pal.Mix(body, Color.White, 0.55f);
            Color limb = Pal.Mix(body, Color.Black, 0.2f);

            // feet
            using (var b = new SolidBrush(Pal.Mix(body, Color.Black, 0.5f)))
            {
                g.FillEllipse(b, cx - 0.64f * R, cy + ry - 0.24f * R, 0.5f * R, 0.3f * R);
                g.FillEllipse(b, cx + 0.14f * R, cy + ry - 0.24f * R, 0.5f * R, 0.3f * R);
            }

            // arms (behind the body): left one resting, right one waving
            using (var p = new Pen(limb, 0.27f * R))
            {
                p.StartCap = LineCap.Round;
                p.EndCap = LineCap.Round;
                var ls = new PointF(cx - rx * 0.84f, cy + 0.12f * R);
                g.DrawLine(p, ls, new PointF(ls.X - 0.3f * R, ls.Y + 0.36f * R));
                var rs = new PointF(cx + rx * 0.8f, cy - 0.05f * R);
                double a = (-62 + wave) * Math.PI / 180;
                g.DrawLine(p, rs, new PointF(rs.X + (float)Math.Cos(a) * 0.62f * R, rs.Y + (float)Math.Sin(a) * 0.62f * R));
            }

            // sprout on top (sways)
            var st = g.Save();
            g.TranslateTransform(cx + 0.04f * R, cy - ry + 0.06f * R);
            g.RotateTransform((float)Math.Sin(t * 4.2) * 12);
            using (var p = new Pen(Color.FromArgb(56, 150, 84), 0.08f * R)) { p.EndCap = LineCap.Round; g.DrawLine(p, 0, 0, 0, -0.3f * R); }
            Leaf(g, -0.3f * R, -150, 0.46f * R);
            Leaf(g, -0.3f * R, -30, 0.4f * R);
            g.Restore(st);

            // body: sphere shading via a radial gradient with an off-centre light
            var rect = new RectangleF(cx - rx, cy - ry, 2 * rx, 2 * ry);
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(rect);
                using (var b = new PathGradientBrush(path))
                {
                    b.CenterPoint = new PointF(cx - rx * 0.32f, cy - ry * 0.4f);
                    b.CenterColor = light;
                    b.SurroundColors = new[] { dark };
                    b.FocusScales = new PointF(0.12f, 0.12f);
                    g.FillPath(b, path);
                }
            }
            // bounce light along the bottom edge
            using (var path = new GraphicsPath())
            {
                path.AddEllipse(cx - rx * 0.66f, cy + ry * 0.5f, rx * 1.32f, ry * 0.42f);
                using (var b = new PathGradientBrush(path))
                {
                    b.CenterColor = Color.FromArgb(55, 255, 255, 255);
                    b.SurroundColors = new[] { Color.FromArgb(0, 255, 255, 255) };
                    g.FillPath(b, path);
                }
            }
            // specular highlight
            var hs = g.Save();
            g.TranslateTransform(cx - rx * 0.42f, cy - ry * 0.56f);
            g.RotateTransform(-35);
            using (var b = new SolidBrush(Color.FromArgb(70, 255, 255, 255))) g.FillEllipse(b, -0.3f * R, -0.16f * R, 0.6f * R, 0.32f * R);
            using (var b = new SolidBrush(Color.FromArgb(225, 255, 255, 255))) g.FillEllipse(b, -0.12f * R, -0.065f * R, 0.24f * R, 0.13f * R);
            g.Restore(hs);

            // face
            Color ink = Color.FromArgb(32, 24, 44);
            float ex = 0.32f * rx, ey = cy - 0.04f * ry, ew = 0.19f * R, eh = 0.25f * R;
            bool blink = (t % 2.7f) > 2.56f;
            using (var pen = new Pen(ink, 0.065f * R))
            using (var inkB = new SolidBrush(ink))
            using (var white = new SolidBrush(Color.White))
            {
                pen.StartCap = LineCap.Round;
                pen.EndCap = LineCap.Round;
                for (int s = -1; s <= 1; s += 2)
                {
                    float x = cx + s * ex;
                    if (happy) g.DrawArc(pen, x - ew * 0.62f, ey - eh * 0.2f, ew * 1.24f, eh * 0.7f, 200, 140);
                    else if (blink) g.DrawLine(pen, x - ew * 0.45f, ey, x + ew * 0.45f, ey);
                    else
                    {
                        g.FillEllipse(inkB, x - ew / 2, ey - eh / 2, ew, eh);
                        g.FillEllipse(white, x - ew * 0.26f, ey - eh * 0.34f, ew * 0.44f, ew * 0.44f);
                        g.FillEllipse(white, x + ew * 0.08f, ey + eh * 0.12f, ew * 0.2f, ew * 0.2f);
                    }
                }
            }
            using (var cheek = new SolidBrush(Color.FromArgb(120, 255, 120, 150)))
            {
                g.FillEllipse(cheek, cx - 0.56f * rx - 0.13f * R, ey + 0.16f * R, 0.26f * R, 0.13f * R);
                g.FillEllipse(cheek, cx + 0.56f * rx - 0.13f * R, ey + 0.16f * R, 0.26f * R, 0.13f * R);
            }
            // open smile with tongue
            var mr = new RectangleF(cx - 0.17f * R, ey + 0.1f * R - 0.13f * R, 0.34f * R, 0.3f * R);
            using (var mouth = new GraphicsPath())
            {
                mouth.AddArc(mr, 0, 180);
                mouth.CloseFigure();
                using (var b = new SolidBrush(Color.FromArgb(96, 22, 44))) g.FillPath(b, mouth);
                var clip = g.Save();
                g.SetClip(mouth);
                using (var b = new SolidBrush(Color.FromArgb(255, 120, 140))) g.FillEllipse(b, cx - 0.12f * R, mr.Y + mr.Height * 0.62f, 0.24f * R, 0.2f * R);
                g.Restore(clip);
            }
        }

        static void Leaf(Graphics g, float y, float angle, float len)
        {
            var st = g.Save();
            g.TranslateTransform(0, y);
            g.RotateTransform(angle);
            var r = new RectangleF(0, -len * 0.24f, len, len * 0.48f);
            using (var b = new LinearGradientBrush(new PointF(0, r.Top - 0.5f), new PointF(0, r.Bottom + 0.5f), Color.FromArgb(130, 226, 140), Color.FromArgb(46, 140, 76)))
                g.FillEllipse(b, r);
            using (var p = new Pen(Color.FromArgb(90, 30, 90, 50), len * 0.04f)) g.DrawLine(p, len * 0.1f, 0, len * 0.85f, 0);
            g.Restore(st);
        }

        void DrawSparkles(Graphics g, float cy, float t)
        {
            float[,] pos = { { -1.25f, -0.9f }, { 1.3f, -1.1f }, { 1.55f, 0.1f }, { -1.45f, 0.25f } };
            using (var b = new SolidBrush(Color.FromArgb(255, 222, 110)))
            {
                for (int i = 0; i < 4; i++)
                {
                    float s = (float)Math.Sin(t * 4 + i * 1.7);
                    if (s <= 0) continue;
                    Star(g, b, CX + pos[i, 0] * R, cy + pos[i, 1] * R, 9 * s);
                }
            }
        }

        static void Star(Graphics g, Brush b, float x, float y, float r)
        {
            var pts = new PointF[8];
            for (int i = 0; i < 8; i++)
            {
                double a = i * Math.PI / 4 - Math.PI / 2;
                float rr = (i % 2 == 0) ? r : r * 0.3f;
                pts[i] = new PointF(x + (float)Math.Cos(a) * rr, y + (float)Math.Sin(a) * rr);
            }
            g.FillPolygon(b, pts);
        }

        void DrawConfetti(Graphics g)
        {
            foreach (var p in confetti)
            {
                var st = g.Save();
                g.TranslateTransform(p.x, p.y);
                g.RotateTransform(p.rot);
                float c = (float)Math.Cos(p.flip);
                g.ScaleTransform(1f, Math.Max(0.12f, Math.Abs(c)));   // 3D flip
                using (var b = new SolidBrush(c > 0 ? p.c : Pal.Mix(p.c, Color.Black, 0.3f)))
                {
                    if (p.round) g.FillEllipse(b, -p.w / 2, -p.w / 2, p.w, p.w);
                    else g.FillRectangle(b, -p.w / 2, -p.h / 2, p.w, p.h);
                }
                g.Restore(st);
            }
        }

        void DrawBubble(Graphics g, float t, float exitE)
        {
            float b = Clamp01((t - 0.75f) / 0.35f) * (1 - Clamp01(exitE * 2.5f));
            if (b <= 0) return;
            float sc = OutBack(Clamp01((t - 0.75f) / 0.35f));
            var anchor = new PointF(214, 176);
            var st = g.Save();
            g.TranslateTransform(anchor.X, anchor.Y);
            g.ScaleTransform(sc, sc);
            g.TranslateTransform(-anchor.X, -anchor.Y);
            int a = (int)(255 * b);
            var br = new RectangleF(10, 58, 262, 88);
            using (var shadow = Gfx.Round(new RectangleF(br.X, br.Y + 4, br.Width, br.Height), 18))
            using (var sb = new SolidBrush(Color.FromArgb(a * 45 / 255, 0, 0, 0)))
                g.FillPath(sb, shadow);
            using (var path = Gfx.Round(br, 18))
            using (var fill = new SolidBrush(Color.FromArgb(a, 250, 250, 253)))
            {
                g.FillPath(fill, path);
                g.FillPolygon(fill, new[] { new PointF(178, br.Bottom - 2), new PointF(208, br.Bottom - 2), anchor });
            }
            using (var accent = new SolidBrush(Color.FromArgb(a, body)))
                g.FillEllipse(accent, br.X + 18, br.Y + 22, 8, 8);
            using (var tb = new SolidBrush(Color.FromArgb(a, 28, 28, 38)))
                g.DrawString(title, fTitle, tb, br.X + 32, br.Y + 12);
            using (var sbr = new SolidBrush(Color.FromArgb(a, 92, 92, 110)))
            using (var sf = new StringFormat { Trimming = StringTrimming.EllipsisWord })
                g.DrawString(sub, fSub, sbr, new RectangleF(br.X + 18, br.Y + 42, br.Width - 34, 40), sf);
            g.Restore(st);
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            frame.Stop();
            frame.Dispose();
            if (canvas != null) canvas.Dispose();
            if (memDC != IntPtr.Zero)
            {
                Native.SelectObject(memDC, oldObj);
                Native.DeleteDC(memDC);
            }
            if (hbmp != IntPtr.Zero) Native.DeleteObject(hbmp);
            if (screenDC != IntPtr.Zero) Native.ReleaseDC(IntPtr.Zero, screenDC);
            fTitle.Dispose();
            fSub.Dispose();
            if (current == this) current = null;
            base.OnFormClosed(e);
            Native.TrimMemory();
        }
    }
}
