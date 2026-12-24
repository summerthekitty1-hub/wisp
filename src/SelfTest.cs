#if SELFTEST
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;

namespace Wisp
{
    // Drives the real window on a build machine. Never part of the version people install.
    partial class MainWindow
    {
        string dir; int shot;
        void Say(string s) { File.AppendAllText(Path.Combine(dir, "log.txt"), DateTime.Now.ToString("HH:mm:ss ") + s + "\r\n"); }
        async Task Snap(string name, int wait = 900)
        {
            await Task.Delay(wait); var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds;
            using (var b = new System.Drawing.Bitmap(s.Width, s.Height)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.Location, System.Drawing.Point.Empty, s.Size); b.Save(Path.Combine(dir, $"{++shot:00}-{name}.png"), ImageFormat.Png); }
        }
        async Task Until(string what, Func<bool> f, int seconds = 30) { var w = Stopwatch.StartNew(); while (!f() && w.Elapsed.TotalSeconds < seconds) await Task.Delay(100); Say((f() ? "ok   " : "FAIL ") + what + " " + w.ElapsedMilliseconds + "ms"); }
        async Task<string> Js(string code) => Current?.Core == null ? "no page" : await Current.Core.ExecuteScriptAsync(code);
        async Task Load(string url) { await Current.Ready(); var went = false; EventHandler<Microsoft.Web.WebView2.Core.CoreWebView2NavigationCompletedEventArgs> f = (s, e) => went = true; Current.Core.NavigationCompleted += f; Navigate(url); await Until("load " + url, () => went, 40); Current.Core.NavigationCompleted -= f; await Task.Delay(1500); }
        async Task Try(string what, Func<Task> f) { try { await f(); } catch (Exception e) { Say("FAIL " + what + ": " + e); } }

