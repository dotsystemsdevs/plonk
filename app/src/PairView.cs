using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace Plonk
{
    // Pairing inside the history, as a live checklist: the QR code, then three rows that tick
    // themselves off as the PC sees the firewall, the setup page and the first screenshot.
    // No separate window, and no guessing whether it worked.
    internal sealed class PairView : Control
    {
        private readonly QrCode qr;
        private readonly string hostText;
        private readonly float s;
        private readonly Timer tick = new Timer();
        private long openedAt = DateTime.Now.Ticks;
        private float spin;
        private string hover = "";

        public event Action Done;
        public bool CanSkip;   // an iPhone has been paired before: offer "Later"

        private const float Qr = 150, RowH = 58;

        public PairView(Config config, float s)
        {
            this.s = s;
            string ip = Net.LanIp();
            hostText = ip + ":" + config.Port;
            qr = QrCode.EncodeText("http://" + hostText + "/setup?t=" + config.Token);
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            BackColor = Theme.Bg;
            tick.Interval = 60;
            tick.Tick += delegate { spin = (spin + 14) % 360; Invalidate(); };
        }

        // Shown again: start the checklist from now, so an old screenshot does not tick the last row.
        public void Restart()
        {
            openedAt = DateTime.Now.Ticks;
            Invalidate();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            if (Visible) tick.Start(); else tick.Stop();
        }

        // ---- what the PC has seen ----

        private bool FirewallOk { get { return Status.Firewall == 1; } }
        private bool FirewallBad { get { return Status.Firewall == 2; } }
        private bool PageOpened { get { return Status.SetupOpened > openedAt - TimeSpan.TicksPerMinute * 10; } }
        private bool ShotArrived { get { return Status.LastReceived > openedAt; } }
        public bool AllDone { get { return ShotArrived; } }

        private float W { get { return Width / s; } }
        private RectangleF QrCard { get { return new RectangleF((W - Qr) / 2, 16, Qr, Qr); } }
        private RectangleF List { get { return new RectangleF(16, 262, W - 32, RowH * 3); } }
        private RectangleF Btn { get { return new RectangleF(W - 16 - 104, Height / s - 52, 104, 36); } }
        private bool ShowBtn { get { return AllDone || CanSkip; } }

        private RectangleF Row(int i) { return new RectangleF(List.X, List.Y + i * RowH, List.Width, RowH); }

        private string Hit(Point p)
        {
            PointF q = new PointF(p.X / s, p.Y / s);
            if (ShowBtn && Btn.Contains(q)) return "btn";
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

        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = ""; Invalidate(); }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button != MouseButtons.Left) return;
            string h = Hit(e.Location);
            if (h == "btn") { if (Done != null) Done(); }
            else if (h == "fw")
                try { Process.Start("control.exe", "/name Microsoft.WindowsFirewall /page pageConfigureApps"); } catch (Exception) { }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);
            float w = W;

            using (Font title = Theme.Display(20))
            using (Font body = Theme.Text(13))
            using (Brush ink = new SolidBrush(Theme.Ink))
            using (Brush soft = new SolidBrush(Theme.Hex("#c9c9d1")))
            using (StringFormat c = new StringFormat())
            {
                c.Alignment = StringAlignment.Center;
                g.DrawString(AllDone ? "Your iPhone is set up" : "Pair your iPhone", title, ink, new RectangleF(0, 184, w, 30), c);
                string line = AllDone
                    ? "Screenshots land here by themselves. Type below to send to the iPhone."
                    : "Point the iPhone camera at the code.";
                g.DrawString(line, body, soft, new RectangleF(28, 216, w - 56, 40), c);
            }

            using (GraphicsPath box = Art.RoundRect(List.X, List.Y, List.Width, List.Height, 10))
            using (Pen edge = new Pen(Theme.Line)) g.DrawPath(edge, box);

            if (FirewallBad)
                DrawRow(g, 0, "bad", "Windows Firewall blocks plonk", "Click here, find plonk, tick Private", hover == "fw");
            else if (FirewallOk)
                DrawRow(g, 0, "done", "Windows lets the iPhone in", "Firewall allows plonk here", false);
            else
                DrawRow(g, 0, "active", "Checking Windows Firewall", "One moment", false);

            if (PageOpened)
                DrawRow(g, 1, "done", "iPhone opened the setup page", new DateTime(Status.SetupOpened).ToString("HH:mm"), false);
            else
                DrawRow(g, 1, "active", "Scan the code with the camera", "The setup page opens in Safari", false);

            if (ShotArrived)
                DrawRow(g, 2, "done", "First screenshot arrived", new DateTime(Status.LastReceived).ToString("HH:mm") + ", on your clipboard", false);
            else if (PageOpened)
                DrawRow(g, 2, "active", "Waiting for a screenshot", "Side button + volume up", false);
            else
                DrawRow(g, 2, "todo", "First screenshot", "After the steps on the iPhone", false);

            for (int i = 1; i < 3; i++)
                using (Pen sep = new Pen(Theme.Hex("#2a2a30"))) g.DrawLine(sep, List.X, Row(i).Y, List.Right, Row(i).Y);

            using (Font small = Theme.Text(12))
            using (Brush faint = new SolidBrush(Theme.Faint))
            {
                g.DrawString("This PC: " + hostText, small, faint, new PointF(18, Btn.Y + 9));
                if (!AllDone) g.DrawString("If Windows asks, allow plonk on private networks.", small, faint, new PointF(18, List.Bottom + 10));
            }
            if (ShowBtn)
            {
                Color fill = AllDone ? (hover == "btn" ? Theme.AccentHover : Theme.Accent) : (hover == "btn" ? Theme.SurfaceHover : Theme.Surface);
                using (GraphicsPath bp = Art.RoundRect(Btn.X, Btn.Y, Btn.Width, Btn.Height, 6))
                using (Brush b = new SolidBrush(fill)) g.FillPath(b, bp);
                using (Font bf = Theme.Semi(13.5f))
                    Theme.Centered(g, AllDone ? "Done" : "Later", bf, AllDone ? Color.White : Theme.Ink, Btn);
            }

            DrawQr(g);
        }

        private void DrawRow(Graphics g, int i, string state, string title, string sub, bool hot)
        {
            RectangleF r = Row(i);
            if (state == "active" || hot)
                using (GraphicsPath p = RowShape(r, i))
                using (Brush b = new SolidBrush(hot ? Theme.Hex("#3a2326") : Theme.Hex("#22283a"))) g.FillPath(b, p);

            RectangleF dot = new RectangleF(r.X + 14, r.Y + 17, 24, 24);
            if (state == "done")
            {
                using (Brush b = new SolidBrush(Theme.Hex("#1f7a50"))) g.FillEllipse(b, dot);
                using (Font f = Theme.Icons(11)) Theme.Centered(g, Theme.IcCheck, f, Color.White, new RectangleF(dot.X, dot.Y + 1, dot.Width, dot.Height));
            }
            else if (state == "bad")
            {
                using (Brush b = new SolidBrush(Theme.Hex("#b3404a"))) g.FillEllipse(b, dot);
                using (Font f = Theme.Icons(10)) Theme.Centered(g, Theme.IcClose, f, Color.White, new RectangleF(dot.X, dot.Y + 1, dot.Width, dot.Height));
            }
            else if (state == "active")
            {
                using (Pen ring = new Pen(Theme.Hex("#3a4a70"), 2.5f)) g.DrawEllipse(ring, RectangleF.Inflate(dot, -2, -2));
                using (Pen arc = new Pen(Theme.Accent, 2.5f)) { arc.StartCap = arc.EndCap = LineCap.Round; g.DrawArc(arc, RectangleF.Inflate(dot, -2, -2), spin, 100); }
            }
            else
            {
                using (Pen ring = new Pen(Theme.Line, 1.5f)) g.DrawEllipse(ring, RectangleF.Inflate(dot, -1, -1));
                using (Font f = Theme.Semi(11)) Theme.Centered(g, (i + 1).ToString(), f, Theme.Muted, dot);
            }

            using (Font tf = Theme.Semi(13.5f))
            using (Font sf = Theme.Text(12))
            using (Brush ink = new SolidBrush(state == "todo" ? Theme.Muted : Theme.Ink))
            using (Brush muted = new SolidBrush(state == "active" || hot ? Theme.Hex("#c9c9d1") : Theme.Muted))
            {
                g.DrawString(title, tf, ink, r.X + 50, r.Y + 10);
                g.DrawString(sub, sf, muted, new RectangleF(r.X + 50, r.Y + 31, r.Width - 60, 20));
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
            RectangleF card = QrCard;
            using (GraphicsPath p = Art.RoundRect(card.X, card.Y, card.Width, card.Height, 12))
                g.FillPath(Brushes.White, p);

            g.ResetTransform();
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            int n = qr.Size;
            int cardPx = (int)Math.Round(card.Width * s);
            int cardX = (int)Math.Round(card.X * s);
            int cardY = (int)Math.Round(card.Y * s);
            int mp = (int)Math.Floor((card.Width - 22) * s / n);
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

        protected override void Dispose(bool disposing)
        {
            if (disposing) tick.Dispose();
            base.Dispose(disposing);
        }
    }
}
