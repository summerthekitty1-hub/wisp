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
            if (Store.On("lean")) flags.Add("--enable-low-end-device-mode");
#if SELFTEST
            if (Environment.GetEnvironmentVariable("WISP_FLAGS") is string more) { flags.Clear(); flags.Add(more); }
#endif
            var scheme = new CoreWebView2CustomSchemeRegistration("diglett") { TreatAsSecure = true, HasAuthorityComponent = true };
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

        // Paused tabs don't touch their memory, so Windows can compress it. Pages that share a process with a tab in use are left alone.
        static int rounds; static HashSet<uint> last = new HashSet<uint>();
        public static async Task Pack()
        {
            try
            {
                var tabs = MainWindow.Me.Tabs; var asleep = new HashSet<uint>(tabs.Where(t => t.Core?.IsSuspended == true).Select(t => t.Core.FrameId)); if (asleep.Count == 0) { last.Clear(); return; }
                // A page takes a while to settle after it is paused, so go over it a few times
                rounds = last.SetEquals(asleep) ? rounds + 1 : 0; last = asleep; if (rounds > 3) return;
                var list = await Env.GetProcessExtendedInfosAsync(); var still = new HashSet<uint>(MainWindow.Me.Tabs.Where(t => t.Core?.IsSuspended == true).Select(t => t.Core.FrameId));
                foreach (var p in list)
                {
                    if (p.ProcessInfo.Kind != CoreWebView2ProcessKind.Renderer || p.AssociatedFrameInfos.Count == 0) continue;
                    if (!p.AssociatedFrameInfos.All(f => { while (f.ParentFrameInfo != null) f = f.ParentFrameInfo; return still.Contains(f.FrameId); })) continue;
                    Native.Pack(p.ProcessInfo.ProcessId);
                }
            }
            catch (Exception e) { App.Log(e); }
        }

        // Hands memory nobody is using back to Windows without pausing anything: once for each tab after it goes to the background, and once for
        // everything after another program has been in front for a while. Whatever is needed again comes back by itself.
        public static bool Rested; static DateTime rested;
        public static async Task Rest(double away)
        {
            try
            {
                var win = MainWindow.Me; var all = away > 4 && (!Rested || (DateTime.UtcNow - rested).TotalSeconds > 30 && Memory() > Goal) && win.Current?.Lively != true; if (Env == null || Live() == null) { if (all) { Rested = true; Native.Pack(Process.GetCurrentProcess().Id); } return; }
                bool Quiet(Tab t) => t.Core != null && !t.Loading && !t.InUse && (t != win.Current ? (DateTime.UtcNow - t.Left).TotalSeconds > 8 : all);
                var fresh = win.Tabs.Where(t => Quiet(t) && !t.Settled).ToList(); if (fresh.Count == 0 && !all) return;
                var quiet = new HashSet<uint>(win.Tabs.Where(Quiet).Select(t => t.Core.FrameId)); var some = new HashSet<uint>(fresh.Select(t => t.Core.FrameId)); foreach (var t in fresh) if (t != win.Current) t.Settled = true;
                var list = await Env.GetProcessExtendedInfosAsync(); if (all) { if (win.IsActive) return; Rested = true; rested = DateTime.UtcNow; }
                foreach (var p in list)
                {
                    var tops = p.AssociatedFrameInfos.Select(f => { while (f.ParentFrameInfo != null) f = f.ParentFrameInfo; return f.FrameId; }).ToList();
                    if (p.ProcessInfo.Kind == CoreWebView2ProcessKind.Renderer ? tops.All(quiet.Contains) && (all || tops.Any(some.Contains)) : all && !win.Tabs.Any(t => t.Lively)) Native.Pack(p.ProcessInfo.ProcessId);
                }
                if (all && !win.Tabs.Any(t => t.Lively)) Native.Pack(Process.GetCurrentProcess().Id);
            }
            catch (Exception e) { App.Log(e); }
        }

        // The same while Diglett is in front, in the pauses when nobody touches the mouse or keyboard. A playing video and its sound are left alone.
        static DateTime calmed; const long Goal = 85L << 20; public static int Calms; public static bool Own = true;
        public static async Task Calm()
        {
            try
            {
                var win = MainWindow.Me; var now = win.Current; if (!win.IsActive || Native.IdleSeconds() < 2 || (DateTime.UtcNow - calmed).TotalSeconds < (now != null && now.Opened != DateTime.MaxValue && now.Opened > calmed ? 4 : 30) || now != null && (now.Loading || now.View != null && !now.Fresh && now.Opened != DateTime.MaxValue && (DateTime.UtcNow - now.Opened).TotalSeconds < 3) || Memory() < Goal) return;
                calmed = DateTime.UtcNow; Calms++; if (Env == null || Live() == null) { Native.Pack(Process.GetCurrentProcess().Id); return; }
                if (now != null) await now.Watch(); var playing = win.Tabs.Any(t => t.Lively); var list = await Env.GetProcessExtendedInfosAsync(); if (Native.IdleSeconds() < 1) return;
                foreach (var p in list)
                {
                    var k = p.ProcessInfo.Kind; if (playing && k != CoreWebView2ProcessKind.Browser && k != CoreWebView2ProcessKind.Renderer) continue;
                    if (playing && k == CoreWebView2ProcessKind.Renderer) { var tops = new HashSet<uint>(p.AssociatedFrameInfos.Select(f => { while (f.ParentFrameInfo != null) f = f.ParentFrameInfo; return f.FrameId; })); if (win.Tabs.Any(t => t.Core != null && (t == now || t.InUse) && tops.Contains(t.Core.FrameId))) continue; }
                    Native.Pack(p.ProcessInfo.ProcessId);
                }
                if (Own) Native.Pack(Process.GetCurrentProcess().Id);
            }
            catch (Exception e) { App.Log(e); }
        }

        // An engine that has just started for an empty tab holds on to a lot it only needed for starting
        public static bool Quick = true;
        public static async void Settle(Tab t)
        {
            foreach (var wait in new[] { 700, 2500, 5000 })
            {
                await Task.Delay(wait); if (!Quick || t.Core == null || !t.Fresh || t.Guessing || MainWindow.Me.Tabs.Any(x => x.Lively || x.Loading && x != t)) return;
                try { if (Memory() < Goal) continue; foreach (var p in Env.GetProcessInfos()) Native.Pack(p.ProcessId); Native.Pack(Process.GetCurrentProcess().Id); } catch (Exception e) { App.Log(e); }
            }
        }

        // Memory used by Diglett and all of its web processes, counted the way Task Manager does
        public static long Memory()
        {
            long sum = 0;
            try
            {
                sum = Native.InRam(Process.GetCurrentProcess().Id);
                if (Live() != null) foreach (var p in Env.GetProcessInfos()) sum += Native.InRam(p.ProcessId);
            }
            catch { }
            return sum;
        }
    }

    class Ext
    {
        public bool Click;
        public string Id, Name, About = "", Version = "", Folder, Popup, Options, Icon;
        public bool Enabled, Pinned;
    }

    // Extensions added by the user
    static class Extensions
    {
        class Saved { public string folder { get; set; } public bool pinned { get; set; } public bool off { get; set; } }
        static Dictionary<string, Saved> saved = new Dictionary<string, Saved>();
        public static List<Ext> All = new List<Ext>();
        public static event Action Changed;
        static string Dir => Path.Combine(Store.Main, "Extensions");
        static readonly HttpClient web = new HttpClient { Timeout = TimeSpan.FromSeconds(90) };

        // The buttons can show before the web engine is running
        public static void Preload()
        {
            saved = Store.Read<Dictionary<string, Saved>>("extensions.json") ?? saved;
            foreach (var s in saved) if (Directory.Exists(s.Value.folder)) try { All.Add(Describe(s.Key, "Extension", !s.Value.off, s.Value)); } catch (Exception e) { App.Log(e); }
        }

        public static async Task Start()
        {
            // Early versions of Diglett came with uBlock built in. Take that copy out.
            foreach (var old in saved.Where(s => s.Value.folder.EndsWith("\\ublock")).Select(s => s.Key).ToList()) { try { await (await Real(old)).RemoveAsync(); } catch { } saved.Remove(old); Save(); }
            await Refresh();
        }

        static async Task<CoreWebView2BrowserExtension> Real(string id) => (await Engine.Profile.GetBrowserExtensionsAsync()).First(e => e.Id == id);
        static void Save() => Store.Write("extensions.json", saved);

        public static async Task Refresh()
        {
            var list = new List<Ext>();
            foreach (var c in await Engine.Profile.GetBrowserExtensionsAsync())
                if (saved.TryGetValue(c.Id, out var s) && Directory.Exists(s.folder))
                    try { { s.off = !c.IsEnabled; list.Add(Describe(c.Id, c.Name, c.IsEnabled, s)); } } catch (Exception e) { App.Log(e); }
            All = list; Changed?.Invoke();
        }

        static Ext Describe(string id, string name, bool on, Saved s)
        {
            var m = Manifest(s.folder);
            var x = new Ext { Enabled = on, Id = id, Folder = s.folder, Pinned = s.pinned, Name = Words(s.folder, m, Str(m, "name")) ?? name, About = Words(s.folder, m, Str(m, "description")) ?? "", Version = Str(m, "version") };
            var act = Map(m, "action") ?? Map(m, "browser_action") ?? Map(m, "page_action");
            x.Popup = act == null ? null : Str(act, "default_popup");
            x.Click = act != null && x.Popup == null && File.Exists(Path.Combine(s.folder, "wisp-click.html"));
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
            if (key == null) throw new Exception("The extension file doesn't match the one you picked, so Diglett didn't add it.");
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
if(!self.document){const R=chrome.runtime,make=T.create&&T.create.bind(T),opt=R.openOptionsPage&&R.openOptionsPage.bind(R),full=u=>new URL(u||'about:blank',location.origin+'/').href;const ask=(u,old)=>R.sendMessage({__open:full(u)}).then(r=>{if(r!==1)throw 0;return{id:-1,url:u}}).catch(()=>old());
if(make)T.create=(o,cb)=>{const p=ask(o&&o.url,()=>make(o||{}));if(typeof cb!=='function')return p;p.then(cb)};
if(opt)R.openOptionsPage=cb=>{const m=R.getManifest(),p=ask((m.options_ui&&m.options_ui.page)||m.options_page,()=>opt());if(typeof cb!=='function')return p;p.then(()=>cb())}}
if(!self.document&&chrome.action&&chrome.action.onClicked){const E=chrome.action.onClicked,add=E.addListener.bind(E),all=[];E.addListener=f=>{all.push(f);add(f)};chrome.runtime.onMessage.addListener((m,s)=>{if(m&&m.__click&&s.id===chrome.runtime.id)find({active:true,currentWindow:true}).then(t=>all.forEach(f=>f(t[0]||{id:-1})))})}
T.query=(o,cb)=>{const p=find(o);if(typeof cb!=='function')return p;p.then(cb)};
if(self.document){T.create=(o,cb)=>{open(new URL((o&&o.url)||'about:blank',location.href).href);const p=Promise.resolve({id:-1,url:o&&o.url});if(typeof cb!=='function')return p;p.then(cb)}}})();";
        static void Adapt(string dir, Dictionary<string, object> m)
        {
            var back = Map(m, "background"); var worker = back == null ? null : Str(back, "service_worker"); if (worker == null) return;
            var name = worker.TrimStart('/'); var file = Path.GetFullPath(Path.Combine(dir, name.Replace('/', '\\'))); if (!file.StartsWith(Path.GetFullPath(dir)) || !File.Exists(file)) return;
            var own = Path.GetFileName(name); var at = Path.GetDirectoryName(file); var folder = name.Substring(0, name.Length - own.Length);
            File.WriteAllText(Path.Combine(at, "wisp-helper.js"), Helper
#if SELFTEST
                + "(()=>{const E=[],put=()=>{try{chrome.storage.local.set({__err:E})}catch{}};self.addEventListener('error',e=>{E.push('ERR '+e.message+' '+(e.filename||'').split('/').pop()+':'+e.lineno);put()});self.addEventListener('unhandledrejection',e=>{E.push('REJ '+((e.reason&&(e.reason.stack||e.reason.message))||e.reason));put()});E.push('started');put()})();"
#endif
                );
            var load = Str(back, "type") == "module" ? "import './wisp-helper.js';\nimport " + Store.Json.Serialize("./" + own) + ";\n" : "importScripts('/" + folder + "wisp-helper.js', " + Store.Json.Serialize("/" + name) + ");\n";
            if (Map(m, "action") != null) { File.WriteAllText(Path.Combine(dir, "wisp-click.html"), "<!doctype html><script src=\"wisp-click.js\"></script>"); File.WriteAllText(Path.Combine(dir, "wisp-click.js"), "chrome.runtime.onMessage.addListener((m,s,r)=>{if(m&&m.__open){open(m.__open);r(1)}});chrome.runtime.sendMessage({__click:1}).catch(()=>{});"); }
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
        public static async Task Enable(Ext e, bool on) { await (await Real(e.Id)).EnableAsync(on); await Refresh(); Save(); }
        public static void Pin(Ext e, bool on) { e.Pinned = saved[e.Id].pinned = on; Save(); Changed?.Invoke(); }
        public static void Drop(string folder) { try { if (folder.StartsWith(Dir)) Directory.Delete(folder, true); } catch { } }

        // New versions are downloaded while Diglett runs and swapped in at the next start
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
            foreach (var e in All.Where(x => x.Folder.StartsWith(Dir)).ToList())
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
    }
}
