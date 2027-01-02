using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;

namespace Plonk
{
    // The card that pops up bottom right when something arrives from the iPhone,
    // shaped like a Windows 11 notification. A thin line along the bottom shows how long
    // it stays; it pauses while the mouse is on the card.
    public sealed class ToastForm : Form
    {
        private static ToastForm current;

        private const float W = 360, Pad = 16, ThumbH = 190, TextH = 72, BtnH = 36;
        private const int LifeMs = 12000;

        private readonly RecentItem item;
        private readonly Action copy;
        private readonly string title;
        private readonly Image thumb;
        private readonly float s;
        private readonly Timer tick = new Timer();
        private RectangleF mediaRect, copyRect, openRect, closeRect;
        private string hover = "";
        private DateTime copiedAt;
        private int left = LifeMs;
        private DateTime last = DateTime.Now;
        private bool dragging, rounded;
        private Point downAt;
        private bool down;
        private readonly bool link;   // a lone web address: Open in browser is the main action

        public static void ShowFor(RecentItem item, string title, Action copy)
        {
            if (current != null && !current.IsDisposed) current.Close();
            current = new ToastForm(item, title, copy);
            current.Show();
            Theme.SlideIn(current, current.Sc(28), 0);
        }

        private ToastForm(RecentItem item, string title, Action copy)
        {
            this.item = item;
            this.copy = copy;
            link = item.Kind == "text" && Theme.IsLink(item.Text);
            this.title = link ? "Link from iPhone" : title;
            copiedAt = DateTime.Now; // it is on the clipboard already when the card appears
            if (item.Kind == "image")
            {
                try { using (Image img = Image.FromFile(item.Path)) thumb = new Bitmap(img); }
                catch (Exception) { thumb = null; }
            }

            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;

            float mediaH = thumb != null ? ThumbH : TextH;
            float y = Pad + 20 + 12;
            mediaRect = new RectangleF(Pad, y, W - 2 * Pad, mediaH);
            y += mediaH + 10 + 18 + 12;
            bool canOpen = item.Kind != "text" || link;
            float bw = canOpen ? (W - 2 * Pad - 8) / 2 : W - 2 * Pad;
            RectangleF leftBtn = new RectangleF(Pad, y, bw, BtnH), rightBtn = new RectangleF(Pad + bw + 8, y, bw, BtnH);
            copyRect = link ? rightBtn : leftBtn;
            openRect = !canOpen ? RectangleF.Empty : link ? leftBtn : rightBtn;
            closeRect = new RectangleF(W - Pad - 26, Pad - 4, 28, 28);
            float h = y + BtnH + Pad + 2;

            Text = "plonk";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Theme.Bg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            ClientSize = new Size(Sc(W), Sc(h));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - Sc(12), wa.Bottom - Height - Sc(12));

            tick.Interval = 40;
            tick.Tick += delegate
            {
                DateTime now = DateTime.Now;
                int dt = (int)(now - last).TotalMilliseconds;
                last = now;
                if (!dragging && !Bounds.Contains(Cursor.Position)) left -= dt;
                if (left <= 0) { Close(); return; }
                Invalidate();
            };
            tick.Start();
            FormClosed += delegate { tick.Dispose(); if (thumb != null) thumb.Dispose(); if (current == this) current = null; };
        }

