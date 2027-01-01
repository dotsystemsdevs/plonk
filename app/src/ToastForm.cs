using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace Plonk
{
    // The card that pops up bottom right when something arrives from the iPhone.
    public sealed class ToastForm : Form
    {
        private static ToastForm current;

        private static readonly Color Bg = ColorTranslator.FromHtml("#141417");
        private static readonly Color Line = ColorTranslator.FromHtml("#26262c");
        private static readonly Color Muted = ColorTranslator.FromHtml("#9a9aa3");
        private static readonly Color Ink = ColorTranslator.FromHtml("#f3f3f5");

        private const float W = 340, Pad = 16, ThumbH = 180, TextH = 64, BtnH = 38;

        private readonly RecentItem item;
        private readonly Action copy;
        private readonly string title;
        private readonly Image thumb;
        private readonly float s;
        private readonly Timer life = new Timer();
        private readonly Timer flash = new Timer();
        private RectangleF mediaRect, copyRect, openRect, closeRect;
        private string hover = "";
        private bool copied = true;
        private Point downAt;
        private bool down;

        public static void ShowFor(RecentItem item, string title, Action copy)
        {
            if (current != null && !current.IsDisposed) current.Close();
            current = new ToastForm(item, title, copy);
            current.Show();
        }

        private ToastForm(RecentItem item, string title, Action copy)
        {
            this.item = item;
            this.copy = copy;
            this.title = title;
            if (item.Kind == "image")
            {
                try { using (Image img = Image.FromFile(item.Path)) thumb = new Bitmap(img); }
                catch (Exception) { thumb = null; }
            }

            using (Graphics g = CreateGraphics()) s = g.DpiX / 96f;

            float mediaH = thumb != null ? ThumbH : TextH;
            float y = Pad + 24 + 10;
            mediaRect = new RectangleF(Pad, y, W - 2 * Pad, mediaH);
            y += mediaH + 12 + 20 + 12;
            bool canOpen = item.Kind != "text";
            float bw = canOpen ? (W - 2 * Pad - 10) / 2 : W - 2 * Pad;
            copyRect = new RectangleF(Pad, y, bw, BtnH);
            openRect = canOpen ? new RectangleF(Pad + bw + 10, y, bw, BtnH) : RectangleF.Empty;
            closeRect = new RectangleF(W - Pad - 20, Pad + 2, 20, 20);
            float h = y + BtnH + Pad;

            Text = "plonk";
            FormBorderStyle = FormBorderStyle.None;
            ShowInTaskbar = false;
            TopMost = true;
            StartPosition = FormStartPosition.Manual;
            BackColor = Bg;
            DoubleBuffered = true;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            ClientSize = new Size((int)Math.Round(W * s), (int)Math.Round(h * s));
            Rectangle wa = Screen.PrimaryScreen.WorkingArea;
            Location = new Point(wa.Right - Width - (int)(12 * s), wa.Bottom - Height - (int)(12 * s));
            using (GraphicsPath p = Art.RoundRect(0, 0, Width, Height, 14 * s)) Region = new Region(p);

            life.Interval = 12000;
            life.Tick += delegate { if (!Bounds.Contains(Cursor.Position)) Close(); };
            life.Start();
            flash.Interval = 1500;
            flash.Tick += delegate { flash.Stop(); copied = false; Invalidate(); };
            flash.Start();
            FormClosed += delegate { life.Dispose(); flash.Dispose(); if (thumb != null) thumb.Dispose(); if (current == this) current = null; };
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
            if (mediaRect.Contains(q) && item.Kind != "text") return "media";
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
                copied = true; flash.Stop(); flash.Start(); Invalidate();
            }
            else if (h == "open" || h == "media") Open();
        }

        private void Open()
        {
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
            life.Stop();
            try { DoDragDrop(d, DragDropEffects.Copy); }
            finally { life.Start(); }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Bg);
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.ScaleTransform(s, s);

            using (Pen border = new Pen(Line, 1))
            using (GraphicsPath p = Art.RoundRect(0.5f, 0.5f, Width / s - 1, Height / s - 1, 14))
                g.DrawPath(border, p);

            Art.DrawIcon(g, Pad, Pad, 24);

            using (Font tf = new Font("Segoe UI Semibold", 15, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font sub = new Font("Segoe UI", 13, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Font btn = new Font("Segoe UI Semibold", 14, FontStyle.Regular, GraphicsUnit.Pixel))
            using (Brush ink = new SolidBrush(Ink))
            using (Brush muted = new SolidBrush(Muted))
            using (StringFormat center = new StringFormat())
            {
                center.Alignment = StringAlignment.Center;
                center.LineAlignment = StringAlignment.Center;

                g.DrawString(title, tf, ink, new PointF(Pad + 34, Pad + 2));

                // close
                using (Pen x = new Pen(hover == "close" ? Ink : Muted, 1.6f))
                {
                    float cx = closeRect.X + 5, cy = closeRect.Y + 5;
                    g.DrawLine(x, cx, cy, cx + 10, cy + 10);
                    g.DrawLine(x, cx + 10, cy, cx, cy + 10);
                }

                // media
                using (GraphicsPath mp = Art.RoundRect(mediaRect.X, mediaRect.Y, mediaRect.Width, mediaRect.Height, 10))
                {
                    using (Brush well = new SolidBrush(ColorTranslator.FromHtml("#0b0b0d"))) g.FillPath(well, mp);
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
                        using (StringFormat lf = new StringFormat())
                        {
                            lf.Trimming = StringTrimming.EllipsisWord;
                            g.DrawString(t, sub, ink, new RectangleF(mediaRect.X + 12, mediaRect.Y + 10, mediaRect.Width - 24, mediaRect.Height - 20), lf);
                        }
                    }
                    if (hover == "media") using (Pen hp = new Pen(ColorTranslator.FromHtml("#4c8dff"), 1.5f)) g.DrawPath(hp, mp);
                }

                float ly = mediaRect.Bottom + 12;
                string hint = item.Kind == "text" ? "Copied. Press Ctrl+V to paste." : "Copied. Press Ctrl+V, or drag it into any app.";
                g.DrawString(hint, sub, muted, new PointF(Pad, ly));

                // Copy (primary)
                using (GraphicsPath bp = Art.RoundRect(copyRect.X, copyRect.Y, copyRect.Width, copyRect.Height, 10))
                using (Brush fill = new SolidBrush(hover == "copy" ? ColorTranslator.FromHtml("#e6e6ea") : Color.White))
                    g.FillPath(fill, bp);
                using (Brush dark = new SolidBrush(ColorTranslator.FromHtml("#0b0b0d")))
                    g.DrawString(copied ? "Copied" : "Copy", btn, dark, copyRect, center);

                // Open (secondary)
                if (!openRect.IsEmpty)
                {
                    using (GraphicsPath op = Art.RoundRect(openRect.X, openRect.Y, openRect.Width, openRect.Height, 10))
                    {
                        if (hover == "open") using (Brush hb = new SolidBrush(Line)) g.FillPath(hb, op);
                        using (Pen ob = new Pen(Line, 1)) g.DrawPath(ob, op);
                    }
                    g.DrawString("Open", btn, ink, openRect, center);
                }
            }
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape) Close();
            base.OnKeyDown(e);
        }
    }
}
