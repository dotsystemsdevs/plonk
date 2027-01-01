using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace Plonk
{
    public sealed class Config
    {
        public int Port = 53318;
        public string Token = "";
        public bool StartWithWindows;
        public bool IsNew;

        private static string FilePath()
        {
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "plonk");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "config.json");
        }

        public static Config Load()
        {
            Config c = new Config();
            try
            {
                string p = FilePath();
                if (File.Exists(p))
                {
                    JavaScriptSerializer js = new JavaScriptSerializer();
                    Dictionary<string, object> d = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(p));
                    object v;
                    if (d.TryGetValue("port", out v)) c.Port = Convert.ToInt32(v);
                    if (d.TryGetValue("token", out v) && v != null) c.Token = v.ToString();
                    if (d.TryGetValue("startWithWindows", out v)) c.StartWithWindows = Convert.ToBoolean(v);
                }
            }
            catch (Exception) { }

            if (c.Port < 1 || c.Port > 65535) c.Port = 53318;
            if (c.Token.Length < 16)
            {
                c.Token = NewToken();
                c.IsNew = true;
                c.Save();
            }
            return c;
        }

        public void Save()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            d["port"] = Port;
            d["token"] = Token;
            d["startWithWindows"] = StartWithWindows;
            File.WriteAllText(FilePath(), new JavaScriptSerializer().Serialize(d));
        }

        private static string NewToken()
        {
            byte[] b = new byte[18];
            using (RNGCryptoServiceProvider rng = new RNGCryptoServiceProvider()) rng.GetBytes(b);
            return Convert.ToBase64String(b).Replace('+', '-').Replace('/', '_'); // 24 chars, no padding
        }
    }

    public static class Art
    {
        public static GraphicsPath RoundRect(float x, float y, float w, float h, float r)
        {
            float d = r * 2;
            GraphicsPath p = new GraphicsPath();
            p.AddArc(x, y, d, d, 180, 90);
            p.AddArc(x + w - d, y, d, d, 270, 90);
            p.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            p.AddArc(x, y + h - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        // Matches docs/icon.svg (64 unit grid).
        public static void DrawIcon(Graphics g, float x, float y, float size)
        {
            SmoothingMode old = g.SmoothingMode;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            float s = size / 64f;
            using (GraphicsPath bg = RoundRect(x, y, size, size, 15 * s))
            using (SolidBrush br = new SolidBrush(ColorTranslator.FromHtml("#2f6fe6")))
                g.FillPath(br, bg);
            // Swap mark: arrow right on top, arrow left below (70% white).
            float w = Math.Max(1.5f, 5f * s);
            using (Pen top = new Pen(Color.White, w))
            using (Pen bottom = new Pen(Color.FromArgb(179, 255, 255, 255), w))
            {
                top.StartCap = bottom.StartCap = LineCap.Round;
                top.EndCap = bottom.EndCap = LineCap.Round;
                top.LineJoin = bottom.LineJoin = LineJoin.Round;
                g.DrawLine(top, x + 15 * s, y + 25 * s, x + 45 * s, y + 25 * s);
                g.DrawLines(top, new PointF[] { new PointF(x + 37 * s, y + 17 * s), new PointF(x + 45 * s, y + 25 * s), new PointF(x + 37 * s, y + 33 * s) });
                g.DrawLine(bottom, x + 49 * s, y + 41 * s, x + 19 * s, y + 41 * s);
                g.DrawLines(bottom, new PointF[] { new PointF(x + 27 * s, y + 33 * s), new PointF(x + 19 * s, y + 41 * s), new PointF(x + 27 * s, y + 49 * s) });
            }
            g.SmoothingMode = old;
        }

        public static Icon MakeIcon(int size)
        {
            using (Bitmap bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(bmp))
                {
                    g.Clear(Color.Transparent);
                    DrawIcon(g, 0, 0, size);
                }
                IntPtr h = bmp.GetHicon();
                try { return (Icon)Icon.FromHandle(h).Clone(); }
                finally { Native.DestroyIcon(h); }
            }
        }
    }

    public static class Native
    {
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);
    }

    public sealed class TrayApp : ApplicationContext
    {
        private readonly Config config;
        private readonly NotifyIcon tray;
        private readonly ContextMenuStrip menu;
        private readonly Control sync;
        private readonly PlonkServer server;
        private readonly List<RecentItem> recent = new List<RecentItem>();
        private readonly Icon icon;
        private ToolStripMenuItem recentMenu;
        private ToolStripMenuItem startItem;

        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        public TrayApp(bool background)
        {
            config = Config.Load();
            icon = Art.MakeIcon(32);

            sync = new Control();
            sync.CreateControl();
            IntPtr force = sync.Handle;

            menu = new ContextMenuStrip();
            menu.Items.Add("History", null, delegate { ShowHistory(); });
            menu.Items.Add("Pair iPhone...", null, delegate { ShowPair(); });
            menu.Items.Add("Open plonk folder", null, delegate { OpenFolder(); });
            recentMenu = new ToolStripMenuItem("Recent");
            menu.Items.Add(recentMenu);
            menu.Items.Add(new ToolStripSeparator());
            startItem = new ToolStripMenuItem("Start with Windows");
            startItem.CheckOnClick = false;
            startItem.Click += delegate { ToggleStart(); };
            menu.Items.Add(startItem);
            menu.Items.Add("Quit", null, delegate { Quit(); });
            menu.Opening += delegate { RefreshMenu(); };

            tray = new NotifyIcon();
            tray.Icon = icon;
            tray.Text = "plonk";
            tray.ContextMenuStrip = menu;
            tray.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) { if (config.IsNew) ShowPair(); else ShowHistory(); }
            };
            tray.Visible = true;

            server = new PlonkServer(config, sync);
            server.Balloon = delegate(string title, string text) { Balloon(title, text); };
            server.Arrived = delegate(RecentItem item, string title)
            {
                RecentItem it = item;
                ToastForm.ShowFor(it, title, delegate { CopyAgain(it, false); });
            };
            History.Load();
            server.Sent = delegate(RecentItem item) { History.Add(item); };
            server.Recent = delegate(RecentItem item)
            {
                History.Add(item);
                recent.Insert(0, item);
                while (recent.Count > 5) recent.RemoveAt(recent.Count - 1);
            };

            try
            {
                server.Start();
            }
            catch (SocketException ex)
            {
                if (ex.SocketErrorCode == SocketError.AddressAlreadyInUse || ex.SocketErrorCode == SocketError.AccessDenied)
                    Balloon("plonk", "plonk could not start: port " + config.Port + " is busy");
                else
                    Balloon("plonk", "plonk could not start: " + ex.Message);
            }

            // A second launch signals this event; show the pair window when it fires.
            EventWaitHandle showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.ShowEventName);
            Thread watcher = new Thread(delegate ()
            {
                while (true)
                {
                    showEvent.WaitOne();
                    try { sync.BeginInvoke((MethodInvoker)delegate { ShowPair(); }); }
                    catch (Exception) { return; }
                }
            });
            watcher.IsBackground = true;
            watcher.Start();

            // Opened by hand: show the QR code right away. Started with Windows: stay quietly in the tray.
            if (!background || config.IsNew) ShowPair();
        }

        private void Balloon(string title, string text)
        {
            tray.ShowBalloonTip(3000, title, text, ToolTipIcon.None);
        }

        private void ShowHistory()
        {
            HistoryForm.ShowSingle(icon, delegate(RecentItem it) { CopyAgain(it, false); }, delegate { ShowPair(); });
        }

        private void ShowPair()
        {
            PairForm.ShowSingle(config, icon);
        }

        private void OpenFolder()
        {
            try { Process.Start("explorer.exe", "\"" + PlonkServer.PicturesDir() + "\""); }
            catch (Exception) { }
        }

        private bool AutostartOn()
        {
            try
            {
                using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, false))
                    return k != null && k.GetValue("plonk") != null;
            }
            catch (Exception) { return false; }
        }

        private void ToggleStart()
        {
            bool on = !AutostartOn();
            try
            {
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (on) k.SetValue("plonk", "\"" + Application.ExecutablePath + "\" " + Program.BackgroundArg);
                    else k.DeleteValue("plonk", false);
                }
                config.StartWithWindows = on;
                config.Save();
            }
            catch (Exception) { }
        }

        private void RefreshMenu()
        {
            startItem.Checked = AutostartOn();
            recentMenu.DropDownItems.Clear();
            if (recent.Count == 0)
            {
                ToolStripMenuItem none = new ToolStripMenuItem("Nothing yet");
                none.Enabled = false;
                recentMenu.DropDownItems.Add(none);
                return;
            }
            foreach (RecentItem item in recent)
            {
                RecentItem it = item;
                recentMenu.DropDownItems.Add(it.Label.Length > 0 ? it.Label : "(empty)", null, delegate { CopyAgain(it, true); });
            }
        }

        private void CopyAgain(RecentItem it, bool tell)
        {
            try
            {
                if (it.Kind == "text")
                {
                    Clipboard.SetDataObject(it.Text, true, 5, 50);
                }
                else if (it.Kind == "image")
                {
                    using (Image img = Image.FromFile(it.Path)) Clipboard.SetImage(new Bitmap(img));
                }
                else
                {
                    System.Collections.Specialized.StringCollection sc = new System.Collections.Specialized.StringCollection();
                    sc.Add(it.Path);
                    Clipboard.SetFileDropList(sc);
                }
                if (tell) Balloon("Copied again", "Paste with Ctrl+V");
            }
            catch (Exception) { }
        }

        private void Quit()
        {
            server.Stop();
            tray.Visible = false;
            tray.Dispose();
            ExitThread();
        }
    }

    public static class Program
    {
        public const string ShowEventName = "Local\\plonk-show-pair";
        public const string BackgroundArg = "--background";

        [STAThread]
        public static void Main(string[] args)
        {
            bool background = Array.IndexOf(args, BackgroundArg) >= 0;
            bool created;
            using (Mutex mutex = new Mutex(true, "Local\\plonk-single-instance", out created))
            {
                if (!created)
                {
                    // plonk is already running: ask it to show the pair window instead of exiting silently
                    if (!background)
                    {
                        try
                        {
                            using (EventWaitHandle ev = EventWaitHandle.OpenExisting(ShowEventName)) ev.Set();
                        }
                        catch (Exception) { }
                    }
                    return;
                }
                Native.SetProcessDPIAware();
                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new TrayApp(background));
                GC.KeepAlive(mutex);
            }
        }
    }
}
