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

        internal static readonly Color Bg = ColorTranslator.FromHtml("#0b0b0d");
        internal static readonly Color Muted = ColorTranslator.FromHtml("#9a9aa3");
        internal static readonly Color Ink = ColorTranslator.FromHtml("#f3f3f5");
        internal static readonly Color Line = ColorTranslator.FromHtml("#26262c");

        private readonly Panel list;
        private readonly Label empty;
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
            current.Show();
            current.Activate();
        }

        private HistoryForm(Icon icon, Action<RecentItem> copy, Action pair)
        {
            this.copy = copy;
            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;

            Text = "plonk";
            Icon = icon;
            BackColor = Bg;
            ForeColor = Ink;
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            KeyPreview = true;
            BackColor = Line;            // 1 px frame around the panels
            Padding = new Padding(1);
            StartPosition = FormStartPosition.Manual;
            ClientSize = new Size(S(400), S(600));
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
            Font = new Font("Segoe UI", 10f);
            Deactivate += delegate { if (!dialogOpen && !pinned) Close(); };
            KeyDown += delegate(object o, KeyEventArgs e) { if (e.KeyCode == Keys.Escape) Close(); };
            HandleCreated += delegate
            {
                int round = 2; // Windows 11 rounded corners; ignored on Windows 10
                try { Native.DwmSetWindowAttribute(Handle, 33, ref round, 4); } catch (Exception) { }
            };

            Panel head = new Panel();
            head.Dock = DockStyle.Top;
            head.Height = S(64);
            head.BackColor = Bg;
            head.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
                g.ScaleTransform(s, s);
                Art.DrawIcon(g, 18, 18, 28);
                using (Font tf = new Font("Segoe UI Semibold", 17, FontStyle.Regular, GraphicsUnit.Pixel))
                using (Font sf = new Font("Segoe UI", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel))
                using (Brush ink = new SolidBrush(Ink))
                using (Brush muted = new SolidBrush(Muted))
                {
                    g.DrawString("plonk", tf, ink, 56, 14);
                    g.DrawString("iPhone left, this PC right", sf, muted, 57, 35);
                }
                using (Pen p = new Pen(Line)) g.DrawLine(p, 0, head.Height / s - 1, head.Width / s, head.Height / s - 1);
            };

            Button pairBtn = Flat("Pair iPhone");
            pairBtn.Size = new Size(S(102), S(32));
            Button closeBtn = Flat("\u2715");
            closeBtn.Size = new Size(S(32), S(32));
            closeBtn.Click += delegate { Close(); };
            head.Controls.Add(closeBtn);
            head.Resize += delegate
            {
                closeBtn.Location = new Point(head.Width - closeBtn.Width - S(12), S(16));
                pairBtn.Location = new Point(closeBtn.Left - pairBtn.Width - S(8), S(16));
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
            pairBtn.Click += delegate { if (pair != null) pair(); };
            head.Controls.Add(pairBtn);

            Panel foot = new Panel();
            foot.Dock = DockStyle.Bottom;
            foot.Height = S(44);
            foot.BackColor = Bg;
            Label tip = new Label();
            tip.Text = "Click to copy. Double-click to open.";
            tip.ForeColor = Muted;
            tip.AutoSize = false;
            tip.Dock = DockStyle.Fill;
            tip.TextAlign = ContentAlignment.MiddleLeft;
            tip.Padding = new Padding(S(16), 0, 0, 0);
            foot.Controls.Add(tip);
            Button clear = Flat("Clear");
            clear.Dock = DockStyle.Right;
            clear.Width = S(72);
            clear.Click += delegate
            {
                dialogOpen = true;
                DialogResult r = MessageBox.Show(this, "Clear the history?\n\nYes: also delete the received files in Downloads\\plonk.\nNo: keep the files.", "plonk", MessageBoxButtons.YesNoCancel);
                if (r == DialogResult.Yes) History.Clear(true);
                else if (r == DialogResult.No) History.Clear(false);
                dialogOpen = false;
                Activate();
            };
            foot.Controls.Add(clear);

            list = new Panel();
            list.Dock = DockStyle.Fill;
            list.AutoScroll = true;
            list.BackColor = Bg;
            list.Resize += delegate { Layout2(); };

            empty = new Label();
            empty.Text = "Nothing yet.\r\n\r\nTake a screenshot on the iPhone.\r\nIt shows up here and on your clipboard.";
            empty.ForeColor = Muted;
            empty.TextAlign = ContentAlignment.MiddleCenter;
            empty.Dock = DockStyle.Fill;
            empty.BackColor = Bg;
            empty.Font = new Font("Segoe UI", 11f);

            Controls.Add(list);
            Controls.Add(empty);
            Controls.Add(foot);
            Controls.Add(head);

            changed = delegate { if (!IsDisposed) BeginInvoke((MethodInvoker)delegate { Rebuild(); }); };
            History.Changed += changed;
            FormClosed += delegate { History.Changed -= changed; current = null; closedAt = DateTime.Now; };
            Rebuild();
        }

        private int S(float v) { return (int)Math.Round(v * s); }

        private Button Flat(string text)
        {
            Button b = new Button();
            b.Text = text;
            b.FlatStyle = FlatStyle.Flat;
            b.FlatAppearance.BorderColor = Line;
            b.FlatAppearance.MouseOverBackColor = Line;
            b.ForeColor = Ink;
            b.BackColor = Bg;
            b.Cursor = Cursors.Hand;
            return b;
        }

        private void Rebuild()
        {
            list.SuspendLayout();
            Control[] old = new Control[list.Controls.Count];
            list.Controls.CopyTo(old, 0);
            list.Controls.Clear();
            foreach (Control c in old) c.Dispose();
            foreach (RecentItem it in History.Items) list.Controls.Add(new Bubble(it, s, copy));
            empty.Visible = History.Items.Count == 0;
            list.Visible = History.Items.Count > 0;
            list.ResumeLayout();
            Layout2();
            if (list.Controls.Count > 0) list.ScrollControlIntoView(list.Controls[list.Controls.Count - 1]);
        }

        private void Layout2()
        {
            int y = S(12) + list.AutoScrollPosition.Y;
            int w = list.ClientSize.Width;
            foreach (Control c in list.Controls)
            {
                Bubble b = (Bubble)c;
                b.Fit(w);
                b.Location = new Point(0, y);
                y += b.Height + S(6);
            }
        }
    }

    internal sealed class Bubble : Control
    {
        private readonly RecentItem item;
        private readonly float s;
        private readonly Action<RecentItem> copy;
        private Image thumb;
        private RectangleF box;
        private bool hover;
        private DateTime copiedAt = DateTime.MinValue;
        private readonly Timer t = new Timer();

        private const float MaxW = 270, MaxImg = 220, Side = 16, PadIn = 12;

        public Bubble(RecentItem item, float s, Action<RecentItem> copy)
        {
            this.item = item;
            this.s = s;
            this.copy = copy;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = HistoryForm.Bg;
            Cursor = Cursors.Hand;
            if (item.Kind == "image" && item.Path != null) thumb = Thumb(item.Path);
            t.Interval = 1400;
            t.Tick += delegate { t.Stop(); Invalidate(); };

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
            ContextMenuStrip = m;
        }

        private string Body()
        {
            if (item.Kind == "text") return item.Text ?? "";
            return item.Label ?? "";
        }

        private Font BodyFont() { return new Font("Segoe UI", 14, FontStyle.Regular, GraphicsUnit.Pixel); }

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
                using (Font f = BodyFont())
                {
                    string b = Body();
                    if (b.Length > 600) b = b.Substring(0, 600) + "...";
                    SizeF m = g.MeasureString(b.Length == 0 ? " " : b, f, (int)(MaxW - 2 * PadIn));
                    content = m;
                    content = new SizeF(Math.Min(MaxW - 2 * PadIn, content.Width + 2), content.Height);
                }
            }
            float pad = thumb != null ? 4 : PadIn;
            float bw = content.Width + 2 * pad, bh = content.Height + 2 * (thumb != null ? 4 : 9);
            float x = item.Out ? w - Side - bw : Side;
            box = new RectangleF(x, 0, bw, bh);
            Size = new Size(width, (int)Math.Ceiling((bh + 22) * s));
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

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(HistoryForm.Bg);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.ScaleTransform(s, s);

            Color fill = item.Out ? ColorTranslator.FromHtml("#2f6fe6") : ColorTranslator.FromHtml("#1c1c21");
            if (hover) fill = item.Out ? ColorTranslator.FromHtml("#3b7bf0") : ColorTranslator.FromHtml("#25252b");
            using (GraphicsPath p = Art.RoundRect(box.X, box.Y, box.Width, box.Height, 14))
            {
                using (Brush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (thumb != null)
                {
                    RectangleF r = RectangleF.Inflate(box, -4, -4);
                    using (GraphicsPath ip = Art.RoundRect(r.X, r.Y, r.Width, r.Height, 11))
                    {
                        GraphicsState st = g.Save();
                        g.SetClip(ip);
                        g.DrawImage(thumb, r);
                        g.Restore(st);
                    }
                }
                else
                {
                    string body = Body();
                    if (body.Length > 600) body = body.Substring(0, 600) + "...";
                    if (item.Kind == "file") body = "File: " + body;
                    using (Font f = BodyFont())
                    using (Brush ink = new SolidBrush(HistoryForm.Ink))
                        g.DrawString(body, f, ink, new RectangleF(box.X + PadIn, box.Y + 9, box.Width - 2 * PadIn + 4, box.Height - 14));
                }
            }

            bool justCopied = (DateTime.Now - copiedAt).TotalMilliseconds < 1400;
            string when = new DateTime(item.At).ToString(new DateTime(item.At).Date == DateTime.Today ? "HH:mm" : "d MMM HH:mm");
            string meta = justCopied ? "Copied" : (item.Out ? "To iPhone  " : "From iPhone  ") + when;
            using (Font mf = new Font("Segoe UI", 11.5f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Brush mb = new SolidBrush(justCopied ? Color.White : HistoryForm.Muted))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = item.Out ? StringAlignment.Far : StringAlignment.Near;
                float mx = item.Out ? box.Right - 300 : box.X + 2;
                g.DrawString(meta, mf, mb, new RectangleF(mx, box.Bottom + 3, 300, 16), sf);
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
            if (disposing) { t.Dispose(); if (ContextMenuStrip != null) ContextMenuStrip.Dispose(); }
            base.Dispose(disposing);
        }
    }
}
