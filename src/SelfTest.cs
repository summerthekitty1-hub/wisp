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
        async Task Load(string url) { Navigate(url); await Task.Delay(500); await Until("load " + url, () => Current.Core != null && !Current.Loading && Current.Url.StartsWith(url.Substring(0, Math.Min(12, url.Length))), 40); await Task.Delay(1500); }
        async Task Try(string what, Func<Task> f) { try { await f(); } catch (Exception e) { Say("FAIL " + what + ": " + e); } }

        async Task Check(string to)
        {
            dir = to; Directory.CreateDirectory(dir); Left = Top = 0; Width = 1000; Height = 720; Topmost = false; Activate();
            await Until("engine", () => Engine.Profile != null); await Until("ublock", () => Extensions.Blocker != null);
            Say("webview " + Engine.Env.BrowserVersionString); foreach (var e in Extensions.All) Say("ext " + e.Id + " " + e.Name + " " + e.Version + " on=" + e.Enabled);
            await Until("ublock settings sent", () => File.Exists(Path.Combine(Store.Data, "ublock-set")), 60);
            Say("ublock state " + await Extensions.Tell("(async()=>{const d=await chrome.runtime.sendMessage({what:'getOptionsPageData'});return JSON.stringify([d.defaultFilteringMode,d.enabledRulesets,d.hasOmnipotence])})()"));
            Store.Set("theme", "Light"); await Snap("start");
            address.Focus(); await Task.Delay(300); address.Text = "wisp test"; typing = true; Suggest(); await Snap("typing"); HideTips();
            await Try("web", async () =>
            {
                await Load("https://example.com/"); await Snap("example"); Say("history " + Store.History.Count + " title " + Current.Title);
                await Load("https://en.wikipedia.org/wiki/Max_Verstappen"); Star(); await Snap("wikipedia");
                Say("ad script: " + await Probe()); Store.Allow(Current.Host, true); await Extensions.ApplyBlocker(); Current.Core.Reload(); await Task.Delay(4000); Say("ad script when allowed here: " + await Probe()); Store.Allow(Current.Host, false); await Extensions.ApplyBlocker();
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
                await Task.Delay(4000); await Load("https://example.com/"); await Task.Delay(1500); Say("dark reader styles on page: " + await Js("document.querySelectorAll('style.darkreader').length")); await Snap("darkreader");
                foreach (var x in Extensions.Mine.ToList()) { var p = new ExtPopup(this, x, puzzle); p.Show(); await Task.Delay(3500); Say("popup " + x.Name + " " + p.Width + "x" + p.Height); await Snap("popup"); p.Close(); }
                Activate(); shutFor = null; ExtensionsCard(); await Snap("extcard"); CloseCards(); OpenOwn("extensions"); await Snap("extensions", 2000);
                foreach (var x in Extensions.Mine.ToList()) await Extensions.Enable(x, false);
            });
            await Try("keys", async () =>
            {
                var n = Tabs.Count; Activate(); Current.View.Focus(); await Task.Delay(500); System.Windows.Forms.SendKeys.SendWait("^t"); await Task.Delay(1500); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "ctrl+t from a page, tabs " + n + " to " + Tabs.Count);
                System.Windows.Forms.SendKeys.SendWait("example.org{ENTER}"); await Task.Delay(4000); Say("typed address went to " + Current.Url); System.Windows.Forms.SendKeys.SendWait("^w"); await Task.Delay(800); Say((Tabs.Count == n ? "ok   " : "FAIL ") + "ctrl+w, tabs " + Tabs.Count);
                System.Windows.Forms.SendKeys.SendWait("^+t"); await Task.Delay(1500); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "ctrl+shift+t " + Current.Url);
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
            await Try("fullscreen", async () => { FullScreen(true); await Snap("full"); FullScreen(false); WindowState = WindowState.Maximized; await Snap("max"); WindowState = WindowState.Normal; await Snap("normal"); });
            await Try("private", async () => { NewPrivate(); await Task.Delay(9000); await Snap("private"); foreach (var p in Process.GetProcessesByName("Wisp")) if (p.Id != Process.GetCurrentProcess().Id) p.CloseMainWindow(); await Task.Delay(6000); var tmp = Path.Combine(Path.GetTempPath(), "WispPrivate"); Say("private leftovers " + (Directory.Exists(tmp) ? Directory.GetDirectories(tmp).Length : 0)); });
            var err = Path.Combine(Store.Data, "errors.txt"); if (File.Exists(err)) File.Copy(err, Path.Combine(dir, "errors.txt"), true);
            Say("done"); Store.Set("warn", false); Close();
        }
        Task<string> Probe() => Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"fetch('https://pagead2.googlesyndication.com/pagead/js/adsbygoogle.js',{mode:'no-cors'}).then(r=>'loaded',e=>'blocked')\",\"awaitPromise\":true}");
    }
}
#endif