        async Task Check(string to)
        {
            dir = to; Directory.CreateDirectory(dir); Left = Top = 0; Width = 1000; Height = 720; Topmost = false; Activate();
            await Until("engine", () => Engine.Started && Engine.Profile != null); await Until("ublock", () => Extensions.Blocker != null);
            Say("webview " + Engine.Env.BrowserVersionString); foreach (var e in Extensions.All) Say("ext " + e.Id + " " + e.Name + " " + e.Version + " on=" + e.Enabled);
            await Until("ublock settings sent", () => File.Exists(Path.Combine(Store.Data, "ublock-set")), 60);
            Say("ublock state " + await Extensions.Tell("(async()=>{const d=await chrome.runtime.sendMessage({what:'getOptionsPageData'});return JSON.stringify([d.defaultFilteringMode,d.enabledRulesets,d.hasOmnipotence])})()"));
            Store.Set("theme", "Light"); await Snap("start");
            address.Focus(); await Task.Delay(300); address.Text = "wisp test"; typing = true; Suggest(); await Snap("typing"); HideTips();
            await Try("web", async () =>
            {
                await Load("https://example.com/"); await Snap("example"); Say("history " + Store.History.Count + " title " + Current.Title);
                await Load("https://en.wikipedia.org/wiki/Max_Verstappen"); Star(); await Snap("wikipedia");
                await Snap("wiki"); await Load("https://example.com/"); Say("ad script: " + await Probe()); Store.Allow(Current.Host, true); await Extensions.ApplyBlocker(); Current.Core.Reload(); await Task.Delay(4000); Say("on " + Current.Host + ", allowed here: " + await Probe()); Store.Allow(Current.Host, false); await Extensions.ApplyBlocker();
            });
            ShieldCard(); await Snap("shield"); CloseCards(); await Task.Delay(400); shutFor = null; MenuCard(); await Snap("menu"); CloseCards();
            await Try("adtest", async () => { Open("https://www.speedtest.net/", true, null); await Task.Delay(9000); await Snap("ads-site"); });
            await Try("settings", async () => { OpenOwn("settings"); await Task.Delay(2000); await Snap("settings"); Store.Set("theme", "Dark"); await Snap("settings-dark"); Store.Set("layout", "One bar"); await Snap("onebar"); Store.Set("layout", "Side"); Store.Set("marks", true); await Snap("side"); Store.Set("layout", "Two rows"); });
            await Try("history", async () => { OpenOwn("history"); await Snap("history", 2000); });
            await Try("store", async () =>
            {
                Open("https://chromewebstore.google.com/detail/dark-reader/eimadpbcbfnmbkopoojfekhnkhdbieeh", true, null); await Task.Delay(7000); await Snap("store"); Say("add button " + addExt.Visibility);
                foreach (var id in new[] { "eimadpbcbfnmbkopoojfekhnkhdbieeh", "mnjggcdmjocbbbhaepdhchncahnbgone" })
                {
                    var g = await Extensions.Fetch(id); Say(g.Item2 + " | " + g.Item3); var x = await Extensions.Add(g.Item1, id); Say("added " + x.Name + " id same=" + (x.Id == id) + " popup=" + x.Popup + " options=" + x.Options + " icon=" + x.Icon);
                }
                var mine = Path.Combine(dir, "ext"); Directory.CreateDirectory(mine);
                File.WriteAllText(Path.Combine(mine, "manifest.json"), "{\"manifest_version\":3,\"name\":\"Probe\",\"version\":\"1\",\"permissions\":[\"tabs\",\"storage\",\"contextMenus\",\"scripting\"],\"host_permissions\":[\"<all_urls>\"],\"action\":{\"default_popup\":\"p.html\"},\"background\":{\"service_worker\":\"b.js\"},\"content_scripts\":[{\"matches\":[\"<all_urls>\"],\"js\":[\"c.js\"]}]}");
                File.WriteAllText(Path.Combine(mine, "p.html"), "<body style='width:300px;height:150px'>Probe</body>"); File.WriteAllText(Path.Combine(mine, "b.js"), "chrome.runtime.onMessage.addListener((m,s,r)=>{r('hi '+(s.tab&&s.tab.id));});"); File.WriteAllText(Path.Combine(mine, "c.js"), "document.documentElement.dataset.probe='yes';chrome.runtime.sendMessage('x').then(r=>document.documentElement.dataset.bg=r);");
                var pr = await Extensions.Add(mine, null); await Load("https://example.com/"); Say("content script " + await Js("[document.documentElement.dataset.probe,document.documentElement.dataset.bg].join()"));
                Say("tabs api " + await In(pr, "(async()=>{const a=await chrome.tabs.query({active:true,currentWindow:true}),b=await chrome.tabs.query({});return JSON.stringify([a.map(t=>[t.id,t.url,t.windowId]),b.map(t=>[t.id,t.active,t.url,t.windowId])])})()"));
                var before = Tabs.Count; Say("tabs.create " + await In(pr, "chrome.tabs.create({url:'https://example.org/?made'}).then(t=>JSON.stringify(t),e=>'ERR '+e)")); await Task.Delay(2000); Say("tabs after create " + before + " to " + Tabs.Count); await Snap("tabscreate");
                await Extensions.Remove(pr); await Load("https://en.wikipedia.org/wiki/Zandvoort"); await Task.Delay(4000); Say("dark reader styles on page: " + await Js("document.querySelectorAll('style.darkreader').length")); await Snap("darkreader");
                Open("https://example.org/?close", true, null); await Task.Delay(2500); Close(Current);
                foreach (var x in Extensions.Mine.ToList()) { var p = new ExtPopup(this, x, puzzle); p.Show(); await Task.Delay(3500); Say("popup " + x.Name + " " + p.Width + "x" + p.Height + " sees " + await p.Ask("chrome.tabs.query({active:true,currentWindow:true}).then(a=>JSON.stringify(a.map(t=>t.url)))")); await Snap("popup"); p.Close(); }
                Activate(); shutFor = null; ExtensionsCard(); await Snap("extcard"); CloseCards(); OpenOwn("extensions"); await Snap("extensions", 2000);
                foreach (var x in Extensions.Mine.ToList()) await Extensions.Enable(x, false);
            });
            await Try("keys", async () =>
            {
                var n = Tabs.Count; Activate(); Current.View.Focus(); await Task.Delay(500); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^t")); await Task.Delay(1500); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "ctrl+t from a page, tabs " + n + " to " + Tabs.Count);
                Say("focus after ctrl+t " + Keyboard.FocusedElement + " active=" + IsActive); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("example.org")); await Task.Delay(600); await Snap("keys"); Say("text " + address.Text); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("{ENTER}")); await Task.Delay(4000); Say("typed address went to " + Current.Url + " focus=" + Keyboard.FocusedElement + " text=" + address.Text); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^w")); await Task.Delay(800); Say((Tabs.Count == n ? "ok   " : "FAIL ") + "ctrl+w, tabs " + Tabs.Count);
                await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^+t")); await Task.Delay(1500); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "ctrl+shift+t " + Current.Url);
            });
            await Try("newwindow", async () => { await Load("https://example.com/"); var n = Tabs.Count; await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"window.open('https://example.org/')\",\"userGesture\":true}"); await Task.Delay(3000); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "new window opens as a tab: " + Current.Url + " " + Current.Title); });
            await Try("wisp blocked", async () => { await Load("https://example.com/"); await Js("location.href='wisp://settings/'"); await Task.Delay(1000); Say((Current.Url.StartsWith("https") ? "ok   " : "FAIL ") + "website can't open settings: " + Current.Url + " fetch: " + (await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"fetch('wisp://settings/').then(r=>r.text()).then(t=>'READ '+t.length,e=>'blocked '+e)\",\"awaitPromise\":true}"))); });
            await Try("download", async () => { await Js("(()=>{const a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['hi']));a.download='wisp-test.txt';document.body.append(a);a.click()})()"); await Task.Delay(2500); Say("downloads " + string.Join(",", Downloads.List.Select(d => d.State + " " + d.Path))); await Snap("download"); });
            await Try("memory", async () =>
            {
                Say("tabs " + Tabs.Count + " memory MB " + Engine.Memory() / 1048576); foreach (var t in Tabs.ToList()) if (t != Current) await t.Sleep(false); await Task.Delay(6000); Say("asleep " + Tabs.Count(t => t.Asleep) + " memory MB " + Engine.Memory() / 1048576);
                foreach (var t in Tabs.ToList()) if (t != Current) { t.Asleep = false; await t.Sleep(true); } await Task.Delay(6000); Say("unloaded " + Tabs.Count(t => t.View == null) + " memory MB " + Engine.Memory() / 1048576); await Snap("asleep");
                var z = Tabs.First(t => t.View == null && t.Url.Contains("wikipedia")); Show(z); await Task.Delay(5000); Say("woke " + z.Url + " view=" + (z.View != null) + " title=" + z.Title); await Snap("woke");
            });
            await Try("fullscreen", async () => { FullScreen(true); await Snap("full"); FullScreen(false); WindowState = WindowState.Maximized; await Snap("max"); Say("overhang " + root.Margin + " view " + Current.View.PointToScreen(new Point()) + " to " + Current.View.PointToScreen(new Point(Current.View.ActualWidth, Current.View.ActualHeight))); WindowState = WindowState.Normal; await Snap("normal"); });
            await Try("private", async () => { NewPrivate(); await Task.Delay(9000); await Snap("private"); foreach (var p in Process.GetProcessesByName("Wisp")) if (p.Id != Process.GetCurrentProcess().Id) p.CloseMainWindow(); await Task.Delay(6000); var tmp = Path.Combine(Path.GetTempPath(), "WispPrivate"); Say("private leftovers " + (Directory.Exists(tmp) ? Directory.GetDirectories(tmp).Length : 0)); });
            var err = Path.Combine(Store.Data, "errors.txt"); if (File.Exists(err)) File.Copy(err, Path.Combine(dir, "errors.txt"), true);
            Say("done"); Store.Set("warn", false); Close();
        }
        async Task<string> In(Ext x, string code)
        {
            var v = new Microsoft.Web.WebView2.Wpf.WebView2 { Width = 10, Height = 10, Visibility = Visibility.Hidden }; Views.Children.Add(v); await v.EnsureCoreWebView2Async(Engine.Env); v.CoreWebView2.Navigate("chrome-extension://" + x.Id + "/" + x.Popup); await Task.Delay(1500);
            var call = v.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", Store.Json.Serialize(new { expression = code, awaitPromise = true, returnByValue = true })); var r = await Task.WhenAny(call, Task.Delay(8000)) == call ? await call : "no answer"; Views.Children.Remove(v); v.Dispose(); return r;
        }
        Task<string> Probe() => Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"Promise.all(['https://ad.doubleclick.net/x.js','https://cdn.taboola.com/libtrc/a/loader.js','https://static.criteo.net/js/ld/ld.js','https://www.google.com/favicon.ico'].map(u=>fetch(u,{mode:'no-cors'}).then(r=>'loaded',e=>'blocked'))).then(a=>a.join())\",\"awaitPromise\":true}");
    }
}
#endif
