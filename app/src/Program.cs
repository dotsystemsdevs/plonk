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

        // Rounded rectangle with its own radius per corner: top-left, top-right, bottom-right, bottom-left.
        public static GraphicsPath RoundRect(float x, float y, float w, float h, float tl, float tr, float br, float bl)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(x, y, tl * 2, tl * 2, 180, 90);
            p.AddArc(x + w - tr * 2, y, tr * 2, tr * 2, 270, 90);
            p.AddArc(x + w - br * 2, y + h - br * 2, br * 2, br * 2, 0, 90);
            p.AddArc(x, y + h - bl * 2, bl * 2, bl * 2, 90, 90);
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

    // A global shortcut: RegisterHotKey on a hidden message window. Taken by another app: no shortcut, no error.
    internal sealed class Hotkey : NativeWindow
    {
        private readonly Action hit;

        public Hotkey(Action hit)
        {
            this.hit = hit;
            CreateHandle(new CreateParams());
            try { Native.RegisterHotKey(Handle, 1, 0x0001 | 0x0002 | 0x4000, (int)Keys.P); } catch (Exception) { } // Alt, Ctrl, no repeat
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == 0x0312 && hit != null) hit(); // WM_HOTKEY
            base.WndProc(ref m);
        }
    }

    public static class Native
    {
        [DllImport("user32.dll")] public static extern bool RegisterHotKey(IntPtr hwnd, int id, int mods, int vk);
        [DllImport("user32.dll")] public static extern bool SetProcessDPIAware();
        [DllImport("uxtheme.dll", CharSet = CharSet.Unicode)] public static extern int SetWindowTheme(IntPtr hwnd, string app, string idList);
        [DllImport("user32.dll")] public static extern bool DestroyIcon(IntPtr h);
        [DllImport("user32.dll")] public static extern bool ReleaseCapture();
        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "SendMessageW")] public static extern IntPtr SendMessageText(IntPtr hwnd, int msg, IntPtr w, string l);
        [DllImport("shell32.dll")] public static extern int SHQueryUserNotificationState(out int state);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr w, IntPtr l);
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
            menu.Items.Add("History  (Ctrl+Alt+P)", null, delegate { ShowHistory(false); });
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
            DarkMenu.Apply(menu);
            menu.Opening += delegate { DarkMenu.Apply(menu); };

            tray = new NotifyIcon();
            tray.Icon = icon;
            tray.Text = "plonk";
            tray.ContextMenuStrip = menu;
            tray.MouseUp += delegate(object s, MouseEventArgs e)
            {
                if (e.Button == MouseButtons.Left) ShowHistory(false);
            };
            tray.Visible = true;
            tray.BalloonTipClicked += delegate { if (firewallBlocked) OpenFirewall(); firewallBlocked = false; };
            tray.BalloonTipClosed += delegate { firewallBlocked = false; };

            server = new PlonkServer(config, sync);
            server.Balloon = delegate(string title, string text) { Balloon(title, text); };
            server.Arrived = delegate(RecentItem item, string title)
            {
                RecentItem it = item;
                // Full-screen apps, presentations and Windows quiet time: it is on the clipboard and in
                // the history already, so skip the card.
                if (Quiet()) return;
                ToastForm.ShowFor(it, title, delegate { CopyAgain(it, false); });
            };
            History.Load();
            Status.Load();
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
                    try { sync.BeginInvoke((MethodInvoker)delegate { ShowHistory(false); }); }
                    catch (Exception) { return; }
                }
            });
            watcher.IsBackground = true;
            watcher.Start();

            // A newer plonk being installed asks this one to step aside.
            EventWaitHandle quitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, Program.QuitEventName);
            Thread quitter = new Thread(delegate ()
            {
                quitEvent.WaitOne();
                try { sync.BeginInvoke((MethodInvoker)delegate { Quit(); }); } catch (Exception) { }
            });
            quitter.IsBackground = true;
            quitter.Start();

            // Like LocalSend and Phone Link: on by default, so screenshots still land after a restart.
            if (config.IsNew && !AutostartOn()) ToggleStart();
            tray.Text = server.Running ? "plonk: ready on " + Environment.MachineName : "plonk: not running";
            CheckFirewall();

            // Opened by hand: show the QR code right away. Started with Windows: stay quietly in the tray.
            if (config.IsNew || !background) ShowHistory(config.IsNew);

            // Ctrl+Alt+P opens the history from anywhere.
            hotkey = new Hotkey(delegate { ShowHistory(false); });
            History.Changed += delegate { try { sync.BeginInvoke((MethodInvoker)delegate { TrayText(); }); } catch (Exception) { } };
            TrayText();
        }

        // A dismissed Windows Firewall prompt leaves a silent Block rule: nothing
        // from the iPhone gets through. Look for one on this exe and say how to fix it.
        private void CheckFirewall()
        {
            string exe = Path.GetFullPath(Application.ExecutablePath);
            Thread t = new Thread(delegate ()
            {
                if (!Firewall.Blocks(exe)) { Status.Firewall = 1; return; }
                Status.Firewall = 2;
                PlonkServer.Note("Windows Firewall blocks " + exe);
                try
                {
                    sync.BeginInvoke((MethodInvoker)delegate
                    {
                        firewallBlocked = true;
                        tray.ShowBalloonTip(10000, "Windows Firewall blocks plonk", "Nothing from the iPhone gets through. Click here, find plonk and tick Private.", ToolTipIcon.Warning);
                        tray.Text = "plonk: blocked by Windows Firewall";
                    });
                }
                catch (Exception) { }
            });
            t.IsBackground = true;
            t.Start();
        }

        private bool firewallBlocked;

        private static bool Quiet()
        {
            try
            {
                int st;
                if (Native.SHQueryUserNotificationState(out st) != 0) return false;
                return st == 2 || st == 3 || st == 4 || st == 6; // busy, full-screen game, presentation, quiet time
            }
            catch (Exception) { return false; }
        }

        private static void OpenFirewall()
        {
            try { Process.Start("control.exe", "/name Microsoft.WindowsFirewall /page pageConfigureApps"); }
            catch (Exception) { }
        }

        private void Balloon(string title, string text)
        {
            firewallBlocked = false;
            tray.ShowBalloonTip(3000, title, text, ToolTipIcon.None);
        }

        private Hotkey hotkey;

        private void ShowHistory(bool pair)
        {
            HistoryForm.ShowSingle(icon, config, delegate(RecentItem it) { CopyAgain(it, false); }, pair);
        }

        private void ShowPair()
        {
            ShowHistory(true);
        }

        // The tray tip says what waits for the iPhone, so a glance at the clock area is enough.
        private void TrayText()
        {
            if (firewallBlocked || Status.Firewall == 2) { tray.Text = "plonk: blocked by Windows Firewall"; return; }
            if (!server.Running) { tray.Text = "plonk: not running"; return; }
            int n = History.PendingCount();
            string t = n > 0 ? "plonk: " + n + " waiting for your iPhone" : "plonk: ready on " + Environment.MachineName;
            tray.Text = t.Length > 63 ? t.Substring(0, 63) : t;
        }

        private void OpenFolder()
        {
            try { Process.Start("explorer.exe", "\"" + PlonkServer.DropDir() + "\""); }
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

    // plonk has no installer. On first run from Downloads it copies itself to
    // %LOCALAPPDATA%\Programs\plonk, adds a Start menu entry and runs from there,
    // so deleting the download does not break Start with Windows.
    // Reads Windows Firewall through its COM API, so it works on any Windows language.
    public static class Firewall
    {
        public static bool Blocks(string exe)
        {
            try
            {
                Type pt = Type.GetTypeFromProgID("HNetCfg.FwPolicy2");
                if (pt == null) return false;
                object policy = Activator.CreateInstance(pt);
                int current = Convert.ToInt32(Get(policy, "CurrentProfileTypes"));
                object rules = Get(policy, "Rules");
                foreach (object r in (System.Collections.IEnumerable)rules)
                {
                    try // one odd rule must not stop the scan
                    {
                        string app = Get(r, "ApplicationName") as string;
                        if (app == null || !string.Equals(app.Trim(), exe, StringComparison.OrdinalIgnoreCase)) continue;
                        if (!Convert.ToBoolean(Get(r, "Enabled"))) continue;
                        if (Convert.ToInt32(Get(r, "Direction")) != 1) continue; // inbound
                        if (Convert.ToInt32(Get(r, "Action")) != 0) continue;    // block
                        if ((Convert.ToInt32(Get(r, "Profiles")) & current) == 0) continue; // not the network we are on
                        return true;
                    }
                    catch (Exception) { }
                }
            }
            catch (Exception) { }
            return false;
        }

        private static object Get(object o, string name)
        {
            return o.GetType().InvokeMember(name, System.Reflection.BindingFlags.GetProperty, null, o, null);
        }
    }

    public static class Installer
    {
        public static string Dir()
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs", "plonk");
        }

        public static bool Relaunched(string[] args)
        {
            if (Array.IndexOf(args, "--portable") >= 0) return false;
            try
            {
                string here = Path.GetFullPath(Application.ExecutablePath);
                string target = Path.Combine(Dir(), "plonk.exe");
                if (string.Equals(here, Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return false;
                Directory.CreateDirectory(Dir());
                // An older copy may be running from the install folder: ask it to quit so it can be replaced.
                try
                {
                    using (EventWaitHandle q = EventWaitHandle.OpenExisting(Program.QuitEventName)) q.Set();
                    for (int n = 0; n < 50; n++)
                    {
                        bool free;
                        using (Mutex m = new Mutex(false, Program.MutexName)) { free = m.WaitOne(0); if (free) m.ReleaseMutex(); }
                        if (free) break;
                        Thread.Sleep(100);
                    }
                }
                catch (Exception) { } // nothing running
                for (int n = 0; ; n++)
                {
                    try { File.Copy(here, target, true); break; }
                    catch (IOException) { if (n >= 20) throw; Thread.Sleep(200); } // old copy still closing
                }
                StartMenuLink(target);
                // Installing means start with Windows, also for someone updating from an older copy.
                using (RegistryKey k = Registry.CurrentUser.CreateSubKey(@"Software\Microsoft\Windows\CurrentVersion\Run"))
                    if (k != null) k.SetValue("plonk", "\"" + target + "\" " + Program.BackgroundArg);
                Process.Start(target, string.Join(" ", args));
                return true;
            }
            catch (Exception) { return false; } // read-only or blocked: just run from here
        }

        private static void StartMenuLink(string target)
        {
            string lnk = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Programs), "plonk.lnk");
            Type t = Type.GetTypeFromProgID("WScript.Shell");
            if (t == null) return;
            object shell = Activator.CreateInstance(t);
            object sc = t.InvokeMember("CreateShortcut", System.Reflection.BindingFlags.InvokeMethod, null, shell, new object[] { lnk });
            Type st = sc.GetType();
            st.InvokeMember("TargetPath", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target });
            st.InvokeMember("IconLocation", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { target + ",0" });
            st.InvokeMember("WorkingDirectory", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { Path.GetDirectoryName(target) });
            st.InvokeMember("Description", System.Reflection.BindingFlags.SetProperty, null, sc, new object[] { "plonk: iPhone to PC" });
            st.InvokeMember("Save", System.Reflection.BindingFlags.InvokeMethod, null, sc, null);
        }
    }

    public static class Program
    {
        public const string ShowEventName = "Local\\plonk-show-pair";
        public const string QuitEventName = "Local\\plonk-quit";
        public const string MutexName = "Local\\plonk-single-instance";
        public const string BackgroundArg = "--background";

        [STAThread]
        public static void Main(string[] args)
        {
            bool background = Array.IndexOf(args, BackgroundArg) >= 0;
            if (Installer.Relaunched(args)) return; // before the mutex, so the copy can take it
            bool created;
            using (Mutex mutex = new Mutex(true, MutexName, out created))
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
