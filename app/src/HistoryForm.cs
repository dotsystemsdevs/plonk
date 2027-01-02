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
            Save();
        }

        private static void Save()
        {
            try
            {
                JavaScriptSerializer js = new JavaScriptSerializer();
                js.MaxJsonLength = int.MaxValue;
                File.WriteAllText(FilePath(), js.Serialize(Items));
            }
            catch (Exception) { }
            if (Changed != null) Changed();
        }

        public static int PendingCount()
        {
            int n = 0;
            foreach (RecentItem it in Items) if (it.Out && it.Pending) n++;
            return n;
        }

        // The oldest item the PC queued, marked delivered. Null when nothing waits.
        public static RecentItem TakePending()
        {
            foreach (RecentItem it in Items)
            {
                if (!it.Out || !it.Pending) continue;
                it.Pending = false;
                it.DeliveredAt = DateTime.Now.Ticks;
                Save();
                return it;
            }
            return null;
        }

        public static void Cancel(RecentItem it)
        {
            if (Items.Remove(it)) Save();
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
        private readonly TextBox search;
        private readonly TextBox box;
        private readonly Panel searchBar;
        private readonly DropZone drop;
        private readonly Timer tick = new Timer();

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
            head.Height = S(60);
            head.BackColor = Theme.Bg;
            head.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.Prepare(g);
                g.ScaleTransform(s, s);
                Art.DrawIcon(g, 16, 17, 26);
                bool fresh;
                string line = StatusLine(out fresh);
                using (Font tf = Theme.Semi(15))
                using (Font sf = Theme.Text(12.5f))
                using (Brush ink = new SolidBrush(Theme.Ink))
                using (Brush muted = new SolidBrush(Theme.Muted))
                using (Brush dot = new SolidBrush(fresh ? Theme.Hex("#4cc38a") : Theme.Faint))
                {
                    g.DrawString("plonk", tf, ink, 52, 10);
                    g.FillEllipse(dot, 54, 38, 7, 7);
                    g.DrawString(line, sf, muted, 65, 32);
                }
            };

            IconButton closeBtn = new IconButton(Theme.IcClose, "Close (Esc)", s);
            IconButton clearBtn = new IconButton(Theme.IcDelete, "Clear history", s);
            IconButton pairBtn = new IconButton(Theme.IcQr, "Pair an iPhone", s);
            IconButton findBtn = new IconButton(Theme.IcSearch, "Search (Ctrl+F)", s);
            findBtn.Click += delegate { ToggleSearch(); };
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
            head.Controls.Add(findBtn);
            head.Resize += delegate
            {
                int y = (head.Height - closeBtn.Height) / 2;
                closeBtn.Location = new Point(head.Width - closeBtn.Width - S(10), y);
                clearBtn.Location = new Point(closeBtn.Left - clearBtn.Width - S(2), y);
                pairBtn.Location = new Point(clearBtn.Left - pairBtn.Width - S(2), y);
                findBtn.Location = new Point(pairBtn.Left - findBtn.Width - S(2), y);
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

            // Send from the PC, like a chat: + for a file, type or paste in the box, Enter sends.
            // Everything waits here until the iPhone asks for it.
            Panel composer = new Panel();
            composer.Dock = DockStyle.Bottom;
            composer.Height = S(64);
            composer.BackColor = Theme.Bg;
            IconButton attach = new IconButton(Theme.IcAdd, "Send a file", s);
            SendButton send = new SendButton(s);
            box = new TextBox();
            box.Multiline = true;
            box.AcceptsReturn = false;
            box.WordWrap = true;
            box.BorderStyle = BorderStyle.None;
            box.BackColor = Theme.Hex("#26262b");
            box.ForeColor = Theme.Ink;
            box.Font = Theme.Text(13.5f);
            box.AccessibleName = "Message to your iPhone";
            composer.Controls.Add(attach);
            composer.Controls.Add(box);
            composer.Controls.Add(send);
            composer.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.Prepare(g);
                g.ScaleTransform(s, s);
                float cw = composer.Width / s, ch = composer.Height / s;
                using (Pen ln = new Pen(Theme.Line)) g.DrawLine(ln, 0, 0.5f, cw, 0.5f);
                using (GraphicsPath fp = Art.RoundRect(54, 12, cw - 54 - 60, ch - 24, (ch - 24) / 2))
                using (Brush fb = new SolidBrush(Theme.Hex("#26262b"))) g.FillPath(fb, fp);
            };
            composer.Resize += delegate
            {
                int ch = composer.Height;
                attach.Location = new Point(S(14), (ch - attach.Height) / 2);
                send.Location = new Point(composer.Width - S(14) - send.Width, (ch - send.Height) / 2);
                box.SetBounds(S(70), S(22), composer.Width - S(70) - S(76), S(22));
            };
            box.HandleCreated += delegate { Native.SendMessageText(box.Handle, 0x1501, (IntPtr)1, "Message your iPhone"); };
            box.TextChanged += delegate { send.Ready = box.Text.Trim().Length > 0; };
            Action sendText = delegate
            {
                string t = box.Text.Trim();
                if (t.Length == 0) return;
                PlonkServer.QueueText(t);
                box.Clear();
                box.Focus();
            };
            send.Click += delegate { sendText(); };
            box.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Enter && !e.Shift) { e.SuppressKeyPress = true; sendText(); }
                else if (e.Control && e.KeyCode == Keys.V)
                {
                    // A picture or files cannot sit in a text box: they go straight to the iPhone.
                    bool rich = false;
                    try { rich = !Clipboard.ContainsText() && (Clipboard.ContainsImage() || Clipboard.ContainsFileDropList()); } catch (Exception) { }
                    if (rich) { e.SuppressKeyPress = true; PlonkServer.QueueClipboard(); }
                }
            };
            attach.Click += delegate
            {
                using (OpenFileDialog d = new OpenFileDialog())
                {
                    d.Title = "Send to iPhone";
                    d.Multiselect = true;
                    dialogOpen = true;
                    if (d.ShowDialog(this) == DialogResult.OK) foreach (string f in d.FileNames) PlonkServer.QueueFile(f);
                    dialogOpen = false;
                    Activate();
                }
            };
            Shown += delegate { box.Focus(); ScrollToEnd(); };

            searchBar = new Panel();
            searchBar.Dock = DockStyle.Top;
            searchBar.Height = S(46);
            searchBar.BackColor = Theme.Bg;
            searchBar.Paint += delegate(object o, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                Theme.Prepare(g);
                g.ScaleTransform(s, s);
                using (GraphicsPath sp = Art.RoundRect(16, 4, searchBar.Width / s - 32, 34, 6))
                using (Brush b = new SolidBrush(Theme.Hex("#26262b"))) g.FillPath(b, sp);
                using (Font ic = Theme.Icons(13)) Theme.Centered(g, Theme.IcSearch, ic, Theme.Muted, new RectangleF(24, 4, 18, 34));
            };
            search = new TextBox();
            search.BorderStyle = BorderStyle.None;
            search.BackColor = Theme.Hex("#26262b");
            search.ForeColor = Theme.Ink;
            search.Font = Theme.Text(13.5f);
            searchBar.Controls.Add(search);
            searchBar.Resize += delegate { search.SetBounds(S(48), S(12), searchBar.Width - S(72), S(20)); };
            search.HandleCreated += delegate { Native.SendMessageText(search.Handle, 0x1501, (IntPtr)1, "Search history"); };
            search.TextChanged += delegate { Rebuild(); };
            search.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.Escape) { e.SuppressKeyPress = true; e.Handled = true; ToggleSearch(); }
            };

            drop = new DropZone(s);
            drop.Dock = DockStyle.Fill;
            drop.Visible = false;
            drop.AllowDrop = true;
            drop.DragOver += delegate(object o, DragEventArgs e) { e.Effect = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; };
            drop.DragLeave += delegate { drop.Visible = false; };
            drop.DragDrop += delegate(object o, DragEventArgs e)
            {
                drop.Visible = false;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (files == null) return;
                int n = 0;
                foreach (string f in files) if (File.Exists(f) && n++ < 20) PlonkServer.QueueFile(f);
                Activate();
            };

            list = new Panel();
            list.Dock = DockStyle.Fill;
            list.AutoScroll = true;
            list.BackColor = Theme.Bg;
            list.Resize += delegate { Layout2(); };
            list.HandleCreated += delegate { try { Native.SetWindowTheme(list.Handle, "DarkMode_Explorer", null); } catch (Exception) { } };

            empty = new EmptyState(s);
            empty.Dock = DockStyle.Fill;

            Controls.Add(drop);
            Controls.Add(list);
            Controls.Add(empty);
            Controls.Add(searchBar);
            Controls.Add(composer);
            Controls.Add(head);
            AllowDrop = true;
            foreach (Control c in new Control[] { this, list, empty, head, composer, searchBar, attach, send }) Dropable(c);

            tick.Interval = 20000;
            tick.Tick += delegate { head.Invalidate(); };
            tick.Start();
            Disposed += delegate { tick.Dispose(); };

            changed = delegate { if (!IsDisposed) BeginInvoke((MethodInvoker)delegate { Rebuild(); head.Invalidate(); }); };
            History.Changed += changed;
            FormClosed += delegate { History.Changed -= changed; current = null; closedAt = DateTime.Now; };
            Rebuild();
        }

        private int S(float v) { return (int)Math.Round(v * s); }

        // A file dragged over any part of the window turns it into a drop zone.
        private void Dropable(Control c)
        {
            c.AllowDrop = true;
            c.DragEnter += delegate(object o, DragEventArgs e)
            {
                if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                string[] files = e.Data.GetData(DataFormats.FileDrop) as string[];
                drop.Files = files;
                drop.Visible = true;
                drop.BringToFront();
                e.Effect = DragDropEffects.Copy;
            };
        }

        private static string StatusLine(out bool fresh)
        {
            fresh = false;
            int waiting = History.PendingCount();
            string tail = waiting > 0 ? " · " + waiting + " waiting" : "";
            if (Status.LastSeen == 0) return "No iPhone yet. Pair one with the QR button" + tail;
            DateTime seen = new DateTime(Status.LastSeen);
            TimeSpan ago = DateTime.Now - seen;
            fresh = ago.TotalMinutes < 10;
            string when = ago.TotalMinutes < 2 ? "just now" : seen.Date == DateTime.Today ? seen.ToString("HH:mm") : seen.ToString("d MMM HH:mm");
            return "Seen " + when + tail;
        }

        private void Rebuild()
        {
            list.SuspendLayout();
            Control[] old = new Control[list.Controls.Count];
            list.Controls.CopyTo(old, 0);
            list.Controls.Clear();
            foreach (Control c in old) c.Dispose();
            DateTime day = DateTime.MinValue;
            string q = search.Text.Trim();
            int shown = 0;
            foreach (RecentItem it in History.Items)
            {
                if (q.Length > 0 && (it.Text ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0
                    && (it.Label ?? "").IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) continue;
                DateTime d = new DateTime(it.At).Date;
                if (d != day) { list.Controls.Add(new DayLabel(d, s)); day = d; }
                list.Controls.Add(new Bubble(it, s, copy));
                shown++;
            }
            if (shown == 0 && q.Length > 0) list.Controls.Add(new DayLabel("Nothing matches \"" + q + "\"", s));
            foreach (Control c in list.Controls) Dropable(c);
            searchBar.Visible = searchOpen || q.Length > 0;
            empty.Visible = History.Items.Count == 0;
            list.Visible = History.Items.Count > 0;
            list.ResumeLayout();
            Layout2();
            ScrollToEnd();
        }

        // Like a chat: the newest is at the bottom and in view.
        private void ScrollToEnd()
        {
            if (list.Controls.Count == 0) return;
            list.PerformLayout();
            list.AutoScrollPosition = new Point(0, list.DisplayRectangle.Height);
            Layout2();
        }

        private bool searchOpen;

        private void ToggleSearch()
        {
            searchOpen = !searchOpen;
            if (!searchOpen && search.Text.Length > 0) search.Text = "";
            searchBar.Visible = searchOpen;
            if (searchOpen) search.Focus(); else box.Focus();
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Escape && searchOpen) { ToggleSearch(); return true; }
            if (keyData == (Keys.Control | Keys.F)) { if (!searchOpen) ToggleSearch(); else search.Focus(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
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

        public DayLabel(DateTime day, float s) : this(DayName(day), s) { }

        public DayLabel(string text, float s)
        {
            this.s = s;
            this.text = text;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            BackColor = Theme.Bg;
        }

        private static string DayName(DateTime day)
        {
            DateTime today = DateTime.Today;
            return day == today ? "Today" : day == today.AddDays(-1) ? "Yesterday"
                : day.Year == today.Year ? day.ToString("ddd d MMM") : day.ToString("d MMM yyyy");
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

    // What the window turns into while a file is dragged over it.
    internal sealed class DropZone : Control
    {
        private readonly float s;
        private string[] files;

        public string[] Files { set { files = value; Invalidate(); } }

        public DropZone(float s)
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
            float w = Width / s, h = Height / s;
            RectangleF r = new RectangleF(16, 8, w - 32, h - 24);
            using (GraphicsPath p = Art.RoundRect(r.X, r.Y, r.Width, r.Height, 14))
            {
                using (Brush b = new SolidBrush(Theme.Hex("#1d2436"))) g.FillPath(b, p);
                using (Pen pen = new Pen(Theme.Accent, 2f)) { pen.DashPattern = new float[] { 4, 3 }; g.DrawPath(pen, p); }
            }
            float cy = r.Y + r.Height / 2 - 70;
            using (Font ic = Theme.Icons(38)) Theme.Centered(g, Theme.IcPhone, ic, Theme.Hex("#8fb3ff"), new RectangleF(r.X, cy, r.Width, 48));
            using (Font tf = Theme.Semi(18)) Theme.Centered(g, "Drop to send to iPhone", tf, Theme.Ink, new RectangleF(r.X, cy + 58, r.Width, 26));
            string what = "";
            if (files != null && files.Length == 1) what = Path.GetFileName(files[0]) + SizeText(files[0]);
            else if (files != null && files.Length > 1) what = files.Length + " files";
            using (Font sf = Theme.Text(13.5f)) Theme.Centered(g, what, sf, Theme.Hex("#c9c9d1"), new RectangleF(r.X + 12, cy + 88, r.Width - 24, 22));
            using (Font hf = Theme.Text(13))
            using (Brush mb = new SolidBrush(Theme.Muted))
            using (StringFormat c = new StringFormat())
            {
                c.Alignment = StringAlignment.Center;
                g.DrawString("It waits on this PC until your iPhone asks. Say Hey Siri, plonk.", hf, mb, new RectangleF(r.X + 28, cy + 120, r.Width - 56, 40), c);
            }
        }

        private static string SizeText(string path)
        {
            try
            {
                long n = new FileInfo(path).Length;
                return n >= 1048576 ? " · " + (n / 1048576.0).ToString("0.0") + " MB" : " · " + Math.Max(1, n / 1024) + " KB";
            }
            catch (Exception) { return ""; }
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

        private const float MaxW = 264, MaxImg = 170, Side = 14, PadX = 13, PadY = 9, R = 16, Tail = 5;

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
            tip.SetToolTip(this, item.Path != null || IsLink ? "Click to copy, double-click to open" : "Click to copy");

            ContextMenuStrip m = new ContextMenuStrip();
            m.Items.Add("Copy", null, delegate { DoCopy(); });
            if (IsLink) m.Items.Add("Open in browser", null, delegate { Theme.OpenLink(item.Text); });
            if (item.Out && item.Pending) m.Items.Add("Don't send", null, delegate { History.Cancel(item); });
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

        private bool IsLink { get { return item.Kind == "text" && Theme.IsLink(item.Text); } }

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
            if (e.Button != MouseButtons.Left) return;
            if (IsLink) Theme.OpenLink(item.Text);
            else if (item.Path != null) OpenFile();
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
                    bool link = IsLink && !item.Out;
                    using (Font f = link ? Theme.Underlined(14) : Theme.Text(14))
                    using (Brush ink = new SolidBrush(link ? Theme.Hex("#8fb3ff") : Color.White))
                        g.DrawString(Body(), f, ink, new RectangleF(box.X + PadX + TextLeft, box.Y + PadY, box.Width - 2 * PadX - TextLeft + 4, box.Height - PadY));
                }
            }

            bool justCopied = (DateTime.Now - copiedAt).TotalMilliseconds < 1400;
            string when = new DateTime(item.At).ToString("HH:mm");
            string meta;
            if (justCopied) meta = "Copied";
            else if (item.Out && item.Pending) meta = "Waiting for iPhone · say Hey Siri, plonk";
            else if (item.Out && item.DeliveredAt > 0) meta = "Delivered " + new DateTime(item.DeliveredAt).ToString("HH:mm");
            else if (item.Out) meta = "Sent " + when;
            else meta = IsLink ? when + " · link, double-click to open" : when;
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
