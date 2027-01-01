using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Plonk
{
    // Everything that went between the iPhone and this PC, kept on this PC only.
    public static class History
    {
        public const int Max = 100;
        public static readonly List<RecentItem> Items = new List<RecentItem>();
        public static event Action Changed;

        private static string FilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "plonk");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "history.json");
        }

        public static void Load()
        {
            try
            {
                string f = FilePath();
                if (!File.Exists(f)) return;
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                List<RecentItem> list = js.Deserialize<List<RecentItem>>(File.ReadAllText(f));
                if (list != null) { Items.Clear(); Items.AddRange(list); }
            }
            catch (Exception) { }
        }

        public static void Add(RecentItem item)
        {
            if (item.At == 0) item.At = DateTime.Now.Ticks;
            Items.Add(item);
            while (Items.Count > Max) Items.RemoveAt(0);
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                File.WriteAllText(FilePath(), js.Serialize(Items));
            }
            catch (Exception) { }
            if (Changed != null) Changed();
        }

        public static void Clear(bool files)
        {
            if (files)
            {
                string root = Path.GetFullPath(PlonkServer.DropDir()).TrimEnd('\\') + "\\";
                foreach (RecentItem it in Items)
                {
                    try
                    {
                        // Only files plonk itself saved, never anything outside Downloads\plonk.
                        if (it.Path != null && Path.GetFullPath(it.Path).StartsWith(root, StringComparison.OrdinalIgnoreCase) && File.Exists(it.Path)) File.Delete(it.Path);
                    }
                    catch (Exception) { }
                }
            }
            Items.Clear();
            try { File.Delete(FilePath()); } catch (Exception) { }
            if (Changed != null) Changed();
        }
    }

    public sealed class HistoryForm : Form
    {
        private static HistoryForm current;

        internal static Color Bg { get { return Theme.Bg; } }

        private readonly Panel list;
        private readonly EmptyState empty;
        private readonly Action<RecentItem> copy;
        private readonly float s;
        private readonly Action changed;

        private static DateTime closedAt = DateTime.MinValue;
        private bool dialogOpen;
        private bool pinned;             // moved by hand: behaves like a normal window
        private static string PosFile { get { return Path.Combine(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "plonk"), "window.txt"); } }

        // Opens like the Wi-Fi or volume flyout: above the clock, no taskbar button,
        // gone when you click elsewhere. A second click on the tray icon closes it.
        public static void ShowSingle(Icon icon, Action<RecentItem> copy, Action pair)
        {
            if (current != null && !current.IsDisposed) { current.Close(); return; }
            if ((DateTime.Now - closedAt).TotalMilliseconds < 400) return; // this click is what closed it
            current = new HistoryForm(icon, copy, pair);
            bool slide = !current.pinned;
            current.Show();
            current.Activate();
            if (slide) Theme.SlideIn(current, 0, current.S(14));
        }

        private HistoryForm(Icon icon, Action<RecentItem> copy, Action pair)
        {
            this.copy = copy;
            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;

            Text = "plonk";
            Icon = icon;
            BackColor = Theme.Bg;
            ForeColor = Theme.Ink;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(S(380), S(580));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - S(12), wa.Bottom - Height - S(12));
            try
            {
                string[] xy = File.ReadAllText(PosFile).Split(',');
                Point saved = new Point(int.Parse(xy[0]), int.Parse(xy[1]));
                foreach (Screen sc in Screen.AllScreens)
                    if (sc.WorkingArea.Contains(new Point(saved.X + S(40), saved.Y + S(20)))) { Location = saved; pinned = true; break; }
            }
            catch (Exception) { }
            Font = Theme.Text(14);
            Deactivate += delegate { if (!dialogOpen && !pinned) Close(); };
            KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            HandleCreated += delegate
            {
                if (!Theme.Round(Handle, false))
                {
                    BackColor = Theme.Line;      // Windows 10: 1 px frame around the panels instead
                    Padding = new Padding(1);
                }
            };

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = S(56);
            head.BackColor = Theme.Bg;
            head.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.Prepare(g);
                g.ScaleTransform(s, s);
                Art.DrawIcon(g, 16, 16, 24);
                using (Font tf = Theme.Semi(15))
                using (Brush ink = new SolidBrush(Theme.Ink))
                    g.DrawString("plonk", tf, ink, 48, 17);
            };

            IconButton closeBtn = new IconButton(Theme.IcClose, "Close (Esc)", s);
            IconButton clearBtn = new IconButton(Theme.IcDelete, "Clear history", s);
            IconButton pairBtn = new IconButton(Theme.IcQr, "Pair an iPhone", s);
            closeBtn.Click += delegate { Close(); };
            pairBtn.Click += delegate { if (pair != null) pair(); };
            clearBtn.Click += delegate
            {
                dialogOpen = true;
                DialogResult r = MessageBox.Show(this, "Clear the history?\n\nYes: also delete the received files in Downloads\\plonk.\nNo: keep the files.", "plonk", MessageBoxButtons.YesNoCancel);
                if (r == DialogResult.Yes) History.Clear(true);
                else if (r == DialogResult.No) History.Clear(false);
                dialogOpen = false;
                Activate();
            };
            head.Controls.Add(closeBtn);
            head.Controls.Add(clearBtn);
            head.Controls.Add(pairBtn);
            head.Resize += delegate
            {
                int y = (head.Height - closeBtn.Height) / 2;
                closeBtn.Location = new Point(head.Width - closeBtn.Width - S(10), y);
                clearBtn.Location = new Point(closeBtn.Left - clearBtn.Width - S(2), y);
                pairBtn.Location = new Point(clearBtn.Left - pairBtn.Width - S(2), y);
            };
            // Drag the header to move it, like any window. Once moved it stays open and remembers the spot.
            head.MouseDown += delegate(object o, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left) return;
                Native.ReleaseCapture();
                Native.SendMessage(Handle, 0xA1, (IntPtr)2, IntPtr.Zero); // WM_NCLBUTTONDOWN, HTCAPTION
                pinned = true;
                try { File.WriteAllText(PosFile, Location.X + "," + Location.Y); } catch (Exception) { }
            };

            list = new Panel();
            list.Dock = DockStyle.Fill;
            list.AutoScroll = true;
            list.BackColor = Theme.Bg;
            list.Resize += delegate { Layout2(); };

            empty = new EmptyState(s);
            empty.Dock = DockStyle.Fill;

            Controls.Add(list);
            Controls.Add(empty);
            Controls.Add(head);

            changed = delegate { if (!IsDisposed) BeginInvoke((MethodInvoker)delegate { Rebuild(); }); };
            History.Changed += changed;
            FormClosed += delegate { History.Changed -= changed; current = null; closedAt = DateTime.Now; };
            Rebuild();
        }

        private int S(float v) { return (int)Math.Round(v * s); }

        private void Rebuild()
        {
            list.SuspendLayout();
            Control[] old = new Control[list.Controls.Count];
            list.Controls.CopyTo(old, 0);
            list.Controls.Clear();
            foreach (Control c in old) c.Dispose();
            DateTime day = DateTime.MinValue;
            foreach (RecentItem it in History.Items)
            {
                DateTime d = new DateTime(it.At).Date;
                if (d != day) { list.Controls.Add(new DayLabel(d, s)); day = d; }
                list.Controls.Add(new Bubble(it, s, copy));
            }
            empty.Visible = History.Items.Count == 0;
            list.Visible = History.Items.Count > 0;
            list.ResumeLayout();
            Layout2();
            if (list.Controls.Count > 0) list.ScrollControlIntoView(list.Controls[list.Controls.Count - 1]);
        }

        private void Layout2()
        {
            int y = S(4) + list.AutoScrollPosition.Y;
            int w = list.ClientSize.Width;
            foreach (Control c in list.Controls)
            {
                ((IFits)c).Fit(w);
                c.Location = new Point(0, y);
                y += c.Height;
            }
        }
    }

    internal interface IFits { void Fit(int width); }

    // "Today", "Yesterday", "Mon 30 Dec" between the days, like a chat.
    internal sealed class DayLabel : Control, IFits
    {
        private readonly string text;
        private readonly float s;

        public DayLabel(DateTime day, float s)
        {
            this.s = s;
            DateTime today = DateTime.Today;
            text = day == today ? "Today" : day == today.AddDays(-1) ? "Yesterday"
                : day.Year == today.Year ? day.ToString("ddd d MMM") : day.ToString("d MMM yyyy");
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Bg;
        }

        public void Fit(int width) { Size = new Size(width, (int)Math.Round(36 * s)); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);
            using (Font f = Theme.Semi(11.5f))
                Theme.Centered(g, text, f, Theme.Faint, new RectangleF(0, 8, Width / s, 20));
        }
    }

    internal sealed class EmptyState : Control
    {
        private readonly float s;

        public EmptyState(float s)
        {
            this.s = s;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);
            float w = Width / s, cy = Height / s / 2 - 50;
            using (Font ic = Theme.Icons(34)) Theme.Centered(g, Theme.IcPhone, ic, Theme.Faint, new RectangleF(0, cy, w, 44));
            using (Font tf = Theme.Semi(16)) Theme.Centered(g, "Nothing here yet", tf, Theme.Ink, new RectangleF(0, cy + 56, w, 24));
            using (Font sf = Theme.Text(13))
            using (Brush mb = new SolidBrush(Theme.Muted))
            using (StringFormat c = new StringFormat())
            {
                c.Alignment = StringAlignment.Center;
                g.DrawString("Take a screenshot on your iPhone.\nIt lands here and on your clipboard.", sf, mb, new RectangleF(30, cy + 86, w - 60, 44), c);
                using (Brush fb = new SolidBrush(Theme.Faint))
                    g.DrawString("Click an item to copy it, double-click to open.", sf, fb, new RectangleF(30, cy + 140, w - 60, 40), c);
            }
        }
    }

    internal sealed class Bubble : Control, IFits
    {
        private readonly RecentItem item;
        private readonly float s;
        private readonly Action<RecentItem> copy;
        private Image thumb;
        private RectangleF box;
        private bool hover;
        private DateTime copiedAt = DateTime.MinValue;
        private readonly Timer t = new Timer();
        private readonly ToolTip tip = new ToolTip();

        private const float MaxW = 264, MaxImg = 210, Side = 14, PadX = 13, PadY = 9, R = 16, Tail = 5;

        public Bubble(RecentItem item, float s, Action<RecentItem> copy)
        {
            this.item = item;
            this.s = s;
            this.copy = copy;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            Cursor = Cursors.Hand;
            if (item.Kind == "image" && item.Path != null) thumb = Thumb(item.Path);
            t.Interval = 1400;
            t.Tick += delegate { t.Stop(); Invalidate(); };
            tip.SetToolTip(this, item.Path != null ? "Click to copy, double-click to open" : "Click to copy");

            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("Copy", null, delegate { DoCopy(); });
            if (item.Path != null)
            {
                m.Items.Add("Open", null, delegate { OpenFile(); });
                m.Items.Add("Show in folder", null, delegate
                {
                    try { Process.Start("explorer.exe", "/select,\"" + item.Path + "\""); } catch (Exception) { }
                });
            }
            DarkMenu.Apply(m);
            ContextMenuStrip = m;
        }

        private string Body()
        {
            string b = item.Kind == "text" ? (item.Text ?? "") : (item.Label ?? "");
            if (b.Length > 600) b = b.Substring(0, 600) + "...";
            return b;
        }

        private float TextLeft { get { return item.Kind == "file" ? 24 : 0; } }

        public void Fit(int width)
        {
            float w = width / s;
            SizeF content;
            if (thumb != null)
            {
                float k = Math.Min(MaxImg / thumb.Width, MaxImg / thumb.Height);
                content = new SizeF(thumb.Width * k, thumb.Height * k);
            }
            else
            {
                using (Graphics g = CreateGraphics())
                using (Font f = Theme.Text(14))
                {
                    g.PageUnit = GraphicsUnit.Pixel;
                    float max = MaxW - 2 * PadX - TextLeft;
                    SizeF m = g.MeasureString(Body().Length == 0 ? " " : Body(), f, (int)max);
                    content = new SizeF(Math.Min(max, m.Width + 2) + TextLeft, m.Height);
                }
            }
            float bw = thumb != null ? content.Width : content.Width + 2 * PadX;
            float bh = thumb != null ? content.Height : content.Height + 2 * PadY;
            float x = item.Out ? w - Side - bw : Side;
            box = new RectangleF(x, 4, bw, bh);
            Size = new Size(width, (int)Math.Ceiling((bh + 4 + 24) * s));
            Invalidate();
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left) DoCopy();
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left && item.Path != null) OpenFile();
        }

        private void DoCopy()
        {
            try { copy(item); } catch (Exception) { }
            copiedAt = DateTime.Now;
            t.Stop(); t.Start();
            Invalidate();
        }

        private void OpenFile()
        {
            try { if (File.Exists(item.Path)) Process.Start(item.Path); } catch (Exception) { }
        }

        private GraphicsPath Shape(RectangleF r)
        {
            // The corner nearest the sender stays tight, like a chat bubble's tail.
            return item.Out ? Art.RoundRect(r.X, r.Y, r.Width, r.Height, R, R, Tail, R)
                            : Art.RoundRect(r.X, r.Y, r.Width, r.Height, R, R, R, Tail);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);

            using (GraphicsPath p = Shape(box))
            {
                if (thumb != null)
                {
                    GraphicsState st = g.Save();
                    g.SetClip(p);
                    g.DrawImage(thumb, box);
                    if (hover) using (Brush dim = new SolidBrush(Color.FromArgb(46, 0, 0, 0))) g.FillRectangle(dim, box);
                    g.Restore(st);
                    using (Pen edge = new Pen(hover ? Theme.Accent : Theme.Line, hover ? 2f : 1f)) g.DrawPath(edge, p);
                }
                else
                {
                    Color fill = item.Out ? (hover ? Theme.AccentHover : Theme.Accent) : (hover ? Theme.SurfaceHover : Theme.Surface);
                    using (Brush b = new SolidBrush(fill)) g.FillPath(b, p);
                    if (item.Kind == "file")
                        using (Font ic = Theme.Icons(15))
                        using (Brush ib = new SolidBrush(Theme.Ink))
                            g.DrawString(Theme.IcFile, ic, ib, box.X + PadX - 2, box.Y + PadY + 2);
                    using (Font f = Theme.Text(14))
                    using (Brush ink = new SolidBrush(Color.White))
                        g.DrawString(Body(), f, ink, new RectangleF(box.X + PadX + TextLeft, box.Y + PadY, box.Width - 2 * PadX - TextLeft + 4, box.Height - PadY));
                }
            }

            bool justCopied = (DateTime.Now - copiedAt).TotalMilliseconds < 1400;
            string when = new DateTime(item.At).ToString("HH:mm");
            string meta = justCopied ? "Copied" : (item.Out ? "Sent " : "") + when;
            using (Font mf = justCopied ? Theme.Semi(11.5f) : Theme.Text(11.5f))
            using (Font ic = Theme.Icons(10))
            using (Brush mb = new SolidBrush(justCopied ? Theme.Ink : Theme.Faint))
            {
                SizeF ms = g.MeasureString(meta, mf);
                float iconW = justCopied ? 15 : 0;
                float total = ms.Width + iconW;
                float mx = item.Out ? box.Right - total + 2 : box.X + 2;
                float my = box.Bottom + 4;
                if (justCopied) g.DrawString(Theme.IcCheck, ic, mb, mx, my + 2.5f);
                g.DrawString(meta, mf, mb, mx + iconW, my);
            }
        }

        // Decoded once per file and shared, so a new arrival does not re-read 100 PNGs on the UI thread.
        private static readonly Dictionary<string, Image> cache = new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);

        private static Image Thumb(string path)
        {
            Image hit;
            if (cache.TryGetValue(path, out hit)) return hit;
            if (!File.Exists(path)) return null;
            try
            {
                using (Image img = Image.FromFile(path))
                {
                    float k = Math.Min(1f, Math.Min(MaxImg / img.Width, MaxImg / img.Height) * 2);
                    hit = new Bitmap(img, Math.Max(1, (int)(img.Width * k)), Math.Max(1, (int)(img.Height * k)));
                }
            }
            catch (Exception) { return null; }
            if (cache.Count > 150) cache.Clear(); // bubbles may still paint the old ones; the GC frees them
            cache[path] = hit;
            return hit;
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) { t.Dispose(); tip.Dispose(); if (ContextMenuStrip != null) ContextMenuStrip.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
