using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Plonk
{
    public sealed class PairForm : Form
    {
        private static PairForm current;

        private readonly QrCode qr;
        private readonly string hostText;
        private readonly float s;
        private bool hoverDone;

        private static readonly Color Bg = ColorTranslator.FromHtml("#0b0b0d");
        private static readonly Color Muted = ColorTranslator.FromHtml("#9a9aa3");
        private static readonly Color Ink = ColorTranslator.FromHtml("#f3f3f5");
        private static readonly RectangleF DoneRect = new RectangleF(130, 530, 160, 44);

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
            BackColor = Bg;
            FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = false;
            MinimizeBox = false;
            StartPosition = FormStartPosition.CenterScreen;
            ClientSize = new Size((int)Math.Round(420 * s), (int)Math.Round(600 * s));
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            KeyPreview = true;
            FormClosed += delegate { current = null; };
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            int on = 1;
            Native.DwmSetWindowAttribute(Handle, 20, ref on, 4); // dark title bar
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (keyData == Keys.Enter || keyData == Keys.Escape) { Close(); return true; }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        private bool InDone(Point p)
        {
            return DoneRect.Contains(p.X / s, p.Y / s);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            bool h = InDone(e.Location);
            Cursor = h ? Cursors.Hand : Cursors.Default;
            if (h != hoverDone) { hoverDone = h; Invalidate(); }
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            base.OnMouseClick(e);
            if (e.Button == MouseButtons.Left && InDone(e.Location)) Close();
        }

        private void Centered(Graphics g, string text, Font f, Brush b, float y, float h, float width)
        {
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Near;
                g.DrawString(text, f, b, new RectangleF((420 - width) / 2, y, width, h), sf);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Bg);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.ScaleTransform(s, s);

            Art.DrawIcon(g, 186, 36, 48);

            using (Font title = new Font("Segoe UI Semibold", 26, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font sub = new Font("Segoe UI", 15, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font small = new Font("Segoe UI", 13, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font hint = new Font("Segoe UI", 12.5f, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font btn = new Font("Segoe UI Semibold", 16, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Brush ink = new SolidBrush(Ink))
            using (Brush muted = new SolidBrush(Muted))
            {
                Centered(g, "Pair your iPhone", title, ink, 96, 36, 380);
                Centered(g, "Scan with your iPhone camera", sub, muted, 134, 24, 380);
                Centered(g, hostText, small, muted, 452, 20, 380);
                Centered(g, "If Windows asks, allow plonk on private networks.", hint, muted, 482, 40, 320);

                // Done button
                using (GraphicsPath p = Art.RoundRect(DoneRect.X, DoneRect.Y, DoneRect.Width, DoneRect.Height, 12))
                using (Brush fill = new SolidBrush(hoverDone ? ColorTranslator.FromHtml("#e6e6ea") : Color.White))
                    g.FillPath(fill, p);
                using (Brush dark = new SolidBrush(Bg))
                using (StringFormat sf = new StringFormat())
                {
                    sf.Alignment = StringAlignment.Center;
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString("Done", btn, dark, DoneRect, sf);
                }
            }

            // White card with rounded corners (smooth), then crisp modules in whole device pixels.
            RectangleF card = new RectangleF(78, 176, 264, 264);
            using (GraphicsPath p = Art.RoundRect(card.X, card.Y, card.Width, card.Height, 20))
                g.FillPath(Brushes.White, p);

            g.ResetTransform();
            g.SmoothingMode = SmoothingMode.None;
            g.PixelOffsetMode = PixelOffsetMode.None;
            int n = qr.Size;
            int cardPx = (int)Math.Round(card.Width * s);
            int cardX = (int)Math.Round(card.X * s);
            int cardY = (int)Math.Round(card.Y * s);
            int mp = (int)Math.Floor(216 * s / n);
            if (mp < 1) mp = 1;
            int qrPx = mp * n;
            int ox = cardX + (cardPx - qrPx) / 2;
            int oy = cardY + (cardPx - qrPx) / 2;
            using (Brush dark = new SolidBrush(ColorTranslator.FromHtml("#0b0b0d")))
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
