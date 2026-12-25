using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Wisp
{
    // Frostfox's own pages: frostfox://start, settings, history, bookmarks, downloads and extensions
    static class Pages
    {
        public const string Start = "frostfox://start/";
        static string page;
        static string IconDir => Path.Combine(Store.Data, "icons");

        static object State() => new
        {
            scripts = Scripts.All.Select(s => new { s.id, name = s.Name, about = s.About, version = s.Version, where = s.Where, s.on }), settings = Store.All(), dark = Look.Dark, isPrivate = Store.Private, version = Store.Version,
            marks = Store.Marks, browsers = Wisp.Import.Found.Select(b => new { b.id, b.name }), logins = Passwords.List.OrderBy(l => l.site.Substring(l.site.IndexOf('/') + 2)).Select(l => new { l.id, site = l.site.Substring(l.site.IndexOf('/') + 2), l.user }), downloads = Downloads.List.Select(d => d.Info()), folder = Store.Str("folder") != "" ? Store.Str("folder") : "Downloads",
            extensions = Extensions.All.Select(e => new { id = e.Id, name = e.Name, about = e.About, version = e.Version, on = e.Enabled, pinned = e.Pinned, options = e.Options != null, icon = e.Icon != null }),
        };

        public static void Serve(object o, CoreWebView2WebResourceRequestedEventArgs e)
        {
            var u = new Uri(e.Request.Uri); if (u.Scheme != "frostfox") return;
            Stream body = null; var type = "text/html; charset=utf-8";
            if (u.AbsolutePath.StartsWith("/icon/"))
            {
                var f = Path.Combine(IconDir, Safe(u.AbsolutePath.Substring(6)) + ".png");
                if (File.Exists(f)) { body = new MemoryStream(File.ReadAllBytes(f)); type = "image/png"; }
            }
            else if (u.AbsolutePath.StartsWith("/ext/"))
            {
                var x = Extensions.All.FirstOrDefault(a => a.Id == u.AbsolutePath.Substring(5));
                if (x?.Icon != null) { body = new MemoryStream(File.ReadAllBytes(x.Icon)); type = x.Icon.EndsWith(".svg") ? "image/svg+xml" : "image/png"; }
            }
            else if (u.AbsolutePath == "/" || u.AbsolutePath == "")
            {
                if (page == null) using (var r = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("app.html"))) page = r.ReadToEnd();
                var html = page.Replace("/*STATE*/null", Store.Json.Serialize(State())).Replace("data-theme=\"light\"", Look.Dark ? "data-theme=\"dark\"" : "data-theme=\"light\"");
                body = new MemoryStream(Encoding.UTF8.GetBytes(html));
            }
            e.Response = body == null ? Engine.Env.CreateWebResourceResponse(null, 404, "Not found", "") : Engine.Env.CreateWebResourceResponse(body, 200, "OK", "Content-Type: " + type + "\r\nCache-Control: no-store\r\nX-Content-Type-Options: nosniff\r\nX-Frame-Options: DENY");
        }

        static string Safe(string host) => Regex.Replace(host.ToLowerInvariant(), "[^a-z0-9.-]", "_");
        public static bool HasIcon(string host) => File.Exists(Path.Combine(IconDir, Safe(host) + ".png"));
        // Icons without any color may be the blank globe that older versions saved for sites whose icon wasn't there yet
        static readonly Dictionary<string, bool> gray = new Dictionary<string, bool>();
        public static bool Doubtful(string host)
        {
            if (!HasIcon(host)) return true; if (gray.TryGetValue(host, out var known)) return known; var is_ = true;
            try { var b = new FormatConvertedBitmap((BitmapSource)Picture(Path.Combine(IconDir, Safe(host) + ".png")), System.Windows.Media.PixelFormats.Bgra32, null, 0); var px = new byte[b.PixelWidth * b.PixelHeight * 4]; b.CopyPixels(px, b.PixelWidth * 4, 0); for (var i = 0; i < px.Length && is_; i += 4) if (px[i + 3] > 40 && Math.Max(px[i], Math.Max(px[i + 1], px[i + 2])) - Math.Min(px[i], Math.Min(px[i + 1], px[i + 2])) > 24) is_ = false; } catch { }
            return gray[host] = is_;
        }
        // "also" is the address that led here, such as a short link in a bookmark
        public static ImageSource KeepIcon(string host, Stream png, string also = null)
        {
            if (png == null) return null;
            var m = new MemoryStream(); png.CopyTo(m); if (m.Length == 0) return null;
            if (host != null) try { Directory.CreateDirectory(IconDir); var to = Path.Combine(IconDir, Safe(host) + ".png"); if (!File.Exists(to) || new FileInfo(to).Length != m.Length) { File.WriteAllBytes(to, m.ToArray()); gray.Remove(host); } if (also != null && also != host && !HasIcon(also)) File.WriteAllBytes(Path.Combine(IconDir, Safe(also) + ".png"), m.ToArray()); } catch { }
            m.Position = 0; return Picture(m);
        }
        static ImageSource Picture(Stream s, int size = 32) { try { var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.DecodePixelWidth = size; b.StreamSource = s; b.EndInit(); b.Freeze(); return b; } catch { return null; } }
        public static ImageSource Picture(string file, int size = 32) { try { if (file != null && !file.EndsWith(".svg") && File.Exists(file)) using (var f = File.OpenRead(file)) return Picture(f, size); } catch { } return null; }
        public static ImageSource SavedIcon(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) && File.Exists(Path.Combine(IconDir, Safe(u.Host) + ".png")) ? Picture(Path.Combine(IconDir, Safe(u.Host) + ".png")) : null;

        public static void Refresh()
        {
            var tabs = MainWindow.Every.Where(t => t.Internal && t.Core != null && !t.Core.IsSuspended).ToList(); if (tabs.Count == 0) return;
            var json = Store.Json.Serialize(State());
            foreach (var t in tabs) try { t.Core.PostWebMessageAsJson(json); } catch { }
        }

        public static async void Message(Tab t, string json)
        {
            try
            {
                var m = Store.Json.Deserialize<Dictionary<string, object>>(json);
                string S(string k) => m.TryGetValue(k, out var v) ? v as string : null;
                var win = t.Win; var x = Extensions.All.FirstOrDefault(e => e.Id == S("id"));
                switch (S("c"))
                {
                    case "set": Store.Set(S("k"), m["v"]); break;
                    case "reset": Store.Reset(); break;
                    case "go": win.Navigate(S("q")); break;
                    case "open": win.Open(S("url"), true, t); break;
                    case "default": System.Diagnostics.Process.Start("ms-settings:defaultapps"); break;
                    case "folder": { var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Where should Frostfox save files?" }; if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) Store.Set("folder", d.SelectedPath); break; }
                    case "wallpaper": StartPage.Choose(win); break;
                    case "import": Import(); break;
                    case "script-on": { var s = Scripts.All.FirstOrDefault(a => a.id == S("id")); if (s != null) await Scripts.Turn(s, (bool)m["v"]); break; }
                    case "script-code": { var s = Scripts.All.FirstOrDefault(a => a.id == S("id")); if (s != null) t.Core?.PostWebMessageAsJson(Store.Json.Serialize(new { edit = new { s.id, code = s.Code } })); break; }
                    case "script-remove": { var s = Scripts.All.FirstOrDefault(a => a.id == S("id")); if (s != null && Look.Ask(win, "Remove " + s.Name + "?", "The script and everything it saved are deleted. It can't be undone.", "Remove")) await Scripts.Remove(s); break; }
                    case "script-save": try { var s = await Scripts.Put(S("id"), S("code"), null); t.Core?.PostWebMessageAsJson(Store.Json.Serialize(new { saved = s.id })); } catch (Exception e) { Look.Ask(win, "Couldn't save the script", e.Message, "OK", null); } break;
                    case "script-file": { var d = new OpenFileDialog { Filter = "User scripts|*.js;*.txt", Title = "Choose a script", Multiselect = true }; if (d.ShowDialog() == true) foreach (var f in d.FileNames) try { await Scripts.Put(null, File.ReadAllText(f), null); } catch (Exception e) { Look.Ask(win, "Couldn't add " + Path.GetFileName(f), e.Message, "OK", null); } break; }
                    case "import-from": await ImportFrom(Wisp.Import.Found.FirstOrDefault(b => b.id == S("id"))); break;
                    case "pw-page": win.OpenOwn("passwords"); break;
                    case "pw-import": ImportPasswords(); break;
                    case "pw-remove": Passwords.Remove(S("id")); Refresh(); win.Refocus(); break;
                    case "pw-clear": if (Look.Ask(win, "Delete all saved logins?", "This removes every login you imported into Frostfox. It can't be undone. Your other browsers keep theirs.", "Delete all")) { Passwords.Clear(); Refresh(); win.Refocus(); } break;
                    case "unmark": Store.RemoveMark(S("url")); break;
                    case "clear": if (Look.Ask(win, "Clear browsing data?", "This deletes your history, cookies and saved website files. You'll be signed out of websites. It can't be undone.", "Clear data")) { await Clear(true, true); } break;
                    case "history": { var q = (S("q") ?? "").ToLowerInvariant(); var hit = Store.History.Where(h => q == "" || h.title.ToLowerInvariant().Contains(q) || h.url.ToLowerInvariant().Contains(q)).Take(300); t.Core?.PostWebMessageAsJson(Store.Json.Serialize(new { history = hit })); break; }
                    case "forget": Store.Forget(S("url")); break;
                    case "file": Downloads.Act(S("id"), S("do")); break;
                    case "ext-on": if (x != null) await Extensions.Enable(x, (bool)m["v"]); break;
                    case "ext-pin": if (x != null) Extensions.Pin(x, (bool)m["v"]); break;
                    case "ext-options": if (x?.Options != null) win.Open($"chrome-extension://{x.Id}/{x.Options.TrimStart('/')}", true, t); break;
                    case "ext-remove": if (x != null && Look.Ask(win, "Remove " + x.Name + "?", "The extension and its settings are deleted from Frostfox.", "Remove")) await Extensions.Remove(x); break;
                    case "ext-folder": { var d = new System.Windows.Forms.FolderBrowserDialog { Description = "Pick the extension's folder (the one with manifest.json in it)" }; if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) await win.AddExtension(null, d.SelectedPath); break; }
                }
            }
            catch (Exception e) { App.Log(e); }
        }

        public static async System.Threading.Tasks.Task Clear(bool history, bool cookies)
        {
            if (history) Store.Forget(null);
            var k = (CoreWebView2BrowsingDataKinds)0;
            if (history) k |= CoreWebView2BrowsingDataKinds.BrowsingHistory | CoreWebView2BrowsingDataKinds.DownloadHistory | CoreWebView2BrowsingDataKinds.DiskCache;
            if (cookies) k |= CoreWebView2BrowsingDataKinds.Cookies | CoreWebView2BrowsingDataKinds.LocalStorage | CoreWebView2BrowsingDataKinds.IndexedDb | CoreWebView2BrowsingDataKinds.CacheStorage | CoreWebView2BrowsingDataKinds.ServiceWorkers;
            if (k != 0 && Engine.Profile != null) await Engine.Profile.ClearBrowsingDataAsync(k);
            Refresh();
        }

        static void ImportPasswords()
        {
            var win = MainWindow.Me; var d = new OpenFileDialog { Filter = "Passwords file|*.csv", Title = "Choose the passwords file you exported" }; if (d.ShowDialog() != true) return;
            int n, skipped; try { n = Passwords.Import(d.FileName, out skipped); } catch (Exception e) { Look.Ask(win, "Couldn't import that file", e.Message, "OK", null); return; }
            Refresh(); win.Refocus();
            if (Look.Ask(win, n + " logins imported", (skipped > 0 ? skipped + " entries were skipped, such as app logins. " : "") + "The file you picked has all your passwords in plain text, so anyone who opens it can read them. Delete it now?", "Delete the file", "Keep it"))
                try { File.Delete(d.FileName); } catch { Look.Ask(win, "Couldn't delete the file", "Please delete it yourself: " + d.FileName, "OK", null); }
        }

        // Every browser can export bookmarks to the same kind of .html file
        static void Import()
        {
            var d = new OpenFileDialog { Filter = "Bookmarks file|*.html;*.htm", Title = "Choose the bookmarks file you exported" }; if (d.ShowDialog() != true) return;
            var found = Wisp.Import.Html(File.ReadAllText(d.FileName)); Added(found, Store.AddMarks(found), "that file");
        }
        static void Added(List<Store.Mark> found, int added, string from)
        {
            if (added > 0) MainWindow.Me.MarkIcons();
            Look.Ask(MainWindow.Me, found.Count == 0 ? "No bookmarks found" : added == 0 ? "You already have these" : added + (added == 1 ? " bookmark added" : " bookmarks added"), found.Count == 0 ? "There are no bookmarks in " + from + "." : added == 0 ? "Every bookmark in " + from + " is already in Frostfox." : (found.Count > added ? found.Count - added + " more were already in Frostfox or saved twice. " : "") + "They're on the bookmarks bar and in Bookmarks, in the same folders as before.", "OK", null);
            Refresh(); MainWindow.Me.Refocus();
        }
        // Copies the bookmarks straight from another browser on this PC
        static async System.Threading.Tasks.Task ImportFrom(Wisp.Import.Source b)
        {
            if (b == null) return;
            try
            {
                var found = await System.Threading.Tasks.Task.Run(() => { var m = Wisp.Import.Read(b); try { Wisp.Import.Icons(b, m); } catch (Exception e) { App.Log(e); } return m; });
                Added(found, Store.AddMarks(found), b.name);
            }
            catch (Exception e) { App.Log(e); Look.Ask(MainWindow.Me, "Couldn't read " + b.name + "'s bookmarks", e.Message + " Close " + b.name + " and try again, or export your bookmarks there and use Import file.", "OK", null); }
        }
    }
}
