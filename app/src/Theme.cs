using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Windows.Forms;

namespace Plonk
{
    // One look for every window: the Windows 11 flyout surfaces, Segoe UI Variable and the
    // system icon font, with the plonk blue as the only accent.
    public static class Theme
    {
        public static readonly Color Bg = Hex("#1f1f23");
        public static readonly Color Well = Hex("#161619");
        public static readonly Color Surface = Hex("#2c2c32");
        public static readonly Color SurfaceHover = Hex("#36363d");
        public static readonly Color Line = Hex("#34343b");
        public static readonly Color Ink = Hex("#f4f4f6");
        public static readonly Color Muted = Hex("#a3a3ad");
        public static readonly Color Faint = Hex("#72727c");
        public static readonly Color Accent = Hex("#2f6fe6");
        public static readonly Color AccentHover = Hex("#4080f2");

        public const string IcClose = "", IcDelete = "", IcQr = "", IcCheck = "",
            IcOpen = "", IcPhone = "", IcFile = "", IcPin = "",
            IcPaste = "\uE77F", IcOpenFile = "\uE8E5", IcSearch = "\uE721", IcLink = "\uE71B", IcAdd = "\uE710", IcSend = "\uE724";

        private static readonly string text, semi, display, icons;

        static Theme()
        {
            text = Has("Segoe UI Variable Text") ? "Segoe UI Variable Text" : "Segoe UI";
            semi = Has("Segoe UI Variable Text Semibold") ? "Segoe UI Variable Text Semibold" : "Segoe UI Semibold";
            display = Has("Segoe UI Variable Display Semib") ? "Segoe UI Variable Display Semib" : "Segoe UI Semibold";
            icons = Has("Segoe Fluent Icons") ? "Segoe Fluent Icons" : "Segoe MDL2 Assets";
        }

        private static bool Has(string name)
        {
            try { using (FontFamily f = new FontFamily(name)) return f.Name == name; }
            catch (Exception) { return false; }
        }

        public static Color Hex(string h) { return ColorTranslator.FromHtml(h); }

        // One web address and nothing else, so a card can offer Open in browser.
        public static bool IsLink(string t)
        {
            if (t == null) return false;
            t = t.Trim();
            if (t.Length < 8 || t.Length > 2000 || t.IndexOfAny(new char[] { ' ', '\n', '\r', '\t' }) >= 0) return false;
            Uri u;
            return Uri.TryCreate(t, UriKind.Absolute, out u) && (u.Scheme == "http" || u.Scheme == "https");
        }

        public static void OpenLink(string t)
        {
            try { if (IsLink(t)) System.Diagnostics.Process.Start(t.Trim()); } catch (Exception) { }
        }

