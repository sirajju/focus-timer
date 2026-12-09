using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Windows.Forms;

namespace FocusTimer
{
    // Custom-drawn dialog controls. They use the fixed dark chrome (Ui).

    class Toggle : Control
    {
        bool on;
        public Color Accent = Pal.Accent(0);
        public event EventHandler Changed;

        public bool Checked { get { return on; } set { on = value; Invalidate(); } }

        public Toggle()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Size = new Size(38, 20);
            Cursor = Cursors.Hand;
            BackColor = Ui.Bg;
            TabStop = true;
        }

        public void Flip()
        {
            Checked = !on;
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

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
            Gfx.FillRound(g, r, r.Height / 2, on ? Accent : Ui.SurfaceHover);
            if (Focused)
                using (var p = new Pen(Color.FromArgb(120, Ui.Text), 1f))
                using (var path = Gfx.Round(r, r.Height / 2))
                    g.DrawPath(p, path);
            float d = r.Height - 6 * s;
            float x = on ? r.Right - 3 * s - d : r.X + 3 * s;
            using (var b = new SolidBrush(on ? Pal.On(Accent) : Ui.Muted)) g.FillEllipse(b, x, r.Y + 3 * s, d, d);
        }
    }

    class Swatch : Control
    {
        public bool Selected, Plus, Outline;
        Color c;

        public Color Color { get { return c; } set { c = value; Invalidate(); } }

        public Swatch(Color color)
        {
            c = color;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Ui.Bg;
            Cursor = Cursors.Hand;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(BackColor);
            float s = Width / 24f;
            if (Selected)
                using (var p = new Pen(Ui.Text, 2f * s))
                    g.DrawEllipse(p, 1.5f * s, 1.5f * s, Width - 3f * s - 1, Height - 3f * s - 1);
            float inset = (Selected ? 5f : 3f) * s;
            using (var b = new SolidBrush(c)) g.FillEllipse(b, inset, inset, Width - 2 * inset - 1, Height - 2 * inset - 1);
            if (Outline) // dark colours would vanish against the dialog
                using (var p = new Pen(Color.FromArgb(110, 110, 128), 1f))
                    g.DrawEllipse(p, inset, inset, Width - 2 * inset - 1, Height - 2 * inset - 1);
            if (Plus)
            {
                // custom colour: a small "+" on top
                float cx = Width / 2f - 0.5f, cy = Height / 2f - 0.5f, a = 4f * s;
                using (var p = new Pen(Pal.On(c), 1.6f * s))
                {
                    g.DrawLine(p, cx - a, cy, cx + a, cy);
                    g.DrawLine(p, cx, cy - a, cx, cy + a);
                }
            }
        }
    }

    // A row of mutually exclusive options, e.g. Small | Normal | Large.
    class Segmented : Control
    {
        readonly string[] items;
        int index, hot = -1;
        public Color Accent = Pal.Accent(0);
        public event EventHandler Changed;

        public int Index
        {
            get { return index; }
            set { index = Math.Max(0, Math.Min(items.Length - 1, value)); Invalidate(); }
        }

        public Segmented(string[] items, int index)
        {
            this.items = items;
            this.index = Math.Max(0, Math.Min(items.Length - 1, index));
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Ui.Bg;
            Size = new Size(240, 30);
            Cursor = Cursors.Hand;
            TabStop = true;
            Font = new Font("Segoe UI", 8.5f);
        }

        int ItemAt(int x) { return Math.Max(0, Math.Min(items.Length - 1, (int)(x * items.Length / (float)Width))); }

        void Select(int i)
        {
            if (i == index) return;
            index = i;
            Invalidate();
            if (Changed != null) Changed(this, EventArgs.Empty);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            int h = ItemAt(e.X);
            if (h != hot) { hot = h; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hot = -1; Invalidate(); }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            if (e.Button != MouseButtons.Left) return;
            Focus();
            Select(ItemAt(e.X));
        }

        protected override bool IsInputKey(Keys keyData)
        {
            return keyData == Keys.Left || keyData == Keys.Right || base.IsInputKey(keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.KeyCode == Keys.Left) Select(Math.Max(0, index - 1));
            else if (e.KeyCode == Keys.Right) Select(Math.Min(items.Length - 1, index + 1));
        }

        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            var g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.AntiAliasGridFit;
            g.Clear(BackColor);
            float s = Height / 30f;
            var outer = new RectangleF(0, 0, Width - 1, Height - 1);
            Gfx.FillRound(g, outer, 8 * s, Ui.Surface);
            if (Focused)
                using (var p = new Pen(Color.FromArgb(90, Ui.Text), 1f))
                using (var path = Gfx.Round(outer, 8 * s))
                    g.DrawPath(p, path);
            float segW = (Width - 1) / (float)items.Length;
            using (var sf = new StringFormat { Alignment = StringAlignment.Center, LineAlignment = StringAlignment.Center, Trimming = StringTrimming.EllipsisCharacter })
            {
                sf.FormatFlags |= StringFormatFlags.NoWrap;
                for (int i = 0; i < items.Length; i++)
                {
                    var r = new RectangleF(i * segW, 0, segW, Height - 1);
                    var inner = RectangleF.Inflate(r, -3 * s, -3 * s);
                    Color fg = Ui.Muted;
                    if (i == index) { Gfx.FillRound(g, inner, 6 * s, Accent); fg = Pal.On(Accent); }
                    else if (i == hot) { Gfx.FillRound(g, inner, 6 * s, Ui.SurfaceHover); fg = Ui.Text; }
                    using (var b = new SolidBrush(fg)) g.DrawString(items[i], Font, b, r, sf);
                }
            }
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
            BackColor = Ui.Bg;
            Size = new Size(120, 32);

            box.BorderStyle = BorderStyle.None;
            box.BackColor = Ui.Surface;
            box.ForeColor = Ui.Text;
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
            Gfx.FillRound(g, new RectangleF(0, 0, Width - 1, h - 1), 8 * h / 32f, Ui.Surface);
            var lr = new RectangleF(0, 0, h, h);
            var rr = new RectangleF(Width - h, 0, h, h);
            if (hot != 0)
            {
                var hr = hot < 0 ? lr : rr;
                hr.Inflate(-4 * h / 32f, -4 * h / 32f);
                Gfx.FillRound(g, hr, 6 * h / 32f, Ui.SurfaceHover);
            }
            Gfx.Glyph(g, "−", glyphFont, hot < 0 ? Ui.Text : Ui.Muted, lr);
            Gfx.Glyph(g, "+", glyphFont, hot > 0 ? Ui.Text : Ui.Muted, rr);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { rep.Dispose(); glyphFont.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
