using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Wisp
{
    // The shared web engine: one environment and one profile for every tab.
    static class Engine
    {
        public static CoreWebView2Environment Env;
        public static bool Started;
        // A profile only works while the page it came from is open, so ask an open one each time
        public static CoreWebView2Profile Profile => Started ? Live()?.Profile : null;
        static CoreWebView2 Live()
        {
            var w = MainWindow.Me; if (w.Current?.Core != null) return w.Current.Core;
            return w.Tabs.Select(t => t.Core).FirstOrDefault(c => c != null);
        }

        public static async Task Start()
        {
            var flags = new List<string>();
            if (!Store.On("gpu")) flags.Add("--disable-gpu");
            if (!Store.On("motion")) flags.Add("--force-prefers-reduced-motion");
            if (Store.Str("memory") == "Maximum") flags.Add("--process-per-site");
            var scheme = new CoreWebView2CustomSchemeRegistration("wisp") { TreatAsSecure = true, HasAuthorityComponent = true };
            var opt = new CoreWebView2EnvironmentOptions(string.Join(" ", flags), null, null, false, new List<CoreWebView2CustomSchemeRegistration> { scheme }) { AreBrowserExtensionsEnabled = true };
            Extensions.SwapUpdates();
            Env = await CoreWebView2Environment.CreateAsync(null, Path.Combine(Store.Data, "Profile"), opt);
        }

        public static void Tune()
        {
            var p = Profile; if (p == null) return;
            p.PreferredColorScheme = Look.Dark && Store.On("darkSites") ? CoreWebView2PreferredColorScheme.Dark : CoreWebView2PreferredColorScheme.Light;
            p.PreferredTrackingPreventionLevel = Store.Str("tracking") == "Strict" ? CoreWebView2TrackingPreventionLevel.Strict : Store.Str("tracking") == "Basic" ? CoreWebView2TrackingPreventionLevel.Basic : CoreWebView2TrackingPreventionLevel.Balanced;
            p.IsPasswordAutosaveEnabled = Store.On("passwords") && !Store.Private;
            p.IsGeneralAutofillEnabled = Store.On("autofill") && !Store.Private;
            var f = Store.Str("folder"); if (f != "" && Directory.Exists(f)) p.DefaultDownloadFolderPath = f;
        }

        // Memory used by Wisp and all of its web processes
        public static long Memory()
        {
            long sum = 0;
            try
            {
                sum = Process.GetCurrentProcess().PrivateMemorySize64;
                foreach (var p in Env.GetProcessInfos()) try { sum += Process.GetProcessById(p.ProcessId).PrivateMemorySize64; } catch { }
            }
            catch { }
            return sum;
        }
    }

    class Ext
    {
                public string Id, Name, About = "", Version = "", Folder, Popup, Options, Icon;
        public bool Enabled, Pinned, IsBlocker;
    }

    // uBlock Origin Lite and extensions added by the user
    static class Extensions
    {
        class Saved { public string folder { get; set; } public bool pinned { get; set; } }
        static Dictionary<string, Saved> saved = new Dictionary<string, Saved>();
        public static List<Ext> All = new List<Ext>();
        public static IEnumerable<Ext> Mine => All.Where(e => !e.IsBlocker);
        public static Ext Blocker => All.FirstOrDefault(e => e.IsBlocker);
        public static event Action Changed;
        static string BlockerDir => Path.Combine(Store.AppDir, "ublock");
        static string Dir => Path.Combine(Store.Main, "Extensions");
        static readonly HttpClient web = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };

        public static async Task Start()
        {
            saved = Store.Read<Dictionary<string, Saved>>("extensions.json") ?? saved;
            await Refresh();
            // A moved or reinstalled Wisp has a new folder, so look for the blocker that belongs to this one
            if (Directory.Exists(BlockerDir) && Blocker == null)
            {
                var e = await Engine.Profile.AddBrowserExtensionAsync(BlockerDir);
                foreach (var old in saved.Where(s => s.Value.folder.EndsWith("\\ublock")).Select(s => s.Key).ToList())
                {
                    var x = All.FirstOrDefault(a => a.Id == old); if (x != null) try { await (await Real(old)).RemoveAsync(); } catch { }
                    saved.Remove(old);
                }
                saved[e.Id] = new Saved { folder = BlockerDir }; Save(); await Refresh();
            }
            if (Blocker != null && Blocker.Enabled != Store.On("block")) await Enable(Blocker, Store.On("block"));
        }

        static async Task<CoreWebView2BrowserExtension> Real(string id) => (await Engine.Profile.GetBrowserExtensionsAsync()).First(e => e.Id == id);
        static void Save() => Store.Write("extensions.json", saved);

        public static async Task Refresh()
        {
            var list = new List<Ext>();
            foreach (var c in await Engine.Profile.GetBrowserExtensionsAsync())
                if (saved.TryGetValue(c.Id, out var s) && Directory.Exists(s.folder))
                    try { list.Add(Describe(c, s)); } catch (Exception e) { App.Log(e); }
            All = list; Changed?.Invoke();
        }

        static Ext Describe(CoreWebView2BrowserExtension c, Saved s)
        {
            var m = Manifest(s.folder);
            var x = new Ext { Enabled = c.IsEnabled, Id = c.Id, Folder = s.folder, Pinned = s.pinned, IsBlocker = s.folder.Equals(BlockerDir, StringComparison.OrdinalIgnoreCase), Name = Words(s.folder, m, Str(m, "name")) ?? c.Name, About = Words(s.folder, m, Str(m, "description")) ?? "", Version = Str(m, "version") };
            var act = Map(m, "action") ?? Map(m, "browser_action") ?? Map(m, "page_action");
            x.Popup = act == null ? null : Str(act, "default_popup");
            x.Options = Str(m, "options_page") ?? (Map(m, "options_ui") is Dictionary<string, object> o ? Str(o, "page") : null);
            var icons = Map(m, "icons"); string icon = null;
            if (icons != null) icon = icons.OrderBy(k => Math.Abs((int.TryParse(k.Key, out var n) ? n : 999) - 48)).Select(k => k.Value as string).FirstOrDefault();
            if (icon == null && act != null) icon = Str(act, "default_icon") ?? Map(act, "default_icon")?.Values.LastOrDefault() as string;
            if (icon != null) { var p = Path.GetFullPath(Path.Combine(s.folder, icon.TrimStart('/').Replace('/', '\\'))); if (p.StartsWith(s.folder) && File.Exists(p)) x.Icon = p; }
            return x;
        }

        public static Dictionary<string, object> Manifest(string folder) => Store.Json.Deserialize<Dictionary<string, object>>(Regex.Replace(File.ReadAllText(Path.Combine(folder, "manifest.json")), @"^\s*//.*$", "", RegexOptions.Multiline));
        static string Str(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as string : null;
        static Dictionary<string, object> Map(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
        static List<string> List(Dictionary<string, object> d, string k) => d.TryGetValue(k, out var v) && v is System.Collections.ArrayList a ? a.OfType<string>().ToList() : new List<string>();

        // __MSG_name__ texts live in the extension's language files
        static string Words(string folder, Dictionary<string, object> m, string s)
        {
            if (s == null || !s.StartsWith("__MSG_")) return s;
            var key = s.Substring(6).TrimEnd('_');
            foreach (var lang in new[] { "en", "en_US", Str(m, "default_locale") })
                try
                {
                    var f = Path.Combine(folder, "_locales", lang ?? "en", "messages.json"); if (!File.Exists(f)) continue;
                    var all = Store.Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
                    var hit = all.FirstOrDefault(p => p.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value as Dictionary<string, object>;
                    if (hit != null) return Str(hit, "message");
                }
                catch { }
            return null;
        }

        public static string StoreId(string url)
        {
            var m = Regex.Match(url ?? "", @"^https://(?:chromewebstore\.google\.com/detail/|chrome\.google\.com/webstore/detail/)(?:[^/?#]+/)?([a-p]{32})(?:[/?#]|$)");
            return m.Success ? m.Groups[1].Value : null;
        }

        static async Task<byte[]> Download(string id)
        {
            var v = Engine.Env.BrowserVersionString.Split(' ')[0];
            var r = await web.GetAsync($"https://clients2.google.com/service/update2/crx?response=redirect&prodversion={v}&acceptformat=crx2,crx3&x=id%3D{id}%26installsource%3Dondemand%26uc");
            if (!r.IsSuccessStatusCode || r.StatusCode == System.Net.HttpStatusCode.NoContent) throw new Exception("The Chrome Web Store didn't send this extension. It may be removed or not made for this kind of browser.");
            return await r.Content.ReadAsByteArrayAsync();
        }

        // A .crx is a zip with a signed header. The key inside it gives the extension its store id.
        static void Unpack(byte[] crx, string id, string to)
        {
            if (crx.Length < 16 || Encoding.ASCII.GetString(crx, 0, 4) != "Cr24" || BitConverter.ToInt32(crx, 4) != 3) throw new Exception("That download isn't a Chrome extension.");
            var head = BitConverter.ToInt32(crx, 8); if (head < 0 || head > crx.Length - 12) throw new Exception("The extension file is damaged.");
            string key = null;
            foreach (var proof in Fields(crx, 12, head).Where(f => f.Item1 == 2 || f.Item1 == 3))
                foreach (var f in Fields(crx, proof.Item2, proof.Item3).Where(f => f.Item1 == 1))
                {
                    var pub = crx.Skip(f.Item2).Take(f.Item3).ToArray();
                    using (var sha = SHA256.Create())
                    {
                        var hash = sha.ComputeHash(pub); var name = new StringBuilder();
                        for (var i = 0; i < 16; i++) { name.Append((char)('a' + (hash[i] >> 4))); name.Append((char)('a' + (hash[i] & 15))); }
                        if (name.ToString() == id) key = Convert.ToBase64String(pub);
                    }
                }
            if (key == null) throw new Exception("The extension file doesn't match the one you picked, so Wisp didn't add it.");
            if (Directory.Exists(to)) Directory.Delete(to, true);
            Directory.CreateDirectory(to); var root = Path.GetFullPath(to) + "\\"; long size = 0;
            using (var zip = new ZipArchive(new MemoryStream(crx, 12 + head, crx.Length - 12 - head)))
                foreach (var e in zip.Entries)
                {
                    var p = Path.GetFullPath(Path.Combine(to, e.FullName));
                    if (!p.StartsWith(root, StringComparison.OrdinalIgnoreCase)) throw new Exception("The extension file is damaged.");
                    if (e.FullName.StartsWith("_metadata/")) continue;
                    if (e.FullName.EndsWith("/")) { Directory.CreateDirectory(p); continue; }
                    if ((size += e.Length) > 500_000_000) throw new Exception("This extension is too big.");
                    Directory.CreateDirectory(Path.GetDirectoryName(p)); e.ExtractToFile(p, true);
                }
            var m = Manifest(to); m["key"] = key; m.Remove("update_url"); Adapt(to, m);
            File.WriteAllText(Path.Combine(to, "manifest.json"), Store.Json.Serialize(m));
        }

        // Here every tab counts as its own window, so "the active tab" would be the extension's own popup.
        // This small helper points it at the page the user was looking at.
        public const string Helper = @"(()=>{const T=self.chrome&&chrome.tabs;if(!T||T.wisp)return;const q=T.query.bind(T),me=location.origin+'/';T.wisp=1;
const asked=o=>o&&o.active&&(o.currentWindow||o.lastFocusedWindow||Object.keys(o).length===1);
const find=async o=>{if(!asked(o))return q(o||{});const all=(await q({})).filter(t=>!(t.url||'').startsWith(me)&&!(t.url||'').startsWith('chrome-extension://'));const hit=all.sort((a,b)=>(b.lastAccessed||0)-(a.lastAccessed||0))[0];return hit?[Object.assign({},hit,{active:true})]:[]};
T.query=(o,cb)=>{const p=find(o);if(typeof cb!=='function')return p;p.then(cb)};
if(self.document){T.create=(o,cb)=>{open(new URL((o&&o.url)||'about:blank',location.href).href);const p=Promise.resolve({id:-1,url:o&&o.url});if(typeof cb!=='function')return p;p.then(cb)}}})();";
        static void Adapt(string dir, Dictionary<string, object> m)
        {
            var back = Map(m, "background"); var worker = back == null ? null : Str(back, "service_worker"); if (worker == null) return;
            var name = worker.TrimStart('/'); var file = Path.GetFullPath(Path.Combine(dir, name.Replace('/', '\\'))); if (!file.StartsWith(Path.GetFullPath(dir)) || !File.Exists(file)) return;
            var own = Path.GetFileName(name); var at = Path.GetDirectoryName(file); var folder = name.Substring(0, name.Length - own.Length);
            File.WriteAllText(Path.Combine(at, "wisp-helper.js"), Helper);
            var load = Str(back, "type") == "module" ? "import './wisp-helper.js';\nimport " + Store.Json.Serialize("./" + own) + ";\n" : "importScripts('/" + folder + "wisp-helper.js', " + Store.Json.Serialize("/" + name) + ");\n";
            File.WriteAllText(Path.Combine(at, "wisp-worker.js"), load); back["service_worker"] = folder + "wisp-worker.js";
        }

        static IEnumerable<Tuple<int, int, int>> Fields(byte[] b, int at, int len)
        {
            var end = at + len;
            while (at < end)
            {
                var tag = Num(b, ref at); if ((tag & 7) != 2) yield break;
                var n = (int)Num(b, ref at); if (n < 0 || at + n > end) yield break;
                yield return Tuple.Create((int)(tag >> 3), at, n); at += n;
            }
        }
        static long Num(byte[] b, ref int at) { long v = 0; for (var s = 0; at < b.Length && s < 63; s += 7) { var x = b[at++]; v |= (long)(x & 127) << s; if (x < 128) break; } return v; }

        // Fetches an extension and says what it wants before anything runs
        public static async Task<Tuple<string, string, string>> Fetch(string id)
        {
            var to = Path.Combine(Dir, id + ".try");
            var crx = await Download(id);
            await Task.Run(() => Unpack(crx, id, to));
            return Read(to);
        }
        public static Tuple<string, string, string> Read(string folder)
        {
            var m = Manifest(folder);
            if (!(m.TryGetValue("manifest_version", out var v) && v is int n && n >= 3)) throw new Exception("This extension uses the old format (Manifest V2), which Microsoft and Google have switched off.");
            return Tuple.Create(folder, Words(folder, m, Str(m, "name")) ?? "Extension", Wants(m));
        }

        static string Wants(Dictionary<string, object> m)
        {
            var p = List(m, "permissions"); var hosts = List(m, "host_permissions");
            if (m.TryGetValue("content_scripts", out var cs) && cs is System.Collections.ArrayList a) foreach (var c in a.OfType<Dictionary<string, object>>()) hosts.AddRange(List(c, "matches"));
            var w = new List<string>();
            if (hosts.Any(h => h == "<all_urls>" || Regex.IsMatch(h, @"^(\*|https?)://\*/"))) w.Add("read and change everything on every website");
            else if (hosts.Count > 0) w.Add("read and change your data on " + string.Join(", ", hosts.Select(h => Regex.Match(h, @"://(?:\*\.)?([^/]+)").Groups[1].Value).Where(h => h != "").Distinct().Take(4)));
            foreach (var t in new[] { ("history", "see your browsing history"), ("tabs", "see your open tabs"), ("downloads", "manage your downloads"), ("bookmarks", "read and change bookmarks"), ("cookies", "read cookies"), ("clipboardRead", "read what you copy"), ("nativeMessaging", "talk to other apps on this PC"), ("proxy", "change your internet connection"), ("debugger", "fully control web pages") })
                if (p.Contains(t.Item1)) w.Add(t.Item2);
            return w.Count == 0 ? "It doesn't ask for any special access." : "It will be able to " + string.Join(", ", w) + ". Only add it if you trust it.";
        }

        public static async Task<Ext> Add(string from, string id)
        {
            var folder = from;
            if (id != null)
            {
                folder = Path.Combine(Dir, id);
                var old = All.FirstOrDefault(e => e.Id == id); if (old != null) await (await Real(id)).RemoveAsync();
                if (Directory.Exists(folder)) Directory.Delete(folder, true);
                Directory.Move(from, folder);
            }
            var c = await Engine.Profile.AddBrowserExtensionAsync(folder);
            saved[c.Id] = new Saved { folder = folder, pinned = true }; Save(); await Refresh();
            return All.FirstOrDefault(e => e.Id == c.Id);
        }
        public static async Task Remove(Ext e)
        {
            await (await Real(e.Id)).RemoveAsync(); saved.Remove(e.Id); Save();
            if (e.Folder.StartsWith(Dir)) try { Directory.Delete(e.Folder, true); } catch { }
            await Refresh();
        }
        public static async Task Enable(Ext e, bool on) { await (await Real(e.Id)).EnableAsync(on); await Refresh(); }
        public static void Pin(Ext e, bool on) { e.Pinned = saved[e.Id].pinned = on; Save(); Changed?.Invoke(); }
        public static void Drop(string folder) { try { if (folder.StartsWith(Dir)) Directory.Delete(folder, true); } catch { } }

        // New versions are downloaded while Wisp runs and swapped in at the next start
        public static void SwapUpdates()
        {
            if (Store.Private || !Directory.Exists(Dir)) return;
            foreach (var d in Directory.GetDirectories(Dir, "*.try")) try { Directory.Delete(d, true); } catch { }
            foreach (var d in Directory.GetDirectories(Dir, "*.new"))
                try { var live = d.Substring(0, d.Length - 4); if (!File.Exists(Path.Combine(d, "manifest.json"))) { Directory.Delete(d, true); continue; } if (Directory.Exists(live)) Directory.Delete(live, true); Directory.Move(d, live); } catch { }
        }
        public static async Task CheckUpdates()
        {
            if (Store.Private) return;
            var stamp = Path.Combine(Store.Data, "extensions-checked"); if (File.Exists(stamp) && DateTime.UtcNow - File.GetLastWriteTimeUtc(stamp) < TimeSpan.FromDays(1)) return;
            foreach (var e in Mine.Where(x => x.Folder.StartsWith(Dir)).ToList())
                try
                {
                    var v = Engine.Env.BrowserVersionString.Split(' ')[0];
                    var xml = await web.GetStringAsync($"https://clients2.google.com/service/update2/crx?response=updatecheck&prodversion={v}&acceptformat=crx3&x=id%3D{e.Id}%26v%3D{e.Version}%26uc");
                    if (!xml.Contains("status=\"ok\"") || !xml.Contains("codebase=")) continue;
                    var crx = await Download(e.Id); await Task.Run(() => Unpack(crx, e.Id, Path.Combine(Dir, e.Id + ".new")));
                }
                catch (Exception x) { App.Log(x); }
            try { File.WriteAllText(stamp, ""); } catch { }
        }

        // uBlock takes orders from its own pages, so a hidden one passes Wisp's settings on
        static readonly System.Threading.SemaphoreSlim turn = new System.Threading.SemaphoreSlim(1);
        public static async Task<string> Tell(params string[] messages)
        {
            var b = Blocker; if (b == null || !b.Enabled) return null;
            await turn.WaitAsync();
            var view = new WebView2 { Visibility = System.Windows.Visibility.Hidden, Width = 10, Height = 10, HorizontalAlignment = System.Windows.HorizontalAlignment.Left, VerticalAlignment = System.Windows.VerticalAlignment.Top };
            try
            {
                MainWindow.Me.Views.Children.Add(view);
                await view.EnsureCoreWebView2Async(Engine.Env);
                var done = new TaskCompletionSource<bool>(); view.CoreWebView2.NavigationCompleted += (s, e) => done.TrySetResult(e.IsSuccess);
                view.CoreWebView2.Navigate($"chrome-extension://{b.Id}/dashboard.html");
                await Task.WhenAny(done.Task, Task.Delay(10000));
                string last = null;
                foreach (var m in messages)
                {
                    var call = view.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", Store.Json.Serialize(new { expression = m, awaitPromise = true, returnByValue = true }));
                    if (await Task.WhenAny(call, Task.Delay(20000)) != call) return null;
                    last = await call;
                }
                return last;
            }
            catch (Exception e) { App.Log(e); return null; }
            finally { MainWindow.Me.Views.Children.Remove(view); view.Dispose(); turn.Release(); }
        }

        public static int Level => Store.Str("strength") == "Basic" ? 1 : Store.Str("strength") == "Complete" ? 3 : 2;
        static string Msg(object o) => "chrome.runtime.sendMessage(" + Store.Json.Serialize(o) + ")";

        public static async Task ApplyBlocker(bool force = false)
        {
            if (Blocker == null) return;
            if (Blocker.Enabled != Store.On("block")) await Enable(Blocker, Store.On("block"));
            if (!Store.On("block")) return;
            // Only wake uBlock's page when something is different from last time
            var want = Blocker.Id + "|" + Level + "|" + Store.On("cookies") + "|" + string.Join(",", Store.Allowed); var file = Path.Combine(Store.Data, "ublock-set");
            if (!force && File.Exists(file) && File.ReadAllText(file) == want) return;
            var none = new List<string>(Store.Allowed);
            var steps = new List<string> { Msg(new { what = "setAutoReload", state = false }), Msg(new { what = "setDefaultFilteringMode", level = Level }),
                "(async()=>{const d=await chrome.runtime.sendMessage({what:'getOptionsPageData'});const s=new Set(d.enabledRulesets);" + (Store.On("cookies") ? "s.add" : "s.delete") + "('annoyances-cookies');await chrome.runtime.sendMessage({what:'applyRulesets',enabledRulesets:[...s]});"
                + "const m=await chrome.runtime.sendMessage({what:'getFilteringModeDetails'});const want=" + Store.Json.Serialize(none) + ";for(const h of m.none||[])if(h!=='all-urls'&&!want.includes(h))await chrome.runtime.sendMessage({what:'setFilteringMode',hostname:h,level:" + Level + "});"
                + "for(const h of want)await chrome.runtime.sendMessage({what:'setFilteringMode',hostname:h,level:0});return 'ok'})()" };
            var r = await Tell(steps.ToArray());
            if (r != null && r.Contains("\"ok\"")) try { File.WriteAllText(file, want); } catch { }
        }
    }
}