        public static Font Text(float px) { return new Font(text, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Underlined(float px) { return new Font(text, px, FontStyle.Underline, GraphicsUnit.Pixel); }
        public static Font Semi(float px) { return new Font(semi, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Display(float px) { return new Font(display, px, FontStyle.Regular, GraphicsUnit.Pixel); }
        public static Font Icons(float px) { return new Font(icons, px, FontStyle.Regular, GraphicsUnit.Pixel); }

        public static void Prepare(Graphics g)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }

        public static void Centered(Graphics g, string s, Font f, Color c, RectangleF r)
        {
            using (Brush b = new SolidBrush(c))
            using (StringFormat sf = new StringFormat())
            {
                sf.Alignment = StringAlignment.Center;
                sf.LineAlignment = StringAlignment.Center;
                sf.FormatFlags = StringFormatFlags.NoWrap;
                g.DrawString(s, f, b, r, sf);
            }
        }

        // Smooth Windows 11 corners and a hairline border drawn by the system. False on Windows 10.
        public static bool Round(IntPtr hwnd, bool small)
        {
            try
            {
                int pref = small ? 3 : 2;
                if (Native.DwmSetWindowAttribute(hwnd, 33, ref pref, 4) != 0) return false;
                int border = Line.R | (Line.G << 8) | (Line.B << 16);
                Native.DwmSetWindowAttribute(hwnd, 34, ref border, 4);
                return true;
            }
            catch (Exception) { return false; }
        }

        // Title bar in the same colour as the window, so it reads as one surface.
        public static void DarkTitle(IntPtr hwnd)
        {
            try
            {
                int on = 1;
                Native.DwmSetWindowAttribute(hwnd, 20, ref on, 4);
                int cap = Bg.R | (Bg.G << 8) | (Bg.B << 16);
                Native.DwmSetWindowAttribute(hwnd, 35, ref cap, 4);
            }
            catch (Exception) { }
        }

        // Comes in the way Windows flyouts do: a short slide with a fade, about 160 ms.
        public static void SlideIn(Form f, int dx, int dy)
        {
            Point end = f.Location;
            f.Opacity = 0;
            f.Location = new Point(end.X + dx, end.Y + dy);
            DateTime start = DateTime.Now;
            Timer t = new Timer();
            t.Interval = 10;
            t.Tick += delegate
            {
                if (f.IsDisposed) { t.Dispose(); return; }
                double k = Math.Min(1, (DateTime.Now - start).TotalMilliseconds / 160.0);
                double e = 1 - Math.Pow(1 - k, 3);
                f.Opacity = e;
                f.Location = new Point(end.X + (int)Math.Round(dx * (1 - e)), end.Y + (int)Math.Round(dy * (1 - e)));
                if (k >= 1) { t.Stop(); t.Dispose(); f.Opacity = 1; }
            };
            t.Start();
        }
    }

    // Dark menus for the tray and the right-click on history items, drawn like Windows 11 menus.
    internal sealed class DarkMenu : ToolStripProfessionalRenderer
    {
        public static void Apply(ToolStrip m)
        {
            m.Renderer = new DarkMenu();
            m.BackColor = Theme.Surface;
            m.ForeColor = Theme.Ink;
            m.Font = Theme.Text(13.5f);
            m.Padding = new Padding(4, 4, 4, 4);
            ToolStripDropDownMenu dd = m as ToolStripDropDownMenu;
            if (dd != null) { dd.ShowImageMargin = false; dd.ShowCheckMargin = true; }
            m.HandleCreated += delegate { Theme.Round(m.Handle, true); };
            foreach (ToolStripItem it in m.Items)
            {
                it.ForeColor = Theme.Ink;
                it.Padding = new Padding(2, 5, 8, 5);
                ToolStripMenuItem mi = it as ToolStripMenuItem;
                if (mi != null && mi.HasDropDownItems) Apply(mi.DropDown);
            }
        }

        protected override void OnRenderToolStripBackground(ToolStripRenderEventArgs e) { e.Graphics.Clear(Theme.Surface); }
        protected override void OnRenderToolStripBorder(ToolStripRenderEventArgs e) { }
        protected override void OnRenderImageMargin(ToolStripRenderEventArgs e) { }

        protected override void OnRenderMenuItemBackground(ToolStripItemRenderEventArgs e)
        {
            if (!e.Item.Selected || !e.Item.Enabled) return;
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath p = Art.RoundRect(3, 1, e.Item.Width - 6, e.Item.Height - 2, 4))
            using (Brush b = new SolidBrush(Theme.SurfaceHover)) e.Graphics.FillPath(b, p);
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Ink : Theme.Faint;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderSeparator(ToolStripSeparatorRenderEventArgs e)
        {
            int y = e.Item.Height / 2;
            using (Pen p = new Pen(Theme.Line)) e.Graphics.DrawLine(p, 8, y, e.Item.Width - 8, y);
        }

        protected override void OnRenderItemCheck(ToolStripItemImageRenderEventArgs e)
        {
            using (Font f = Theme.Icons(11))
                Theme.Centered(e.Graphics, Theme.IcCheck, f, Theme.Ink, e.ImageRectangle);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Muted;
            base.OnRenderArrow(e);
        }
    }

    // A filled button with an optional glyph: the accent for the one main action, grey for the rest.
    // Round send button at the end of the message box: blue when there is something to send.
    internal sealed class SendButton : Control
    {
        private readonly float s;
        private bool hover, ready;
        public bool Ready { get { return ready; } set { if (ready != value) { ready = value; Invalidate(); } } }

        public SendButton(float s)
        {
            this.s = s;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer, true);
            Size = new Size((int)Math.Round(36 * s), (int)Math.Round(36 * s));
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
            AccessibleName = "Send";
            AccessibleRole = AccessibleRole.PushButton;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);
            float w = Width / s, h = Height / s;
            Color fill = ready ? (hover ? Theme.AccentHover : Theme.Accent) : Theme.Surface;
            using (Brush b = new SolidBrush(fill)) g.FillEllipse(b, 0.5f, 0.5f, w - 1, h - 1);
            using (Font f = Theme.Icons(14))
                Theme.Centered(g, Theme.IcSend, f, ready ? Color.White : Theme.Faint, new RectangleF(1, 1, w, h));
        }
    }

