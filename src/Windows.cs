using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace FocusTimer
{
    // ------------------------------------------------------------------ first-run install prompt
    class InstallDialog : DarkDialog
    {
        public readonly Toggle Startup, Updates;

        public InstallDialog()
        {
            const int W = 420;
            Color acc = Pal.Accent(0);
            SuspendLayout();
            Text = "Focus Timer";
            Lbl("Install Focus Timer?", 20, 18, Ui.Text, 12f, true);
            Lbl("Installs for your Windows account only, no admin rights needed:", 20, 52, Ui.Muted, 9f, false);
            Lbl("a Start menu entry, and an uninstall entry in Settings > Apps.", 20, 70, Ui.Muted, 9f, false);

            int y = 104;
            Startup = Row("Launch when Windows starts", true, ref y, W, acc);
            Updates = Row("Install updates automatically", true, ref y, W, acc);
            Lbl("Checks github.com every few hours; installs when the timer is idle.", 20, y - 6, Ui.Dim, 8f, false);
            Lbl("Nothing about you or your tasks is sent. Change it in Settings.", 20, y + 10, Ui.Dim, 8f, false);
            y += 42;

            var run = Btn("Just run it", false, acc, W - 20 - 110 - 8 - 110, y, 110);
            var inst = Btn("Install", true, acc, W - 20 - 110, y, 110);
            run.DialogResult = DialogResult.No;
            inst.DialogResult = DialogResult.Yes;
            AcceptButton = inst;
            CancelButton = run;
            ClientSize = new Size(W, y + 32 + 18);
            ResumeLayout(false);
            PerformLayout();
        }

        Toggle Row(string text, bool on, ref int y, int W, Color acc)
        {
            var tg = new Toggle { Location = new Point(W - 20 - 38, y + 1), Checked = on, Accent = acc };
            var l = Lbl(text, 20, y, Ui.Text, 9f, false);
            l.Cursor = Cursors.Hand;
            l.Click += delegate { tg.Flip(); };
            Controls.Add(tg);
            y += 32;
            return tg;
        }
    }

    // ------------------------------------------------------------------ task queue
    // Edits a copy; the caller takes CurrentTask/Items only when the dialog returns OK.
    class TasksForm : DarkDialog
    {
        const int W = 420;
        public readonly List<string> Items;
        public string CurrentTask { get { return current.Text.Trim(); } }
        readonly TextBox current, add;
        readonly ListBox list;
        readonly Color acc;

        public TasksForm(string currentTask, IEnumerable<string> queue, Color accent)
        {
            acc = accent;
            Items = new List<string>(queue);
            SuspendLayout();
            Text = "Task queue";

            Lbl("NOW", 18, 16, Ui.Dim, 7.5f, true);
            current = Box(20, 38, W - 40, currentTask);

            Lbl("UP NEXT", 18, 80, Ui.Dim, 7.5f, true);
            list = new ListBox
            {
                Location = new Point(20, 102), Size = new Size(W - 40, 196),
                BorderStyle = BorderStyle.None, BackColor = Ui.Surface, ForeColor = Ui.Text,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 28, IntegralHeight = false,
            };
            list.DrawItem += DrawItem;
            list.KeyDown += (s, e) =>
            {
                if (e.KeyCode == Keys.Delete) { Remove(); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.Up) { MoveItem(-1); e.Handled = true; }
                else if (e.Control && e.KeyCode == Keys.Down) { MoveItem(1); e.Handled = true; }
            };
            list.DoubleClick += delegate { StartSelected(); };
            Controls.Add(list);

            add = Box(20, 310, W - 40 - 84 - 8, "");
            add.KeyDown += (s, e) => { if (e.KeyCode == Keys.Enter) { e.SuppressKeyPress = true; AddTask(); } };
            var addBtn = Btn("Add", false, acc, W - 20 - 84, 306, 84);
            addBtn.Click += delegate { AddTask(); };

            int by = 350, bw = 86;
            Btn("Up", false, acc, 20, by, 60).Click += delegate { MoveItem(-1); };
            Btn("Down", false, acc, 86, by, 60).Click += delegate { MoveItem(1); };
            Btn("Remove", false, acc, 152, by, 76).Click += delegate { Remove(); };
            Btn("Start now", false, acc, W - 20 - 120, by, 120).Click += delegate { StartSelected(); };

            Lbl("Mark a task done with the ✓ on the timer (or C): the next one moves up.", 20, 394, Ui.Dim, 8f, false);
            Controls.Add(new Panel { Location = new Point(0, 420), Size = new Size(W, 1), BackColor = Ui.Border });
            var cancel = Btn("Cancel", false, acc, W - 20 - bw - 8 - bw, 436, bw);
            var ok = Btn("Done", true, acc, W - 20 - bw, 436, bw);
            cancel.DialogResult = DialogResult.Cancel;
            ok.DialogResult = DialogResult.OK;
            CancelButton = cancel;
            ClientSize = new Size(W, 436 + 32 + 18);
            ResumeLayout(false);
            PerformLayout();
            Reload(-1);
        }

        TextBox Box(int x, int y, int w, string text)
        {
            var host = new Panel { Location = new Point(x, y), Size = new Size(w, 28), BackColor = Ui.Surface };
            var tb = new TextBox
            {
                BorderStyle = BorderStyle.None, BackColor = Ui.Surface, ForeColor = Ui.Text,
                Location = new Point(8, 6), Width = w - 16, Text = text, MaxLength = 90,
            };
            host.Controls.Add(tb);
            Controls.Add(host);
            return tb;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            add.Focus();
        }

        void DrawItem(object sender, DrawItemEventArgs e)
        {
            if (e.Index < 0) return;
            bool sel = (e.State & DrawItemState.Selected) != 0;
            using (var b = new SolidBrush(sel ? Ui.SurfaceHover : Ui.Surface)) e.Graphics.FillRectangle(b, e.Bounds);
            if (sel) using (var b = new SolidBrush(acc)) e.Graphics.FillRectangle(b, e.Bounds.X, e.Bounds.Y + 6, 3, e.Bounds.Height - 12);
            var r = new Rectangle(e.Bounds.X + 12, e.Bounds.Y, e.Bounds.Width - 20, e.Bounds.Height);
            TextRenderer.DrawText(e.Graphics, (e.Index + 1) + ".", Font, new Rectangle(r.X, r.Y, 24, r.Height), Ui.Dim,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left);
            TextRenderer.DrawText(e.Graphics, Items[e.Index], Font, new Rectangle(r.X + 24, r.Y, r.Width - 24, r.Height), Ui.Text,
                TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }

        void Reload(int select)
        {
            list.BeginUpdate();
            list.Items.Clear();
            foreach (var t in Items) list.Items.Add(t);
            if (select >= 0 && select < list.Items.Count) list.SelectedIndex = select;
            list.EndUpdate();
        }

        void AddTask()
        {
            string t = add.Text.Trim();
            if (t.Length == 0) return;
            Items.Add(t);
            add.Text = "";
            Reload(Items.Count - 1);
        }

        void MoveItem(int d)
        {
            int i = list.SelectedIndex, j = i + d;
            if (i < 0 || j < 0 || j >= Items.Count) return;
            string t = Items[i]; Items[i] = Items[j]; Items[j] = t;
            Reload(j);
        }

        void Remove()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            Items.RemoveAt(i);
            Reload(Math.Min(i, Items.Count - 1));
        }

        // The selected task becomes current; the current one goes back to the front of the queue.
        void StartSelected()
        {
            int i = list.SelectedIndex;
            if (i < 0) return;
            string next = Items[i];
            Items.RemoveAt(i);
            if (CurrentTask.Length > 0) Items.Insert(0, CurrentTask);
            current.Text = next;
            Reload(-1);
        }
    }

    // ------------------------------------------------------------------ history + streaks
    class Canvas : Panel
    {
        public Canvas()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        }
    }

    class HistoryForm : DarkDialog
    {
        const int W = 480;
        readonly History h;
        readonly Color acc;
        readonly Font fBig = new Font("Segoe UI Semibold", 17f), fCap = new Font("Segoe UI", 8f), fSec = new Font("Segoe UI", 7.5f, FontStyle.Bold),
                      fRow = new Font("Segoe UI", 9f), fTiny = new Font("Segoe UI", 7f);

        public HistoryForm(History history, Color accent)
        {
            h = history;
            acc = accent;
            SuspendLayout();
            Text = "History & streaks";
            var c = new Canvas { Location = new Point(0, 0), Size = new Size(W, 566), BackColor = Ui.Bg };
            c.Paint += (s, e) => PaintAll(e.Graphics);
            Controls.Add(c);
            Controls.Add(new Panel { Location = new Point(0, 566), Size = new Size(W, 1), BackColor = Ui.Border });
            var open = Btn("Open data folder", false, acc, 20, 582, 140);
            open.Click += delegate { try { Process.Start("explorer.exe", "\"" + Settings.Dir + "\""); } catch { } };
            var export = Btn("Export CSV...", false, acc, 168, 582, 120);
            export.Click += delegate { ExportCsv(); };
            var ok = Btn("Close", true, acc, W - 20 - 90, 582, 90);
            ok.DialogResult = DialogResult.OK;
            AcceptButton = ok;
            CancelButton = ok;
            ClientSize = new Size(W, 582 + 32 + 18);
            ResumeLayout(false);
            PerformLayout();
        }

        void ExportCsv()
        {
            using (var sd = new SaveFileDialog
            {
                Filter = "CSV spreadsheet (*.csv)|*.csv", Title = "Export history",
                FileName = "focus-history-" + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv",
            })
            {
                if (sd.ShowDialog(this) != DialogResult.OK) return;
                try { h.ExportCsv(sd.FileName); }
                catch (Exception ex) { MessageBox.Show(this, "Couldn't export: " + ex.Message, "Focus Timer", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
            }
        }

        // Compact label for the bars: "50m", "1h55", "2h".
        static string Tiny(int m) { return m < 60 ? m + "m" : (m / 60) + "h" + (m % 60 > 0 ? (m % 60).ToString("00", CultureInfo.InvariantCulture) : ""); }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { fBig.Dispose(); fCap.Dispose(); fSec.Dispose(); fRow.Dispose(); fTiny.Dispose(); }
            base.Dispose(disposing);
        }

        void Text2(Graphics g, string s, Font f, Color c, float x, float y)
        {
            using (var b = new SolidBrush(c)) g.DrawString(s, f, b, x, y, StringFormat.GenericTypographic);
        }

        void PaintAll(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            DateTime today = DateTime.Today;
            DateTime weekStart = today.AddDays(-(((int)today.DayOfWeek + 6) % 7)); // Monday

            // ---- cards
            int streak = h.CurrentStreak(today), best = h.BestStreak();
            Card(g, 20, 18, "TODAY", History.Duration(h.MinutesOn(today)), h.SessionsOn(today) + " sessions");
            Card(g, 20 + 150, 18, "THIS WEEK", History.Duration(h.MinutesBetween(weekStart, today.AddDays(1))),
                h.Entries.Count(e => e.Kind == "task" && e.When >= weekStart) + " tasks done");
            Card(g, 20 + 300, 18, "STREAK", streak + (streak == 1 ? " day" : " days"), "best " + best);

            // ---- last 14 days
            Text2(g, "LAST 14 DAYS", fSec, Ui.Dim, 18, 116);
            float cx = 20, cy = 140, cw = W - 40, ch = 120;
            int[] mins = new int[14];
            for (int i = 0; i < 14; i++) mins[i] = h.MinutesOn(today.AddDays(i - 13));
            int max = Math.Max(30, mins.Max());
            float slot = cw / 14f, bw = slot * 0.56f;
            using (var p = new Pen(Ui.Border)) g.DrawLine(p, cx, cy + ch, cx + cw, cy + ch);
            using (var sf = new StringFormat { Alignment = StringAlignment.Center })
                for (int i = 0; i < 14; i++)
                {
                    DateTime d = today.AddDays(i - 13);
                    float x = cx + i * slot + (slot - bw) / 2, bh = mins[i] <= 0 ? 0 : Math.Max(3, ch * mins[i] / (float)max);
                    Color col = i == 13 ? acc : Pal.Mix(acc, Ui.Bg, 0.45f);
                    if (bh > 0) Gfx.FillRound(g, new RectangleF(x, cy + ch - bh, bw, bh), Math.Min(4, bw / 2), col);
                    else using (var b = new SolidBrush(Ui.Surface)) g.FillRectangle(b, x, cy + ch - 2, bw, 2);
                    using (var b = new SolidBrush(i == 13 ? Ui.Text : Ui.Dim))
                    {
                        g.DrawString(d.ToString("ddd", CultureInfo.CurrentCulture).Substring(0, 2), fTiny, b, x + bw / 2, cy + ch + 5, sf);
                        g.DrawString(d.Day.ToString(CultureInfo.InvariantCulture), fTiny, b, x + bw / 2, cy + ch + 17, sf);
                    }
                    if (mins[i] > 0)
                        using (var b = new SolidBrush(Ui.Muted)) g.DrawString(Tiny(mins[i]), fTiny, b, x + bw / 2, cy + ch - bh - 14, sf);
                }

            // ---- top tasks
            float y = 312;
            Text2(g, "TOP TASKS THIS WEEK", fSec, Ui.Dim, 18, y);
            y += 22;
            var top = h.TopTasks(weekStart, 4);
            if (top.Count == 0) Text2(g, "Finish a focus session and it shows up here.", fRow, Ui.Dim, 20, y);
            int topMax = top.Count > 0 ? top[0].Value : 1;
            foreach (var t in top)
            {
                float barW = (cw - 260) * t.Value / (float)Math.Max(1, topMax);
                using (var b = new SolidBrush(Ui.Text))
                using (var sf = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(t.Key, fRow, b, new RectangleF(20, y, 180, 18), sf);
                Gfx.FillRound(g, new RectangleF(210, y + 4, Math.Max(4, barW), 8), 4, Pal.Mix(acc, Ui.Bg, 0.3f));
                Text2(g, History.Duration(t.Value), fCap, Ui.Muted, 210 + Math.Max(4, barW) + 8, y + 1);
                y += 24;
            }

            // ---- recently done
            y = Math.Max(y + 10, 446);
            Text2(g, "RECENTLY DONE", fSec, Ui.Dim, 18, y);
            y += 22;
            var done = h.RecentActivity(4);
            if (done.Count == 0) Text2(g, "Tasks you mark done with ✓ and your session notes show up here.", fRow, Ui.Dim, 20, y);
            foreach (var d in done)
            {
                bool note = d.Kind == "focus";
                Text2(g, note ? "✎" : "✓", fRow, note ? Ui.Muted : acc, 20, y);
                using (var b = new SolidBrush(note ? Ui.Muted : Ui.Text))
                using (var sf = new StringFormat(StringFormat.GenericTypographic) { Trimming = StringTrimming.EllipsisCharacter, FormatFlags = StringFormatFlags.NoWrap })
                    g.DrawString(note ? d.Note : d.Task, fRow, b, new RectangleF(40, y, W - 160, 18), sf);
                Text2(g, d.When.ToString("d MMM, HH:mm", CultureInfo.CurrentCulture), fCap, Ui.Dim, W - 110, y + 1);
                y += 22;
            }
        }

        void Card(Graphics g, float x, float y, string cap, string big, string sub)
        {
            Gfx.FillRound(g, new RectangleF(x, y, 140, 82), 10, Ui.Surface);
            Text2(g, cap, fSec, Ui.Dim, x + 14, y + 12);
            Text2(g, big, fBig, Ui.Text, x + 12, y + 28);
            Text2(g, sub, fCap, Ui.Muted, x + 14, y + 60);
        }
    }
}