        private int Sc(float v) { return (int)Math.Round(v * s); }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            rounded = Theme.Round(Handle, false);
            if (!rounded) using (GraphicsPath p = Art.RoundRect(0, 0, Width, Height, 8 * s)) Region = new Region(p);
        }

        protected override bool ShowWithoutActivation { get { return true; } }

        protected override CreateParams CreateParams
        {
            get
            {
                CreateParams cp = base.CreateParams;
                cp.ExStyle |= 0x80 | 0x08000000; // tool window, no activate
                return cp;
            }
        }

        private string Hit(Point p)
        {
            PointF q = new PointF(p.X / s, p.Y / s);
            if (closeRect.Contains(q)) return "close";
            if (copyRect.Contains(q)) return "copy";
            if (!openRect.IsEmpty && openRect.Contains(q)) return "open";
            if (mediaRect.Contains(q) && (item.Kind != "text" || link)) return "media";
            return "";
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (down && hover == "media" && (Math.Abs(e.X - downAt.X) > 5 || Math.Abs(e.Y - downAt.Y) > 5))
            {
                down = false;
                StartDrag();
                return;
            }
            string h = Hit(e.Location);
            if (h != hover) { hover = h; Cursor = h.Length > 0 ? Cursors.Hand : Cursors.Default; Invalidate(); }
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            base.OnMouseLeave(e);
            hover = ""; Invalidate();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            down = true; downAt = e.Location;
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (!down) return;
            down = false;
            string h = Hit(e.Location);
            if (h == "close") Close();
            else if (h == "copy")
            {
                try { copy(); } catch (Exception) { }
                copiedAt = DateTime.Now; Invalidate();
            }
            else if (h == "open" || h == "media") Open();
        }

        private void Open()
        {
            if (link) { Theme.OpenLink(item.Text); Close(); return; }
            try { if (File.Exists(item.Path)) Process.Start(item.Path); } catch (Exception) { }
            Close();
        }

        private void StartDrag()
        {
            if (item.Path == null || !File.Exists(item.Path)) return;
            DataObject d = new DataObject();
            System.Collections.Specialized.StringCollection sc = new System.Collections.Specialized.StringCollection();
            sc.Add(item.Path);
            d.SetFileDropList(sc);
            Bitmap own = thumb != null ? new Bitmap(thumb) : null;
            if (own != null) d.SetImage(own);
            dragging = true;
            try { DoDragDrop(d, DragDropEffects.Copy); }
            finally { dragging = false; last = DateTime.Now; }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Theme.Bg);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);
            float w = Width / s, h = Height / s;

            if (!rounded)
                using (Pen border = new Pen(Theme.Line, 1))
                using (GraphicsPath p = Art.RoundRect(0.5f, 0.5f, w - 1, h - 1, 8))
                    g.DrawPath(border, p);

            // Header: app mark, what arrived, when, close.
            Art.DrawIcon(g, Pad, Pad, 20);
            using (Font tf = Theme.Semi(13.5f))
            using (Font sf = Theme.Text(12))
            using (Brush ink = new SolidBrush(Theme.Ink))
            using (Brush faint = new SolidBrush(Theme.Faint))
            {
                g.DrawString(title, tf, ink, Pad + 28, Pad + 0.5f);
                float tw = g.MeasureString(title, tf).Width;
                g.DrawString("now", sf, faint, Pad + 28 + tw + 2, Pad + 2);
            }
            if (hover == "close")
                using (GraphicsPath cp = Art.RoundRect(closeRect.X, closeRect.Y, closeRect.Width, closeRect.Height, 5))
                using (Brush hb = new SolidBrush(Theme.SurfaceHover)) g.FillPath(hb, cp);
            using (Font ic = Theme.Icons(11))
                Theme.Centered(g, Theme.IcClose, ic, hover == "close" ? Theme.Ink : Theme.Muted, closeRect);

            // What arrived.
            using (GraphicsPath mp = Art.RoundRect(mediaRect.X, mediaRect.Y, mediaRect.Width, mediaRect.Height, 8))
            {
                using (Brush well = new SolidBrush(Theme.Well)) g.FillPath(well, mp);
                if (thumb != null)
                {
                    float k = Math.Min(mediaRect.Width / thumb.Width, mediaRect.Height / thumb.Height);
                    float tw = thumb.Width * k, th = thumb.Height * k;
                    RectangleF r = new RectangleF(mediaRect.X + (mediaRect.Width - tw) / 2, mediaRect.Y + (mediaRect.Height - th) / 2, tw, th);
                    GraphicsState st = g.Save();
                    g.SetClip(mp);
                    g.DrawImage(thumb, r);
                    g.Restore(st);
                }
                else
                {
                    string t = item.Kind == "text" ? (item.Text ?? "") : (item.Label ?? "");
                    if (t.Length > 160) t = t.Substring(0, 160) + "...";
                    using (Font bf = Theme.Text(14))
                    using (Brush ink = new SolidBrush(link ? Theme.Hex("#8fb3ff") : Theme.Ink))
                    using (StringFormat lf = new StringFormat())
                    {
                        lf.Trimming = StringTrimming.EllipsisWord;
                        g.DrawString(t, bf, ink, new RectangleF(mediaRect.X + 12, mediaRect.Y + 10, mediaRect.Width - 24, mediaRect.Height - 18), lf);
                    }
                }
                using (Pen edge = new Pen(hover == "media" ? Theme.Accent : Theme.Line, hover == "media" ? 2f : 1f)) g.DrawPath(edge, mp);
            }

            // Status line.
            bool fresh = (DateTime.Now - copiedAt).TotalMilliseconds < 1600;
            float ly = mediaRect.Bottom + 10;
            string hint = link ? "On your clipboard too." : item.Kind == "text" ? "On your clipboard. Ctrl+V to paste." : "On your clipboard. Ctrl+V, or drag it into any app.";
            using (Font ic = Theme.Icons(11))
            using (Font sf = Theme.Text(12.5f))
            using (Brush ok = new SolidBrush(fresh ? Theme.Ink : Theme.Muted))
            using (Brush muted = new SolidBrush(Theme.Muted))
            {
                g.DrawString(Theme.IcCheck, ic, ok, Pad, ly + 3);
                g.DrawString(hint, sf, muted, Pad + 17, ly);
            }

            // Buttons: Copy is the one thing you came for, Open is there if you want it.
            Button(g, copyRect, fresh ? "Copied" : "Copy", !link, hover == "copy");
            if (!openRect.IsEmpty) Button(g, openRect, link ? "Open in browser" : "Open", link, hover == "open");

            // Time left, as a thin accent line that shrinks from the right.
            float frac = Math.Max(0, Math.Min(1, left / (float)LifeMs));
            using (Brush lb = new SolidBrush(Color.FromArgb(150, Theme.Accent)))
                g.FillRectangle(lb, 0, h - 2, w * frac, 2);
        }

        private static void Button(Graphics g, RectangleF r, string text, bool primary, bool hot)
        {
            Color fill = primary ? (hot ? Theme.AccentHover : Theme.Accent) : (hot ? Theme.SurfaceHover : Theme.Surface);
            using (GraphicsPath p = Art.RoundRect(r.X, r.Y, r.Width, r.Height, 6))
            using (Brush b = new SolidBrush(fill))
                g.FillPath(b, p);
            using (Font f = Theme.Semi(13.5f))
                Theme.Centered(g, text, f, primary ? Color.White : Theme.Ink, r);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }
    }
}
