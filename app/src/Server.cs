using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace Plonk
{
    public sealed class RecentItem
    {
        public string Kind;   // text, image, file
        public string Label;
        public string Text;
        public string Path;
        public bool Out;      // true: PC to iPhone
        public long At;       // DateTime ticks
    }

    public sealed class HttpRequest
    {
        public string Method;
        public string Path;
        public Dictionary<string, string> Query = new Dictionary<string, string>();
        public Dictionary<string, string> Headers = new Dictionary<string, string>();
        public byte[] Body = new byte[0];

        public string Header(string name)
        {
            string v;
            return Headers.TryGetValue(name.ToLowerInvariant(), out v) ? v : "";
        }
    }

    public sealed class HttpResponse
    {
        public int Status = 200;
        public string ContentType = "application/json; charset=utf-8";
        public byte[] Body = new byte[0];
        public Dictionary<string, string> Headers = new Dictionary<string, string>();

        public static HttpResponse Json(int status, string json)
        {
            HttpResponse r = new HttpResponse();
            r.Status = status;
            r.Body = Encoding.UTF8.GetBytes(json);
            return r;
        }
    }

    public sealed class PlonkServer
    {
        // The one shared shortcut. It holds no link: Import Question asks for it.
        public const string SHORTCUT_URL = "https://www.icloud.com/shortcuts/94b6e7254f3a42268e1f73e01c4d29ca";
        private const long MaxBody = 200L * 1024 * 1024;

        private readonly Config config;
        private readonly Control sync;
        private readonly JavaScriptSerializer json = new JavaScriptSerializer();
        private TcpListener listener;
        private Thread acceptThread;

        // Both callbacks run on the UI thread.
        public Action<string, string> Balloon;
        public Action<RecentItem, string> Arrived;
        public Action<RecentItem> Recent;
        public Action<RecentItem> Sent;

        public PlonkServer(Config config, Control sync)
        {
            this.config = config;
            this.sync = sync;
            json.MaxJsonLength = int.MaxValue;
        }

        public bool Running;

        public void Start()
        {
            listener = new TcpListener(IPAddress.Any, config.Port);
            listener.Start(32);
            Running = true;
            acceptThread = new Thread(AcceptLoop);
            acceptThread.IsBackground = true;
            acceptThread.Start();
        }

        public void Stop()
        {
            try { if (listener != null) listener.Stop(); } catch (Exception) { }
        }

        private void AcceptLoop()
        {
            while (true)
            {
                TcpClient client;
                try { client = listener.AcceptTcpClient(); }
                catch (Exception) { return; }
                ThreadPool.QueueUserWorkItem(delegate { Handle(client); });
            }
        }

        // ---- HTTP plumbing ----

        private void Handle(TcpClient client)
        {
            try
            {
                client.ReceiveTimeout = 30000;
                client.SendTimeout = 30000;
                using (NetworkStream stream = client.GetStream())
                {
                    HttpResponse resp;
                    try
                    {
                        HttpRequest req = ReadRequest(stream);
                        resp = req == null ? HttpResponse.Json(400, "{\"ok\":false}") : Route(req);
                        LogLine(req, resp);
                    }
                    catch (RequestTooLarge)
                    {
                        resp = HttpResponse.Json(413, "{\"ok\":false,\"error\":\"too large\"}");
                    }
                    catch (Exception)
                    {
                        resp = HttpResponse.Json(500, "{\"ok\":false}");
                    }
                    WriteResponse(stream, resp);
                }
            }
            catch (Exception) { }
            finally
            {
                try { client.Close(); } catch (Exception) { }
            }
        }

        private sealed class RequestTooLarge : Exception { }

        private static int IndexOfHeaderEnd(byte[] buf, int len, int from)
        {
            for (int i = Math.Max(0, from); i + 3 < len; i++)
                if (buf[i] == 13 && buf[i + 1] == 10 && buf[i + 2] == 13 && buf[i + 3] == 10) return i;
            return -1;
        }

        private HttpRequest ReadRequest(NetworkStream stream)
        {
            byte[] head = new byte[8192];
            int len = 0;
            int end = -1;
            while (end < 0)
            {
                if (len == head.Length)
                {
                    if (head.Length >= 65536) return null;
                    Array.Resize(ref head, head.Length * 2);
                }
                int n = stream.Read(head, len, head.Length - len);
                if (n <= 0) return null;
                int from = len - 3;
                len += n;
                end = IndexOfHeaderEnd(head, len, from);
            }

            string headText = Encoding.UTF8.GetString(head, 0, end);
            string[] lines = headText.Split(new string[] { "\r\n" }, StringSplitOptions.None);
            string[] first = lines[0].Split(' ');
            if (first.Length < 2) return null;

            HttpRequest req = new HttpRequest();
            req.Method = first[0].ToUpperInvariant();
            string target = first[1];
            int q = target.IndexOf('?');
            req.Path = q >= 0 ? target.Substring(0, q) : target;
            if (q >= 0) ParseQuery(target.Substring(q + 1), req.Query);
            // Setup code form for iOS Shortcuts: /t/<token>/send, /t/<token>/get
            if (req.Path.StartsWith("/t/"))
            {
                string rest = req.Path.Substring(3);
                int slash = rest.IndexOf('/');
                string tok = slash >= 0 ? rest.Substring(0, slash) : rest;
                req.Query["t"] = tok;
                req.Path = slash >= 0 ? rest.Substring(slash) : "/";
            }

            for (int i = 1; i < lines.Length; i++)
            {
                int c = lines[i].IndexOf(':');
                if (c <= 0) continue;
                req.Headers[lines[i].Substring(0, c).Trim().ToLowerInvariant()] = lines[i].Substring(c + 1).Trim();
            }

            long contentLength = 0;
            string cl = req.Header("content-length");
            if (cl.Length > 0 && !long.TryParse(cl, out contentLength)) return null;
            if (contentLength < 0) return null;
            if (contentLength > MaxBody) throw new RequestTooLarge();

            if (contentLength > 0)
            {
                if (req.Header("expect").ToLowerInvariant() == "100-continue")
                {
                    byte[] cont = Encoding.ASCII.GetBytes("HTTP/1.1 100 Continue\r\n\r\n");
                    stream.Write(cont, 0, cont.Length);
                }
                byte[] body = new byte[contentLength];
                int have = len - (end + 4);
                if (have > contentLength) have = (int)contentLength;
                if (have > 0) Array.Copy(head, end + 4, body, 0, have);
                int got = have;
                while (got < contentLength)
                {
                    int n = stream.Read(body, got, (int)Math.Min(contentLength - got, 1 << 20));
                    if (n <= 0) return null;
                    got += n;
                }
                req.Body = body;
            }
            return req;
        }

        private static void ParseQuery(string qs, Dictionary<string, string> into)
        {
            foreach (string part in qs.Split('&'))
            {
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                string k = eq >= 0 ? part.Substring(0, eq) : part;
                string v = eq >= 0 ? part.Substring(eq + 1) : "";
                try { into[Uri.UnescapeDataString(k.Replace('+', ' '))] = Uri.UnescapeDataString(v.Replace('+', ' ')); }
                catch (Exception) { }
            }
        }

        private static string StatusText(int s)
        {
            switch (s)
            {
                case 200: return "OK";
                case 204: return "No Content";
                case 400: return "Bad Request";
                case 401: return "Unauthorized";
                case 404: return "Not Found";
                case 405: return "Method Not Allowed";
                case 413: return "Payload Too Large";
                default: return "Internal Server Error";
            }
        }

        private static void WriteResponse(NetworkStream stream, HttpResponse r)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("HTTP/1.1 ").Append(r.Status).Append(' ').Append(StatusText(r.Status)).Append("\r\n");
            if (r.Status != 204) sb.Append("Content-Type: ").Append(r.ContentType).Append("\r\n");
            sb.Append("Content-Length: ").Append(r.Body.Length).Append("\r\n");
            sb.Append("Connection: close\r\n");
            foreach (KeyValuePair<string, string> h in r.Headers)
                sb.Append(h.Key).Append(": ").Append(h.Value).Append("\r\n");
            sb.Append("\r\n");
            byte[] head = Encoding.ASCII.GetBytes(sb.ToString());
            stream.Write(head, 0, head.Length);
            if (r.Body.Length > 0) stream.Write(r.Body, 0, r.Body.Length);
            stream.Flush();
        }

        // ---- routes ----

        private bool Authorized(HttpRequest req)
        {
            string t = req.Header("x-plonk-token");
            if (t.Length == 0) req.Query.TryGetValue("t", out t);
            return t != null && t.Length == config.Token.Length && SafeEquals(t, config.Token);
        }

        private static bool SafeEquals(string a, string b)
        {
            int diff = 0;
            for (int i = 0; i < a.Length; i++) diff |= a[i] ^ b[i];
            return diff == 0;
        }

        // One line per request in %APPDATA%\plonk\log.txt, never the token. Kept under 100 KB.
        public static void Note(string text)
        {
            try
            {
                string file = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "plonk", "log.txt");
                File.AppendAllText(file, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + text + Environment.NewLine);
            }
            catch { }
        }

        private static void LogLine(HttpRequest req, HttpResponse resp)
        {
            try
            {
                string dir = System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "plonk");
                string file = System.IO.Path.Combine(dir, "log.txt");
                if (File.Exists(file) && new FileInfo(file).Length > 100000) File.Delete(file);
                string line = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " "
                    + (req == null ? "-" : req.Method + " " + req.Path + " in=" + req.Body.Length + " type=" + req.Header("content-type"))
                    + " -> " + resp.Status + " out=" + resp.Body.Length + Environment.NewLine;
                File.AppendAllText(file, line);
            }
            catch { }
        }

        private HttpResponse Route(HttpRequest req)
        {
            if (!Authorized(req)) return HttpResponse.Json(401, "{\"ok\":false,\"error\":\"unauthorized\"}");

            if (req.Path == "/ping" && req.Method == "GET")
            {
                Dictionary<string, object> d = new Dictionary<string, object>();
                d["ok"] = true;
                d["name"] = Environment.MachineName;
                return HttpResponse.Json(200, json.Serialize(d));
            }
            // Some iOS runs drop the last path part, so the bare link works too.
            if ((req.Path == "/send" || req.Path == "/") && req.Method == "POST") return HandleSend(req);
            if (req.Path == "/" && req.Method == "GET") return HandleGet();
            if (req.Path == "/get" && req.Method == "GET") return HandleGet();
            if (req.Path == "/setup" && req.Method == "GET") return HandleSetup();
            return HttpResponse.Json(404, "{\"ok\":false,\"error\":\"not found\"}");
        }

        // ---- clipboard (UI thread only) ----

        private void OnUi(Action a)
        {
            sync.Invoke((MethodInvoker)delegate { a(); });
        }

        private static void ClipRetry(Action a)
        {
            for (int i = 0; ; i++)
            {
                try { a(); return; }
                catch (System.Runtime.InteropServices.ExternalException)
                {
                    if (i >= 6) throw;
                    Thread.Sleep(60);
                }
            }
        }

        // ---- /send ----

        private static string UserDir(string sub)
        {
            string dir = System.IO.Path.Combine(Environment.GetEnvironmentVariable("USERPROFILE") ?? "", sub, "plonk");
            Directory.CreateDirectory(dir);
            return dir;
        }

        // Everything plonk receives lands in one folder, like AirDrop and LocalSend: Downloads\plonk.
        public static string DropDir() { return UserDir("Downloads"); }

        private static string UniquePath(string dir, string name)
        {
            string path = System.IO.Path.Combine(dir, name);
            if (!File.Exists(path)) return path;
            string stem = System.IO.Path.GetFileNameWithoutExtension(name);
            string ext = System.IO.Path.GetExtension(name);
            for (int i = 2; i < 1000; i++)
            {
                path = System.IO.Path.Combine(dir, stem + " (" + i + ")" + ext);
                if (!File.Exists(path)) return path;
            }
            return System.IO.Path.Combine(dir, stem + "-" + Guid.NewGuid().ToString("N").Substring(0, 6) + ext);
        }

        private static string SafeName(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            try { if (raw.IndexOf('%') >= 0) raw = Uri.UnescapeDataString(raw); } catch (Exception) { }
            raw = System.IO.Path.GetFileName(raw.Replace('/', '\\'));
            foreach (char c in System.IO.Path.GetInvalidFileNameChars()) raw = raw.Replace(c.ToString(), "");
            raw = raw.Trim().TrimEnd('.');
            return raw;
        }

        private static string ImageExt(string ct)
        {
            switch (ct)
            {
                case "image/png": return "png";
                case "image/jpeg": return "jpg";
                case "image/jpg": return "jpg";
                case "image/gif": return "gif";
                case "image/bmp": return "bmp";
                case "image/webp": return "webp";
                case "image/heic": return "heic";
                case "image/heif": return "heif";
                case "image/tiff": return "tiff";
                default: return "img";
            }
        }

        private HttpResponse HandleSend(HttpRequest req)
        {
            string ct = req.Header("content-type").ToLowerInvariant();
            int semi = ct.IndexOf(';');
            if (semi >= 0) ct = ct.Substring(0, semi);
            ct = ct.Trim();
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");

            if (ct == "text/plain")
            {
                string text = Encoding.UTF8.GetString(req.Body);
                if (text.Length > 0 && text[0] == '﻿') text = text.Substring(1);
                OnUi(delegate
                {
                    ClipRetry(delegate { Clipboard.SetDataObject(text, true, 5, 50); });
                    Add(new RecentItem { Kind = "text", Label = Shorten(text), Text = text }, "Text from iPhone");
                });
                return Ok();
            }

            if (ct.StartsWith("image/"))
            {
                Bitmap bmp = null;
                try
                {
                    using (MemoryStream ms = new MemoryStream(req.Body))
                    using (Image img = Image.FromStream(ms)) bmp = new Bitmap(img);
                }
                catch (Exception) { bmp = null; }

                if (bmp != null)
                {
                    string path = UniquePath(DropDir(), "plonk-" + stamp + "." + ImageExt(ct));
                    File.WriteAllBytes(path, req.Body);
                    OnUi(delegate
                    {
                        ClipRetry(delegate { Clipboard.SetImage(bmp); });
                        Add(new RecentItem { Kind = "image", Label = System.IO.Path.GetFileName(path), Path = path },
                            "Screenshot from iPhone");
                    });
                    return Ok();
                }
                // Not decodable here (for example HEIC): keep it as a file.
            }

            string name = SafeName(req.Header("x-plonk-name"));
            if (name.Length == 0)
            {
                string ext = ct.StartsWith("image/") ? "." + ImageExt(ct) : "";
                name = "plonk-" + stamp + ext;
            }
            string fpath = UniquePath(DropDir(), name);
            File.WriteAllBytes(fpath, req.Body);
            OnUi(delegate
            {
                ClipRetry(delegate
                {
                    System.Collections.Specialized.StringCollection sc = new System.Collections.Specialized.StringCollection();
                    sc.Add(fpath);
                    Clipboard.SetFileDropList(sc);
                });
                Add(new RecentItem { Kind = "file", Label = System.IO.Path.GetFileName(fpath), Path = fpath }, "File from iPhone");
            });
            return Ok();
        }

        private void Add(RecentItem item, string title)
        {
            if (Recent != null) Recent(item);
            if (Arrived != null) Arrived(item, title);
            else if (Balloon != null) Balloon(title, "Copied. Paste with Ctrl+V");
        }

        private static string Shorten(string s)
        {
            s = s.Replace("\r", " ").Replace("\n", " ").Trim();
            return s.Length > 40 ? s.Substring(0, 40) + "..." : s;
        }

        private static HttpResponse Ok()
        {
            return HttpResponse.Json(200, "{\"ok\":true}");
        }

        // ---- /get ----

        private sealed class ClipSnapshot
        {
            public string Text;
            public byte[] Png;
            public string FilePath;
        }

        private static RecentItem SentItem(ClipSnapshot snap)
        {
            RecentItem it = new RecentItem();
            it.Out = true;
            if (snap.Text != null) { it.Kind = "text"; it.Text = snap.Text; it.Label = Shorten(snap.Text); }
            else if (snap.FilePath != null) { it.Kind = "file"; it.Path = snap.FilePath; it.Label = System.IO.Path.GetFileName(snap.FilePath); }
            else
            {
                it.Kind = "image";
                try
                {
                    string dir = System.IO.Path.Combine(DropDir(), "sent");
                    Directory.CreateDirectory(dir);
                    it.Path = UniquePath(dir, "plonk-sent-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".png");
                    File.WriteAllBytes(it.Path, snap.Png);
                    it.Label = System.IO.Path.GetFileName(it.Path);
                }
                catch (Exception) { it.Kind = "text"; it.Text = "(image)"; it.Label = "(image)"; }
            }
            return it;
        }

        private HttpResponse HandleGet()
        {
            ClipSnapshot snap = new ClipSnapshot();
            OnUi(delegate
            {
                ClipRetry(delegate
                {
                    snap.Text = null; snap.Png = null; snap.FilePath = null;
                    if (Clipboard.ContainsText(TextDataFormat.UnicodeText))
                    {
                        snap.Text = Clipboard.GetText(TextDataFormat.UnicodeText);
                    }
                    else if (Clipboard.ContainsFileDropList())
                    {
                        System.Collections.Specialized.StringCollection files = Clipboard.GetFileDropList();
                        if (files != null && files.Count == 1 && File.Exists(files[0])) snap.FilePath = files[0];
                    }
                    else if (Clipboard.ContainsImage())
                    {
                        using (Image img = Clipboard.GetImage())
                        using (MemoryStream ms = new MemoryStream())
                        {
                            if (img != null)
                            {
                                img.Save(ms, ImageFormat.Png);
                                snap.Png = ms.ToArray();
                            }
                        }
                    }
                });
                if (snap.Text != null || snap.Png != null || snap.FilePath != null)
                {
                    if (Balloon != null) Balloon("Sent to iPhone", "Got it.");
                    if (Sent != null) Sent(SentItem(snap));
                }
            });

            HttpResponse r = new HttpResponse();
            if (snap.Text != null)
            {
                r.ContentType = "text/plain; charset=utf-8";
                r.Body = Encoding.UTF8.GetBytes(snap.Text);
            }
            else if (snap.Png != null)
            {
                r.ContentType = "image/png";
                r.Body = snap.Png;
            }
            else if (snap.FilePath != null)
            {
                r.ContentType = "application/octet-stream";
                r.Body = File.ReadAllBytes(snap.FilePath);
                string n = System.IO.Path.GetFileName(snap.FilePath);
                bool ascii = true;
                foreach (char c in n) if (c > 126 || c < 32) ascii = false;
                r.Headers["X-Plonk-Name"] = ascii ? n : Uri.EscapeDataString(n);
            }
            else
            {
                r.Status = 204;
            }
            return r;
        }

        // ---- /setup ----

        private HttpResponse HandleSetup()
        {
            // One line the Shortcuts append "send" or "get" to.
            string codeJson = "http://" + Net.LanIp() + ":" + config.Port + "/t/" + config.Token + "/";

            string page = SetupHtml
                .Replace("{{NAME}}", Html(Environment.MachineName))
                .Replace("{{CODE}}", Html(codeJson))
                .Replace("{{SHORTCUT}}", Html(SHORTCUT_URL));

            HttpResponse r = new HttpResponse();
            r.ContentType = "text/html; charset=utf-8";
            r.Body = Encoding.UTF8.GetBytes(page);
            return r;
        }

        private static string Html(string s)
        {
            return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;").Replace("'", "&#39;");
        }

        private const string SetupHtml = @"<!DOCTYPE html>
<html lang='en'><head><meta charset='utf-8'>
<meta name='viewport' content='width=device-width, initial-scale=1'>
<title>plonk</title>
<style>
:root{--bg:#0b0b0d;--surface:#141417;--ink:#f3f3f5;--muted:#9a9aa3;--line:#26262c;--accent:#4c8dff;color-scheme:dark}
*{box-sizing:border-box;margin:0}
body{background:var(--bg);color:var(--ink);font:17px/1.5 -apple-system,BlinkMacSystemFont,'Segoe UI',system-ui,sans-serif;padding:32px 22px;max-width:480px;margin:0 auto}
.logo{display:flex;align-items:center;gap:10px;font-weight:700;font-size:19px;letter-spacing:-.02em}.logo svg{width:30px;height:30px}
h1{font-size:30px;line-height:1.1;letter-spacing:-.03em;margin:28px 0 8px}
.muted{color:var(--muted);font-size:15px}
textarea{width:100%;margin-top:22px;background:var(--surface);color:var(--ink);border:1px solid var(--line);border-radius:14px;padding:14px;font:13px/1.4 ui-monospace,Consolas,monospace;resize:none;height:96px}
.btn{display:block;text-align:center;text-decoration:none;border:0;width:100%;margin-top:12px;padding:15px;border-radius:14px;font:600 17px -apple-system,'Segoe UI',system-ui,sans-serif;background:var(--accent);color:#fff}
.btn.alt{background:#fff;color:#0b0b0d}
.top{display:flex;justify-content:space-between;align-items:center}
.count{color:var(--muted);font-size:14px}
.bar{height:4px;background:var(--line);border-radius:4px;margin-top:18px;overflow:hidden}.bar i{display:block;height:100%;background:var(--accent);width:0;transition:width .3s}
.step{display:none}.step.on{display:block}
.do{list-style:none;padding:0;margin:22px 0 0;counter-reset:d}
.do li{counter-increment:d;position:relative;padding:12px 0 12px 42px;border-bottom:1px solid var(--line);font-size:16px}
.do li:last-child{border-bottom:0}
.do li:before{content:counter(d);position:absolute;left:0;top:11px;width:28px;height:28px;border-radius:50%;background:var(--surface);border:1px solid var(--line);font:600 14px/26px -apple-system,'Segoe UI',sans-serif;text-align:center;color:var(--muted)}
.do code{font:15px ui-monospace,Consolas,monospace;background:var(--surface);border:1px solid var(--line);padding:1px 7px;border-radius:6px}
.nav{display:flex;gap:10px;margin-top:22px}.nav .btn{margin-top:0}
.ghost{background:transparent;color:var(--muted);border:1px solid var(--line)}
.copy{background:var(--surface);color:var(--ink);border:1px solid var(--line)}
.tip{margin-top:16px;color:var(--muted);font-size:14px}
.how{margin-top:22px;border:1px solid var(--line);border-radius:14px;background:var(--surface)}
.row{display:flex;flex-wrap:wrap;align-items:center;gap:8px;padding:14px 16px;border-bottom:1px solid var(--line)}.row:last-child{border-bottom:0}
.ico{font:600 13px -apple-system,'Segoe UI',sans-serif;padding:3px 9px;border-radius:8px;background:var(--bg);border:1px solid var(--line)}
.arr{color:var(--accent);font-weight:700}
.row p{flex-basis:100%;margin-top:6px;font-size:15px}
.link{display:block;margin:14px auto 0;background:none;border:0;color:var(--accent);font:15px -apple-system,'Segoe UI',sans-serif;text-decoration:underline}
</style></head><body>
<div class='top'><div class='logo'><svg viewBox='0 0 64 64' aria-hidden='true'><rect width='64' height='64' rx='15' fill='#2f6fe6'/><g fill='none' stroke='#fff' stroke-width='5' stroke-linecap='round' stroke-linejoin='round'><path d='M15 25h30M37 17l8 8-8 8'/><path d='M49 41H19M27 33l-8 8 8 8' opacity='.7'/></g></svg>plonk</div><div class='count' id='n'></div></div>
<div class='bar'><i id='p'></i></div>

<section class='step'>
<h1>Connected to {{NAME}}</h1>
<p class='muted'>plonk moves things between this iPhone and your PC.</p>
<div class='how'>
<div class='row'><span class='ico'>iPhone</span><span class='arr'>&rarr;</span><span class='ico'>PC</span><p>Take a screenshot. It pops up on the PC by itself, ready to paste.</p></div>
<div class='row'><span class='ico'>PC</span><span class='arr'>&rarr;</span><span class='ico'>iPhone</span><p>Copy on the PC. Say <b>Hey Siri, plonk</b>. Paste on the iPhone.</p></div>
</div>
<p class='tip'>Setup is 4 short steps, about two minutes. Keep this page open.</p>
<button class='btn' data-next type='button'>Start</button>
</section>

<section class='step'>
<h1>Copy your link</h1>
<p class='muted'>This link tells plonk where your PC is. Nothing else to do here.</p>
<button class='btn' data-copy data-next type='button'>Copy link</button>
<textarea id='c' readonly>{{CODE}}</textarea>
<p class='tip'>It is private. Do not share it.</p>
<div class='nav'><button class='btn ghost' data-back type='button'>Back</button></div>
</section>

<section class='step'>
<h1>Add the plonk shortcut</h1>
<p class='muted'>Tap the button below. Then:</p>
<ol class='do'><li>Tap <b>Get Shortcut</b>, then <b>Set Up Shortcut</b></li><li>Tap the empty field, then <b>Paste</b></li><li>Tap <b>Add Shortcut</b>. Had plonk before? Tap <b>Replace</b>.</li><li>Come back to this page</li></ol>
<a class='btn' href='{{SHORTCUT}}'>Add plonk</a>
<button class='link' data-copy type='button'>Field empty? Copy the link again</button>
<div class='nav'><button class='btn ghost' data-back type='button'>Back</button><button class='btn alt' data-next type='button'>Done, next</button></div>
</section>

<section class='step'>
<h1>Turn on automatic</h1>
<p class='muted'>iPhone keeps new shortcuts from starting by themselves until you say so. Tap the button. Then:</p>
<ol class='do'><li>Tap the arrow next to <b>Screenshot</b></li><li>Turn on <b>Automation</b></li><li>Tap <b>&lsaquo;</b> at the top left and come back here</li></ol>
<a class='btn' href='shortcuts://open-shortcut?name=plonk'>Open plonk</a>
<p class='tip'>Needs iOS 27. On an older iPhone, skip this: say Hey Siri, plonk right after a screenshot.</p>
<div class='nav'><button class='btn ghost' data-back type='button'>Back</button><button class='btn alt' data-next type='button'>Done, next</button></div>
</section>

<section class='step'>
<h1>Try it</h1>
<p class='muted'>One test, then you are done.</p>
<ol class='do'><li>Take a screenshot: side button + volume up</li><li>If the iPhone asks anything: tap <b>Always Allow</b></li><li>Look at the PC: your screenshot pops up bottom right</li></ol>
<p class='tip'>Always Allow, not Allow Once. Otherwise it asks every time.</p>
<p class='tip'>Nothing on the PC? Go back one step and check that Automation is on.</p>
<div class='nav'><button class='btn ghost' data-back type='button'>Back</button><button class='btn alt' data-next type='button'>It worked</button></div>
</section>

<section class='step'>
<h1>You are set</h1>
<div class='how'>
<div class='row'><span class='ico'>iPhone</span><span class='arr'>&rarr;</span><span class='ico'>PC</span><p>Take a screenshot. It pops up on the PC. Click <b>Copy</b> or just press <b>Ctrl+V</b>.</p></div>
<div class='row'><span class='ico'>PC</span><span class='arr'>&rarr;</span><span class='ico'>iPhone</span><p>Copy on the PC. Say <b>Hey Siri, plonk</b>. Paste on the iPhone.</p></div>
</div>
<p class='tip'>Rather tap than talk? Settings, Accessibility, Touch, Back Tap, Triple Tap: plonk. Then tap the back of the iPhone three times.</p>
<p class='tip'>Everything also lands in Downloads\plonk on the PC.</p>
<div class='nav'><button class='btn ghost' data-back type='button'>Back</button></div>
</section>

<script>
(function(){
  var steps=document.querySelectorAll('.step'),i=0,key='plonk-step4';
  try{i=Math.min(parseInt(localStorage.getItem(key)||'0',10)||0,steps.length-1)}catch(e){}
  function show(k){
    i=Math.max(0,Math.min(k,steps.length-1));
    for(var s=0;s<steps.length;s++)steps[s].className='step'+(s===i?' on':'');
    document.getElementById('n').textContent=(i===0||i===steps.length-1)?'':'Step '+i+' of '+(steps.length-2);
    document.getElementById('p').style.width=(i/(steps.length-1)*100)+'%';
    try{localStorage.setItem(key,String(i))}catch(e){}
    window.scrollTo(0,0);
  }
  function copy(b,then){
    var t=document.getElementById('c'),old=b.textContent;
    function done(){b.textContent='Copied';setTimeout(function(){b.textContent=old;if(then)then()},then?400:1500)}
    if(navigator.clipboard&&window.isSecureContext){navigator.clipboard.writeText(t.value).then(done,function(){fallback()})}else{fallback()}
    function fallback(){var x=document.createElement('textarea');x.value=t.value;x.setAttribute('style','position:fixed;top:0;left:0;width:1px;height:1px;opacity:0;font-size:16px');document.body.appendChild(x);x.focus();x.select();x.setSelectionRange(0,x.value.length);try{document.execCommand('copy')}catch(e){}x.blur();document.body.removeChild(x);done()}
  }
  document.addEventListener('click',function(e){
    var b=e.target.closest('button,a');if(!b)return;
    if(b.hasAttribute('data-copy')){
      var href=b.tagName==='A'?b.getAttribute('href'):null;if(href)e.preventDefault();
      var nx=b.hasAttribute('data-next');
      copy(b,(href||nx)?function(){if(nx)show(i+1);if(href)location.href=href}:null);return}
    if(b.hasAttribute('data-next'))show(i+1);
    if(b.hasAttribute('data-back'))show(i-1);
  });
  show(i);
})();
</script></body></html>";
    }

    public static class Net
    {
        public static string LanIp()
        {
            List<string> priv = new List<string>();
            List<string> other = new List<string>();
            try
            {
                foreach (NetworkInterface ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    if (ni.OperationalStatus != OperationalStatus.Up) continue;
                    if (ni.NetworkInterfaceType == NetworkInterfaceType.Loopback || ni.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;
                    string label = (ni.Name + " " + ni.Description).ToLowerInvariant();
                    if (label.Contains("vethernet") || label.Contains("virtualbox") || label.Contains("vmware") || label.Contains("hyper-v")) continue;

                    IPInterfaceProperties props = ni.GetIPProperties();
                    bool gateway = false;
                    foreach (GatewayIPAddressInformation g in props.GatewayAddresses)
                    {
                        if (g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any)) gateway = true;
                    }
                    if (!gateway) continue;

                    foreach (UnicastIPAddressInformation u in props.UnicastAddresses)
                    {
                        if (u.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                        string ip = u.Address.ToString();
                        if (ip.StartsWith("169.254.")) continue;
                        if (IsPrivate(u.Address)) priv.Add(ip); else other.Add(ip);
                    }
                }
            }
            catch (Exception) { }
            if (priv.Count > 0) return priv[0];
            if (other.Count > 0) return other[0];
            return "127.0.0.1";
        }

        private static bool IsPrivate(IPAddress a)
        {
            byte[] b = a.GetAddressBytes();
            return b[0] == 10 || (b[0] == 192 && b[1] == 168) || (b[0] == 172 && b[1] >= 16 && b[1] <= 31);
        }
    }
}