    internal sealed class PillButton : Control
    {
        private readonly string glyph;
        private readonly bool primary;
        private readonly float s;
        private bool hover, press;

        public PillButton(string text, string glyph, bool primary, float s)
        {
            Text = text;
            this.glyph = glyph;
            this.primary = primary;
            this.s = s;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
            AccessibleName = text;
            AccessibleRole = AccessibleRole.PushButton;
            TabStop = true;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; press = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); press = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); press = false; Invalidate(); }
        protected override void OnKeyUp(KeyEventArgs e) { base.OnKeyUp(e); if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) OnClick(EventArgs.Empty); }
        protected override void OnGotFocus(EventArgs e) { base.OnGotFocus(e); Invalidate(); }
        protected override void OnLostFocus(EventArgs e) { base.OnLostFocus(e); Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);
            float w = Width / s, h = Height / s;
            Color fill = primary ? (hover ? Theme.AccentHover : Theme.Accent) : (hover ? Theme.SurfaceHover : Theme.Surface);
            if (press) fill = primary ? Theme.Accent : Theme.Surface;
            using (GraphicsPath p = Art.RoundRect(0.5f, 0.5f, w - 1, h - 1, 6))
            {
                using (Brush b = new SolidBrush(fill)) g.FillPath(b, p);
                if (Focused) using (Pen fp = new Pen(Theme.Ink, 1.5f)) g.DrawPath(fp, p);
            }
            Color ink = primary ? Color.White : Theme.Ink;
            using (Font tf = Theme.Semi(13.5f))
            using (Font gf = Theme.Icons(14))
            {
                float tw = g.MeasureString(Text, tf).Width;
                float gw = glyph != null ? 22 : 0;
                float x = (w - tw - gw) / 2;
                if (glyph != null) Theme.Centered(g, glyph, gf, ink, new RectangleF(x, 1, 16, h));
                using (Brush b = new SolidBrush(ink))
                using (StringFormat sf = new StringFormat())
                {
                    sf.LineAlignment = StringAlignment.Center;
                    g.DrawString(Text, tf, b, new RectangleF(x + gw, 0, tw + 4, h), sf);
                }
            }
        }
    }

    // A flat icon button like the ones in Windows 11 flyouts: glyph only, a soft square on hover.
    internal sealed class IconButton : Control
    {
        private readonly string glyph;
        private readonly float s;
        private bool hover, press;
        private readonly ToolTip tip = new ToolTip();

        public IconButton(string glyph, string tooltip, float s)
        {
            this.glyph = glyph;
            this.s = s;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.UserPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.SupportsTransparentBackColor, true);
            Size = new Size((int)Math.Round(34 * s), (int)Math.Round(34 * s));
            Cursor = Cursors.Hand;
            BackColor = Theme.Bg;
            tip.SetToolTip(this, tooltip);
            AccessibleName = tooltip;
        }

        protected override void OnMouseEnter(EventArgs e) { base.OnMouseEnter(e); hover = true; Invalidate(); }
        protected override void OnMouseLeave(EventArgs e) { base.OnMouseLeave(e); hover = false; press = false; Invalidate(); }
        protected override void OnMouseDown(MouseEventArgs e) { base.OnMouseDown(e); press = true; Invalidate(); }
        protected override void OnMouseUp(MouseEventArgs e) { base.OnMouseUp(e); press = false; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            Theme.Prepare(g);
            g.ScaleTransform(s, s);
            float w = Width / s, h = Height / s;
            if (hover)
                using (GraphicsPath p = Art.RoundRect(0, 0, w, h, 6))
                using (Brush b = new SolidBrush(press ? Theme.Surface : Theme.SurfaceHover))
                    g.FillPath(b, p);
            using (Font f = Theme.Icons(14))
                Theme.Centered(g, glyph, f, hover ? Theme.Ink : Theme.Muted, new RectangleF(0, 1, w, h));
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) tip.Dispose();
            base.Dispose(disposing);
        }
    }
}
