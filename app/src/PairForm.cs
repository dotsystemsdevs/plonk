using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Plonk
{
    // Pairing as a live checklist: the QR code, then three rows that tick themselves off as the
    // PC sees the firewall, the setup page and the first screenshot. No guessing whether it worked.
    public sealed class PairForm : Form
    {
        private static PairForm current;

        private readonly QrCode qr;
        private readonly string hostText;
        private readonly float s;
        private readonly long openedAt = DateTime.Now.Ticks;
        private readonly Timer tick = new Timer();
        private float spin;
        private string hover = "";

        private const float W = 560, H = 566;
        private static readonly RectangleF QrCard = new RectangleF(40, 28, 180, 180);
        private static readonly RectangleF List = new RectangleF(40, 244, 480, 204);
        private static readonly RectangleF Btn = new RectangleF(392, 508, 128, 38);

        public static void ShowSingle(Config config, Icon icon)
        {
            if (current != null && !current.IsDisposed)
            {
                if (current.WindowState == FormWindowState.Minimized) current.WindowState = FormWindowState.Normal;
                current.Activate();
                return;
            }
            current = new PairForm(config, icon);
            current.Show();
            current.Activate();
        }

        private PairForm(Config config, Icon icon)
        {
            string ip = Net.LanIp();
            hostText = ip + ":" + config.Port;
            qr = QrCode.EncodeText("http://" + hostText + "/setup?t=" + config.Token);

            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;

            Text = "plonk";
            Icon = icon;
            BackColor = Theme.Bg;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)Math.Round(W * s), (int)Math.Round(H * s));
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            KeyPreview = true;

            tick.Interval = 60;
            tick.Tick += delegate { spin = (spin + 14) % 360; Invalidate(); if (AllDone) tick.Stop(); };
            tick.Start();
            FormClosed += delegate { tick.Dispose(); current = null; };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            Theme.DarkTitle(Handle);
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter || keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        // ---- what the PC has seen ----

        private bool FirewallOk { get { return Status.Firewall == 1; } }
        private bool FirewallBad { get { return Status.Firewall == 2; } }
        private bool PageOpened { get { return Status.SetupOpened > openedAt - TimeSpan.TicksPerMinute * 10; } }
        private bool ShotArrived { get { return Status.LastReceived > openedAt; } }
        private bool AllDone { get { return ShotArrived; } }

        private RectangleF Row(int i) { return new RectangleF(List.X, List.Y + i * 68, List.Width, 68); }

        private string Hit(Point p)
        {
            PointF q = new PointF(p.X / s, p.Y / s);
            if (Btn.Contains(q)) return "btn";
            if (FirewallBad && Row(0).Contains(q)) return "fw";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            string h = Hit(e.Location);
            Cursor = h.Length > 0 ? Cursors.Hand : Cursors.Default;
            if (h != hover) { hover = h; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            string h = Hit(e.Location);
            if (h == "btn") Close();
            else if (h == "fw")
                try { Process.Start("control.exe", "/name Microsoft.WindowsFirewall /page pageConfigureApps"); } catch (Exception) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);

            // Heading next to the code.
            using (Font title = Theme.Display(26))
            using (Font body = Theme.Text(14.5f))
            using (Brush ink = new SolidBrush(Theme.Ink))
            using (Brush soft = new SolidBrush(Theme.Hex("#c9c9d1")))
            {
                g.DrawString(AllDone ? "Your iPhone is set up" : "Pair your iPhone", title, ink, new RectangleF(244, 36, 280, 70));
                string line = AllDone
                    ? "Screenshots now land here by themselves. Sending from the PC: Send clipboard in the history."
                    : "Point the iPhone camera at the code. The page that opens walks you through it, and this window follows along.";
                g.DrawString(line, body, soft, new RectangleF(246, AllDone ? 110 : 80, 276, 120));
            }

            // The rows.
            using (GraphicsPath box = Art.RoundRect(List.X, List.Y, List.Width, List.Height, 10))
            using (Pen edge = new Pen(Theme.Line)) g.DrawPath(edge, box);

            if (FirewallBad)
                DrawRow(g, 0, "bad", "Windows Firewall blocks plonk", "Click here, find plonk and tick Private", hover == "fw");
            else if (FirewallOk)
                DrawRow(g, 0, "done", "Windows lets the iPhone in", "Firewall allows plonk on this network", false);
            else
                DrawRow(g, 0, "active", "Checking Windows Firewall", "One moment", false);

            if (PageOpened)
                DrawRow(g, 1, "done", "iPhone opened the setup page", new DateTime(Status.SetupOpened).ToString("HH:mm"), false);
            else
                DrawRow(g, 1, "active", "Scan the code with the iPhone camera", "The setup page opens in Safari", false);

            if (ShotArrived)
                DrawRow(g, 2, "done", "First screenshot arrived", new DateTime(Status.LastReceived).ToString("HH:mm") + ". It is on your clipboard.", false);
            else if (PageOpened)
                DrawRow(g, 2, "active", "Waiting for your first screenshot", "Finish the steps, then press side button + volume up", false);
            else
                DrawRow(g, 2, "todo", "First screenshot", "Comes after the steps on the iPhone", false);

            for (int i = 1; i < 3; i++)
                using (Pen sep = new Pen(Theme.Hex("#2a2a30"))) g.DrawLine(sep, List.X, Row(i).Y, List.Right, Row(i).Y);

            // Footer: a command bar like Windows 11 dialogs.
            using (Brush well = new SolidBrush(Theme.Well)) g.FillRectangle(well, 0, 490, W, H - 490);
            using (Pen ln = new Pen(Theme.Line)) g.DrawLine(ln, 0, 490, W, 490);
            using (Font small = Theme.Text(12.5f))
            using (Brush faint = new SolidBrush(Theme.Hex("#8b8b95")))
            {
                g.DrawString("This PC: " + hostText, small, faint, new PointF(40, Btn.Y + 10));
                g.DrawString("If Windows asks, allow plonk on private networks.", small, faint, new PointF(40, List.Bottom + 14));
            }
            Color fill = AllDone ? (hover == "btn" ? Theme.AccentHover : Theme.Accent) : (hover == "btn" ? Theme.SurfaceHover : Theme.Surface);
            using (GraphicsPath bp = Art.RoundRect(Btn.X, Btn.Y, Btn.Width, Btn.Height, 6))
            using (Brush b = new SolidBrush(fill)) g.FillPath(b, bp);
            using (Font bf = Theme.Semi(14))
                Theme.Centered(g, AllDone ? "Done" : "Do it later", bf, AllDone ? Color.White : Theme.Ink, Btn);

            DrawQr(g);
        }

        private void DrawRow(Graphics g, int i, string state, string title, string sub, bool hot)
        {
            RectangleF r = Row(i);
            if (state == "active" || hot)
                using (GraphicsPath p = RowShape(r, i))
                using (Brush b = new SolidBrush(hot ? Theme.Hex("#3a2326") : Theme.Hex("#22283a"))) g.FillPath(b, p);

            RectangleF dot = new RectangleF(r.X + 16, r.Y + 21, 26, 26);
            if (state == "done")
            {
                using (Brush b = new SolidBrush(Theme.Hex("#1f7a50"))) g.FillEllipse(b, dot);
                using (Font f = Theme.Icons(12)) Theme.Centered(g, Theme.IcCheck, f, Color.White, new RectangleF(dot.X, dot.Y + 1, dot.Width, dot.Height));
            }
            else if (state == "bad")
            {
                using (Brush b = new SolidBrush(Theme.Hex("#b3404a"))) g.FillEllipse(b, dot);
                using (Font f = Theme.Icons(11)) Theme.Centered(g, Theme.IcClose, f, Color.White, new RectangleF(dot.X, dot.Y + 1, dot.Width, dot.Height));
            }
            else if (state == "active")
            {
                using (Pen ring = new Pen(Theme.Hex("#3a4a70"), 2.5f)) g.DrawEllipse(ring, RectangleF.Inflate(dot, -2, -2));
                using (Pen arc = new Pen(Theme.Accent, 2.5f)) { arc.StartCap = arc.EndCap = LineCap.Round; g.DrawArc(arc, RectangleF.Inflate(dot, -2, -2), spin, 100); }
            }
            else
            {
                using (Pen ring = new Pen(Theme.Line, 1.5f)) g.DrawEllipse(ring, RectangleF.Inflate(dot, -1, -1));
                using (Font f = Theme.Semi(12)) Theme.Centered(g, (i + 1).ToString(), f, Theme.Muted, dot);
            }

            using (Font tf = Theme.Semi(14))
            using (Font sf = Theme.Text(12.5f))
            using (Brush ink = new SolidBrush(state == "todo" ? Theme.Muted : Theme.Ink))
            using (Brush muted = new SolidBrush(state == "active" || hot ? Theme.Hex("#c9c9d1") : Theme.Muted))
            {
                g.DrawString(title, tf, ink, r.X + 56, r.Y + 14);
                g.DrawString(sub, sf, muted, new RectangleF(r.X + 56, r.Y + 36, r.Width - 72, 20));
            }
        }

        // Rows fill to the rounded outline: the first and last take its corners.
        private static GraphicsPath RowShape(RectangleF r, int i)
        {
            RectangleF a = RectangleF.Inflate(r, -1, 0);
            float top = i == 0 ? 9 : 0.01f, bottom = i == 2 ? 9 : 0.01f;
            if (i == 0) a = new RectangleF(a.X, a.Y + 1, a.Width, a.Height - 1);
            if (i == 2) a = new RectangleF(a.X, a.Y, a.Width, a.Height - 1);
            return Art.RoundRect(a.X, a.Y, a.Width, a.Height, top, top, bottom, bottom);
        }

        // White card with rounded corners, then crisp modules in whole device pixels.
        private void DrawQr(Graphics g)
        {
            using (GraphicsPath p = Art.RoundRect(QrCard.X, QrCard.Y, QrCard.Width, QrCard.Height, 12))
                g.FillPath(Brushes.White, p);

            g.ResetTransform();
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            int n = qr.Size;
            int cardPx = (int)Math.Round(QrCard.Width * s);
            int cardX = (int)Math.Round(QrCard.X * s);
            int cardY = (int)Math.Round(QrCard.Y * s);
            int mp = (int)Math.Floor(156 * s / n);
            if (mp < 1) mp = 1;
            int qrPx = mp * n;
            int ox = cardX + (cardPx - qrPx) / 2;
            int oy = cardY + (cardPx - qrPx) / 2;
            using (Brush dark = new SolidBrush(Theme.Hex("#0b0b0d")))
            {
                for (int y = 0; y < n; y++)
                {
                    int x = 0;
                    while (x < n)
                    {
                        if (!qr.Get(x, y)) { x++; continue; }
                        int start = x;
                        while (x < n && qr.Get(x, y)) x++;
                        g.FillRectangle(dark, ox + start * mp, oy + y * mp, (x - start) * mp, mp);
                    }
                }
            }
        }
    }
}
