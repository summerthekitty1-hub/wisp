#if SELFTEST
using System;
using System.Windows.Media;
using System.Windows.Threading;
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
        string dir; int shot; [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n); static void ClassOf(IntPtr h, System.Text.StringBuilder s, int n) => GetClassName(h, s, n);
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
            await engine; Say("webview " + Engine.Env.BrowserVersionString);
            Store.Set("theme", "Light"); await Snap("start");
            Store.Set("theme", "Dark"); foreach (var u in new[] { "https://www.youtube.com/", "https://discord.com/", "https://github.com/", "https://www.twitch.tv/" }) { Store.ToggleMark(new Uri(u).Host, u); if (Store.Shortcuts.All(x => x.url != u)) Store.Shortcuts.Add(new Store.Shortcut { title = new Uri(u).Host.Replace("www.", "").Split('.')[0], url = u }); }
            WindowState = WindowState.Maximized; startPage.Fill(); await Snap("home", 6000); { var w = System.Diagnostics.Stopwatch.StartNew(); MenuCard(); await Dispatcher.InvokeAsync(() => { }, DispatcherPriority.Loaded); Say("menu opens in " + w.ElapsedMilliseconds + "ms"); } await Snap("mainmenu"); CloseCards(); startPage.Customize(); await Snap("customize"); CloseCards(); shutFor = null; ChipCard(); await Snap("engines"); CloseCards(); shutFor = null; TabsCard(); await Snap("tabslist"); CloseCards(); shutFor = null;
            { var ft = new[] { "Search with Google or enter address:221", "New Private Window:110", "Convert WEBP PNG:103", "Bookmarks:59" }.Select(x => { var a = x.Split(':'); return a[0] + " want " + a[1] + " " + string.Join(" ", new[] { 12, 12.5, 13, 13.5, 14, 15 }.Select(z => z + "=" + new FormattedText(a[0], System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), z, Brushes.Black, 1).Width.ToString("0"))); }); foreach (var l in ft) Say("text " + l); }
            Say("places " + string.Join(" ", new FrameworkElement[] { back, reload, addressBox, menu, shut, topRow, toolRow, markRow, plus }.Select(e => { var p = e.TranslatePoint(new Point(), root); return p.X.ToString("0") + "," + p.Y.ToString("0") + " " + e.ActualWidth.ToString("0") + "x" + e.ActualHeight.ToString("0"); }))); foreach (var u in new[] { "https://www.youtube.com/", "https://discord.com/", "https://github.com/", "https://www.twitch.tv/" }) Store.RemoveMark(u); WindowState = WindowState.Normal; Store.Set("theme", "Light"); await Task.Delay(300);
            address.Focus(); await Task.Delay(300); address.Text = "wisp test"; typing = true; Suggest(); await Snap("typing"); HideTips();
            await Try("suggestions", async () =>
            {
                var kept = Store.History.ToList(); Store.History.Clear(); void Went(string n, string u, int times) { for (var i = 0; i < times; i++) Store.Visited(n, u); }
                for (var i = 0; i < 4900; i++) Store.History.Add(new Store.Visit { title = "Some page number " + i + " about cats", url = "https://www.site" + i % 300 + ".com/page/" + i, count = 1, time = 1700000000000 });
                Went("Chess.com - Play Chess Online - Free Games", "https://www.chess.com/", 9); Went("chiharu01 - Chess Profile - Chess.com", "https://www.chess.com/member/chiharu01", 3); Went("Clix - Twitch", "https://www.twitch.tv/clix", 4); Went("cardinals qb - Google Search", "https://www.google.com/search?q=cardinals+qb&sca_esv=1", 1); Went("can you hike mount fuji - Google Search", "https://www.google.com/search?q=can+you+hike+mount+fuji", 1); Went("cQ0OTE3MDg3MDI5NDY3NTYxMA.AbCdEf.x1x2x3x4x5x6x7x8x9", "https://example.com/c", 9);
                address.Focus(); typing = true; was = ""; address.Text = ""; address.Text = "c"; address.CaretIndex = 1; for (var i = 0; i < 2; i++) { Suggest(Store.Known("c")); await Task.Delay(1500); } await Snap("suggest");
                Say((rows[0].go == "https://www.chess.com/" && rows.Any(r => r.title == "cardinals qb" && r.icon == Look.Icons.Clock) && rows.Any(r => r.title == "Clix - Twitch") && !rows.Any(r => r.title.StartsWith("cQ0")) ? "ok   " : "FAIL ") + "suggestions: " + string.Join(" | ", rows.Select(r => r.title + " > " + r.sub)));
                Say("live suggestions " + heard.Count + ", icons " + rows.Count(r => r.pic != null)); var w = System.Diagnostics.Stopwatch.StartNew(); for (var i = 0; i < 10; i++) Past("c", null, new HashSet<string>(), new HashSet<string>(), out _); Say("looking through history " + w.ElapsedMilliseconds / 10.0 + "ms"); w.Restart(); for (var i = 0; i < 10; i++) { Tips(rows, "c"); UpdateLayout(); tips.Child.UpdateLayout(); } Say("drawing the list " + w.ElapsedMilliseconds / 10.0 + "ms");
                typing = false; address.Text = "chess pro"; address.CaretIndex = 9; typing = true; Suggest(); await Task.Delay(1500); await Snap("suggest-words"); var n = Store.History.Count; tipAt = rows.FindIndex(r => r.forget != null); Move(); await Snap("suggest-picked"); HideTips(); Store.History.Clear(); Store.History.AddRange(kept);
            });
            await Try("web", async () =>
            {
                await Load("https://example.com/"); await Snap("example"); Say("history " + Store.History.Count + " title " + Current.Title);
                await Load("https://en.wikipedia.org/wiki/Max_Verstappen"); Star(); await Snap("wikipedia");
                await Snap("wiki"); await Load("https://example.com/"); Say("ads before: " + await Probe());
            });
            MenuCard(); await Snap("menu"); CloseCards();
            await Try("adtest", async () => { Open("https://www.speedtest.net/", true, null); await Task.Delay(9000); await Snap("ads-site"); });
            await Try("settings", async () => { OpenOwn("settings"); await Task.Delay(2000); await Snap("settings"); Store.Set("theme", "Dark"); await Snap("settings-dark"); Store.Set("layout", "One bar"); await Snap("onebar"); Store.Set("layout", "Side"); Store.Set("marks", true); await Snap("side"); Store.Set("layout", "Two rows"); });
            Store.Set("fill", false); await Try("passwords", async () =>
            {
                var csv = Path.Combine(Path.GetTempPath(), "pw.csv"); File.WriteAllText(csv, "\uFEFFname,url,username,password,note\r\nExample,https://www.example.com/login,sam@test.com,\"pa\"\"ss,wörd'</script>\",\"two\r\nlines\"\r\nApp,android://abc@com.app/,x,y,\r\nOther,https://other.test/,bob,otherpw,\r\nExample,https://example.com/,second,pw2,\r\n");
                var n = Passwords.Import(csv, out var skipped); Say((n == 3 && skipped == 1 ? "ok   " : "FAIL ") + "chrome passwords imported " + n + " skipped " + skipped);
                File.WriteAllText(csv, "\"url\",\"username\",\"password\",\"httpRealm\",\"formActionOrigin\",\"guid\",\"timeCreated\"\n\"https://fire.test\",\"fox\",\"fpw\",,\"https://fire.test\",\"{1}\",\"1\"\n"); n = Passwords.Import(csv, out skipped); Say((n == 1 && Passwords.List.Count == 4 ? "ok   " : "FAIL ") + "firefox passwords imported " + n + " total " + Passwords.List.Count);
                var raw = System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(Path.Combine(Store.Main, "logins.dat"))); Say((raw.Contains("otherpw") || raw.Contains("other.test") ? "FAIL " : "ok   ") + "logins file is encrypted; names only in memory " + Passwords.List.All(l => l.secret == null)); File.Delete(csv);
                Open("https://example.com/", true, null); await Task.Delay(3500); await Js("document.body.innerHTML='<form><input type=email name=e><input type=password name=p><input name=code></form>';document.forms[0].addEventListener('input',e=>window.hits=(window.hits||0)+1);1");
                Say((key.Visibility == Visibility.Visible ? "ok   " : "FAIL ") + "key button shows"); LoginCard(); await Snap("login"); CloseCards();
                var id = Passwords.For(Current.Url).First(l => l.user == "sam@test.com").id; var ok = await Passwords.Fill(Current, id); var got = Store.Json.Deserialize<string>(await Js("[document.forms[0].e.value,document.forms[0].p.value,document.forms[0].code.value,window.hits].join('|')"));
                Say((ok && got == "sam@test.com|pa\"ss,wörd'</script>||2" ? "ok   " : "FAIL ") + "login filled in"); var other = Passwords.List.First(l => l.site == "https://other.test").id; Say((!await Passwords.Fill(Current, other) ? "ok   " : "FAIL ") + "another site's login is refused");
                await Load("https://example.org/"); Say((key.Visibility != Visibility.Visible ? "ok   " : "FAIL ") + "no key on other sites"); OpenOwn("passwords"); await Snap("passwords", 1800); Say("page has a secret in it: " + await Js("/pw2|otherpw|fpw/.test(document.documentElement.innerHTML)")); Passwords.Clear(); Close(Current);
            });
            Store.Set("fill", true); await Try("sign-in pages", async () =>
            {
                string Own(string h) => Passwords.Owner(h); Say((Own("login.shop.example.co.uk") == "example.co.uk" && Own("me.github.io") == "me.github.io" && Own("accounts.google.com") == "google.com" && Own("co.uk") == null && Own("a.b.kawasaki.jp") == "a.b.kawasaki.jp" ? "ok   " : "FAIL ") + "who owns an address " + Own("a.b.kawasaki.jp"));
                var csv = Path.Combine(Path.GetTempPath(), "pw.csv"); var sites = new[] { "https://github.com", "https://discord.com", "https://www.reddit.com", "https://www.roblox.com", "https://accounts.google.com", "https://www.twitch.tv", "https://store.steampowered.com", "https://www.epicgames.com", "https://www.instagram.com", "https://www.netflix.com", "https://www.spotify.com", "http://example.com", "https://one.github.io" };
                File.WriteAllText(csv, "\"url\",\"username\",\"password\",\"httpRealm\",\"formActionOrigin\",\"guid\",\"timeCreated\",\"timeLastUsed\",\"timePasswordChanged\"\n" + string.Concat(sites.Select((s, i) => "\"" + s + "\",\"tester@test.invalid\",\"not-a-real-one\",,\"" + s + "\",\"{" + i + "}\",\"1\",\"" + (i + 1) + "\",\"1\"\n"))); Passwords.Import(csv, out _); File.Delete(csv);
                Say((Passwords.For("https://two.github.io/").Count == 0 && Passwords.For("https://example.com/").Count == 1 && Passwords.For("http://github.com/").Count == 0 && Passwords.For("https://notgithub.com/").Count == 0 && Passwords.For("https://gist.github.com/").Count == 1 ? "ok   " : "FAIL ") + "logins stay with their site");
                const string see = "(()=>{const deep=(r,o=[])=>{for(const e of r.querySelectorAll('*')){if(e.tagName==='INPUT')o.push(e);if(e.shadowRoot)deep(e.shadowRoot,o)}return o};const a=deep(document).filter(e=>e.getClientRects().length);return 'boxes '+a.length+', name '+a.some(e=>e.value==='tester@test.invalid')+', password '+a.some(e=>e.value==='not-a-real-one')})()";
                foreach (var u in new[] { "https://github.com/login", "https://discord.com/login", "https://www.reddit.com/login/", "https://www.roblox.com/login", "https://accounts.google.com/", "https://www.twitch.tv/login", "https://store.steampowered.com/login/", "https://www.epicgames.com/id/login", "https://www.instagram.com/accounts/login/", "https://www.netflix.com/login", "https://accounts.spotify.com/en/login" })
                { Open(u, true, null); await Task.Delay(8000); Say("sign-in " + u + " " + await Js(see) + " at " + Current.Url.Split('?')[0]); if (System.Text.RegularExpressions.Regex.IsMatch(u, "discord|reddit|steam|twitch")) { await Snap("filled-" + new Uri(u).Host); Say("  details " + await Js("JSON.stringify({title:document.title,text:document.body.innerText.slice(0,120),mark:!!window[Symbol.for('frostfox')],in:(function d(r){let o=[];for(const e of r.querySelectorAll('*')){if(e.tagName==='INPUT')o.push([e.type,e.name,e.id,e.autocomplete,e.value.length,e.getClientRects().length,getComputedStyle(e).visibility,!!e.form,e.readOnly].join());if(e.shadowRoot)o=o.concat(d(e.shadowRoot))}return o})(document)})")); Say("  watch ready " + !Current.Loading + " logins " + Passwords.For(Current.Core.Source).Count); } Close(Current); }
                await Load("https://example.com/"); await Js("setTimeout(()=>document.body.innerHTML='<form><input name=username><input type=password name=p></form>',1500);1"); await Task.Delay(3000); var late = await Js(see); Say((late.Contains("name true, password true") ? "ok   " : "FAIL ") + "form that shows up later: " + late);
                await Load("https://example.com/?2"); await Js("document.body.innerHTML='<form><input name=username><input type=password autocomplete=new-password><input type=password></form>';1"); await Task.Delay(2000); late = await Js(see); Say((late.Contains("name false, password false") ? "ok   " : "FAIL ") + "sign-up form is left alone: " + late);
                await Load("https://example.com/?3"); await Js("location.href='https://example.com/?4';1"); await Task.Delay(2500); await Js("document.body.innerHTML='<form><input name=username><input type=password></form>';1"); await Task.Delay(1500); late = await Js(see); Say((late.Contains("name true, password true") ? "ok   " : "FAIL ") + "after following a link: " + late);
                Open(Pages.Start, true, null); await Task.Delay(800); Current.Guess("https://github.com/login"); await Task.Delay(5000); var early = Current.Core == null ? "none" : await Js(see); Current.Go("https://github.com/login"); await Task.Delay(2500); late = await Js(see); Say((early.Contains("password false") && late.Contains("name true, password true") ? "ok   " : "FAIL ") + "page that was loaded early: before " + early + " after " + late); Close(Current);
                // A file from before this version
                var old = "[{\"id\":\"a1\",\"site\":\"https://github.com\",\"user\":\"tester@test.invalid\",\"secret\":\"not-a-real-one\"}]"; File.WriteAllBytes(Path.Combine(Store.Main, "logins.dat"), System.Security.Cryptography.ProtectedData.Protect(System.Text.Encoding.UTF8.GetBytes(old), System.Text.Encoding.UTF8.GetBytes("Wisp logins"), System.Security.Cryptography.DataProtectionScope.CurrentUser)); Passwords.Load();
                Open("https://github.com/login", true, null); await Task.Delay(5000); late = await Js(see); Say((late.Contains("name true, password true") ? "ok   " : "FAIL ") + "logins imported by an older version: " + late); Close(Current);
                Passwords.Clear();
            });
            await Try("icons", async () => { foreach (var u in new[] { "https://discord.com/channels/@me", "https://discord.gg/minecraft", "https://www.foxsports.com/soccer/fifa-world-cup", "https://www.fox.com/", "https://www.fifa.com/", "https://www.google.com/", "https://github.com/" }) { var h = new Uri(u).Host; var had = Pages.Doubtful(h); var ok = await StartPage.FetchOne(h, u); Say("icon " + h + " needed " + had + " got " + ok + " shows " + (StartPage.Fetched(h) != null)); }
                // A bookmark stuck with the blank gray globe
                var px = new byte[32 * 32 * 4]; for (var i = 0; i < px.Length; i++) px[i] = (byte)(i % 4 == 3 ? 255 : 200); var enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(32, 32, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, 128)));
                foreach (var h in new[] { "www.twitch.tv", "www.spotify.com", "www.nba.com" }) { var m = new MemoryStream(); enc = new System.Windows.Media.Imaging.PngBitmapEncoder(); enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(System.Windows.Media.Imaging.BitmapSource.Create(32, 32, 96, 96, System.Windows.Media.PixelFormats.Bgra32, null, px, 128))); enc.Save(m); m.Position = 0; Pages.KeepIcon(h, m); }
                Store.ToggleMark("Twitch", "https://www.twitch.tv/"); Store.ToggleMark("Spotify", "https://www.spotify.com/"); Store.ToggleMark("NBA", "https://www.nba.com/"); NewMarks(); var clock = System.Diagnostics.Stopwatch.StartNew(); Store.Set("marks", true); MarksBar();
                while (clock.ElapsedMilliseconds < 12000 && new[] { "www.twitch.tv", "www.spotify.com", "www.nba.com" }.Any(h => StartPage.Fetched(h) == null)) await Task.Delay(30); Say((clock.ElapsedMilliseconds < 4000 ? "ok   " : "FAIL ") + "blank icons replaced after " + clock.ElapsedMilliseconds + "ms");
                foreach (var u in new[] { "https://discord.com/channels/@me", "https://www.foxsports.com/soccer/fifa-world-cup", "https://github.com/", "https://www.fifa.com/" }) Store.ToggleMark("Mark " + new Uri(u).Host, u); Store.Set("marks", true); Open(Pages.Start, true, null); await Snap("marks", 1500); Close(Current); Store.Set("marks", false); });
            await Try("history", async () => { OpenOwn("history"); await Snap("history", 2000); });
            await Try("store", async () =>
            {
                Open("https://chromewebstore.google.com/detail/dark-reader/eimadpbcbfnmbkopoojfekhnkhdbieeh", true, null); await Task.Delay(7000); await Snap("store"); Say("add button " + addExt.Visibility);
                foreach (var id in new[] { "eimadpbcbfnmbkopoojfekhnkhdbieeh", "ddkjiahejlhfcafbddmgiahcphecmpfh" })
                {
                    var g = await Extensions.Fetch(id); Say(g.Item2 + " | " + g.Item3); var x = await Extensions.Add(g.Item1, id); Say("added " + x.Name + " id same=" + (x.Id == id) + " popup=" + x.Popup + " options=" + x.Options + " icon=" + x.Icon);
                }
                var mine = Path.Combine(dir, "ext"); Directory.CreateDirectory(mine);
                File.WriteAllText(Path.Combine(mine, "manifest.json"), "{\"manifest_version\":3,\"name\":\"Probe\",\"version\":\"1\",\"permissions\":[\"tabs\",\"storage\",\"contextMenus\",\"scripting\"],\"host_permissions\":[\"<all_urls>\"],\"action\":{\"default_popup\":\"p.html\"},\"background\":{\"service_worker\":\"b.js\"},\"content_scripts\":[{\"matches\":[\"<all_urls>\"],\"js\":[\"c.js\"]}]}");
                File.WriteAllText(Path.Combine(mine, "p.html"), "<body style='width:300px;height:150px'>Probe</body>"); File.WriteAllText(Path.Combine(mine, "b.js"), "chrome.runtime.onMessage.addListener((m,s,r)=>{r('hi '+(s.tab&&s.tab.id));});"); File.WriteAllText(Path.Combine(mine, "c.js"), "document.documentElement.dataset.probe='yes';chrome.runtime.sendMessage('x').then(r=>document.documentElement.dataset.bg=r);");
                await Task.Delay(4000); await Load("https://example.com/"); Say("ads with ublock lite from the store: " + await Probe()); var pr = await Extensions.Add(mine, null); await Load("https://example.com/"); Say("content script " + await Js("[document.documentElement.dataset.probe,document.documentElement.dataset.bg].join()"));
                Say("tabs api " + await In(pr, "(async()=>{const a=await chrome.tabs.query({active:true,currentWindow:true}),b=await chrome.tabs.query({});return JSON.stringify([a.map(t=>[t.id,t.url,t.windowId]),b.map(t=>[t.id,t.active,t.url,t.windowId])])})()"));
                var before = Tabs.Count; Say("tabs.create " + await In(pr, "chrome.tabs.create({url:'https://example.org/?made'}).then(t=>JSON.stringify(t),e=>'ERR '+e)")); await Task.Delay(2000); Say("tabs after create " + before + " to " + Tabs.Count); await Snap("tabscreate");
                await Extensions.Remove(pr); await Load("https://en.wikipedia.org/wiki/Zandvoort"); await Task.Delay(4000); Say("dark reader styles on page: " + await Js("document.querySelectorAll('style.darkreader').length")); await Snap("darkreader");
                Open("https://example.org/?close", true, null); await Task.Delay(2500); Close(Current);
                foreach (var x in Extensions.All.ToList()) { var p = new ExtPopup(this, x, puzzle); p.Show(); await Task.Delay(3500); Say("popup " + x.Name + " " + p.Width + "x" + p.Height + " sees " + await p.Ask("chrome.tabs.query({active:true,currentWindow:true}).then(a=>JSON.stringify(a.map(t=>t.url)))")); await Snap("popup"); p.Close(); }
                Activate(); shutFor = null; ExtensionsCard(); await Snap("extcard"); CloseCards(); OpenOwn("extensions"); await Snap("extensions", 2000);
                foreach (var x in Extensions.All.ToList()) await Extensions.Enable(x, false);
            });
            await Try("keys", async () =>
            {
                var n = Tabs.Count; Activate(); Current.View.Focus(); await Task.Delay(500); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^t")); await Task.Delay(1500); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "ctrl+t from a page, tabs " + n + " to " + Tabs.Count);
                Say("focus after ctrl+t " + Keyboard.FocusedElement + " active=" + IsActive); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("example.org")); await Task.Delay(600); await Snap("keys"); Say("text " + address.Text); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("{ENTER}")); await Task.Delay(4000); Say("typed address went to " + Current.Url + " focus=" + Keyboard.FocusedElement + " text=" + address.Text); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^w")); await Task.Delay(800); Say((Tabs.Count == n ? "ok   " : "FAIL ") + "ctrl+w, tabs " + Tabs.Count);
                await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^+t")); await Task.Delay(1500); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "ctrl+shift+t " + Current.Url);
            });
            await Try("closing", async () => { var n = Tabs.Count; Open(Pages.Start, true, null); await Task.Delay(600); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^t")); await Task.Delay(700); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("example.com{ENTER}")); await Task.Delay(4000); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^w")); await Task.Delay(700); await Task.Run(() => System.Windows.Forms.SendKeys.SendWait("^t")); await Task.Delay(900); Say((Tabs.Count == n + 2 ? "ok   " : "FAIL ") + "ctrl+t, website, ctrl+w, ctrl+t"); while (Tabs.Count > n) { Close(Current); await Task.Delay(200); } });
            await Try("newwindow", async () => { await Load("https://example.com/"); var n = Tabs.Count; await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"window.open('https://example.org/')\",\"userGesture\":true}"); await Task.Delay(3000); Say((Tabs.Count == n + 1 ? "ok   " : "FAIL ") + "new window opens as a tab: " + Current.Url + " " + Current.Title); });
            await Try("wisp blocked", async () => { await Load("https://example.com/"); await Js("location.href='frostfox://settings/'"); await Task.Delay(1000); Say((Current.Url.StartsWith("https") ? "ok   " : "FAIL ") + "website can't open settings: " + Current.Url + " fetch: " + (await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"fetch('frostfox://settings/').then(r=>r.text()).then(t=>'READ '+t.length,e=>'blocked '+e)\",\"awaitPromise\":true}"))); });
            await Try("download", async () => { await Js("(()=>{const a=document.createElement('a');a.href=URL.createObjectURL(new Blob(['hi']));a.download='wisp-test.txt';document.body.append(a);a.click()})()"); await Task.Delay(2500); Say("downloads " + string.Join(",", Downloads.List.Select(d => d.State + " " + d.Path))); await Snap("download"); });
            await Try("memory", async () =>
            {
                Store.Set("limit", "No limit"); Say("tabs " + Tabs.Count + " memory MB " + Engine.Memory() / 1048576);
                foreach (var t in Tabs.ToList()) if (t != Current) await t.Sleep(); await Task.Delay(6000); Say("unloaded " + Tabs.Count(t => t.View == null) + " memory MB " + Engine.Memory() / 1048576); await Snap("asleep");
                var z = Tabs.First(t => t.View == null && t.Url.Contains("wikipedia")); Show(z); await Task.Delay(5000); Say("woke " + z.Url + " view=" + (z.View != null) + " title=" + z.Title); await Snap("woke");
            });
            await Try("fullscreen", async () => { FullScreen(true); await Snap("full"); FullScreen(false); WindowState = WindowState.Maximized; await Snap("max"); Say("overhang " + root.Margin + " view " + Current.View.PointToScreen(new Point()) + " to " + Current.View.PointToScreen(new Point(Current.View.ActualWidth, Current.View.ActualHeight))); WindowState = WindowState.Normal; await Snap("normal"); for (var i = 0; i < 4; i++) { FullScreen(true); await Task.Delay(300 * i + 50); FullScreen(false); WindowState = WindowState.Maximized; await Task.Delay(1200); var r = Current.View.PointToScreen(new Point()); var q = Current.View.PointToScreen(new Point(Current.View.ActualWidth, 0)); Say((r.X == 0 && q.X == System.Windows.Forms.Screen.PrimaryScreen.Bounds.Width ? "ok   " : "FAIL ") + "maximized edges " + r + " to " + q); WindowState = WindowState.Normal; await Task.Delay(300); } });
            await Try("full screen without a flash", async () =>
            {
                Open("https://example.com/", true, null); await Task.Delay(3500); Activate(); var h = new System.Windows.Interop.WindowInteropHelper(this).Handle; var all = System.Windows.Forms.Screen.PrimaryScreen.Bounds; Say("screen " + all + " without taskbar " + System.Windows.Forms.Screen.PrimaryScreen.WorkingArea);
                string R(Native.Box b) => b.L + "," + b.T + "," + b.R + "," + b.B; var whole = all.Left + "," + all.Top + "," + all.Right + "," + all.Bottom;
                async Task Page(bool on) { await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", Store.Json.Serialize(new { expression = on ? "document.documentElement.requestFullscreen()" : "document.exitFullscreen()", userGesture = true, awaitPromise = true })); }
                foreach (var state in Enumerable.Repeat(new[] { WindowState.Maximized, WindowState.Normal }, 3).SelectMany(x => x))
                {
                    WindowState = state; await Task.Delay(1500); var home = R(Native.Place(h)); var room = Current.View.ActualHeight; var hung = root.Margin;
                    async Task Step(string what, Func<Task> act, bool full_)
                    {
                        var seen = new List<string> { R(Native.Place(h)) }; var stop = false; var th = new System.Threading.Thread(() => { while (!stop) { var r = R(Native.Place(h)); if (seen[seen.Count - 1] != r) seen.Add(r); System.Threading.Thread.Sleep(1); } }) { IsBackground = true }; th.Start();
                        var w = Stopwatch.StartNew(); await act(); while (full != full_ && w.ElapsedMilliseconds < 3000) await Task.Delay(5); var ms = w.ElapsedMilliseconds; await Task.Delay(1200); stop = true; th.Join();
                        var want = full_ ? whole : home; var a = Current.View.PointToScreen(new Point()); var b = Current.View.PointToScreen(new Point(Current.View.ActualWidth, Current.View.ActualHeight)); var good = seen.Count <= 2 && seen.Last() == want && WindowState == state && full == full_;
                        if (full_) { good &= a.X == all.Left && a.Y == all.Top && b.X == all.Right && b.Y == all.Bottom; foreach (var y in new[] { all.Top + 1, all.Bottom - 2 }) { var u = Native.Under(new Native.Spot { X = all.Left + all.Width / 2, Y = y }, IntPtr.Zero); if (u != h) { good = false; var cn = new System.Text.StringBuilder(80); ClassOf(u, cn, 80); await Task.Delay(1500); var u2 = Native.Under(new Native.Spot { X = all.Left + all.Width / 2, Y = y }, IntPtr.Zero); Say("  something else is on top at " + y + ": " + cn + ", 1.5s later " + (u2 == h ? "gone" : "still there") + ", active " + IsActive); } } }
                        else good &= Math.Abs(Current.View.ActualHeight - room) < 1 && root.Margin == hung && topRow.IsVisible;
                        var inside = await Js("innerWidth+'x'+innerHeight+' '+!!document.fullscreenElement"); Say((good ? "ok   " : "FAIL ") + state + ": " + what + " in " + ms + "ms, places " + string.Join(" > ", seen) + ", view " + a + " to " + b + ", page " + inside + (topped ? " TOPPED" : ""));
                    }
                    await Step("F11 on", () => { KeyFull(); return Task.CompletedTask; }, true); if (state == WindowState.Maximized) await Snap("f11"); await Step("F11 off", () => { KeyFull(); return Task.CompletedTask; }, false);
                    await Step("video on", () => Page(true), true); await Step("video off", () => Page(false), false);
                    await Step("F11, then video", async () => { KeyFull(); await Task.Delay(300); await Page(true); }, true); await Step("video off, F11 stays", () => Page(false), true); await Step("F11 off after that", () => { KeyFull(); return Task.CompletedTask; }, false);
                    await Step("video on again", () => Page(true), true); await Step("F11 leaves both", () => { KeyFull(); return Task.CompletedTask; }, false); var left_ = await Js("!!document.fullscreenElement"); Say((left_ == "false" ? "ok   " : "FAIL ") + "the page left full screen too: " + left_);
                    await Step("F11 before minimizing", () => { KeyFull(); return Task.CompletedTask; }, true); WindowState = WindowState.Minimized; await Task.Delay(900); Native.Restore(h); await Task.Delay(1500); Say((full && R(Native.Place(h)) == whole ? "ok   " : "FAIL ") + "still full after minimizing " + R(Native.Place(h)) + " " + WindowState); KeyFull(); await Task.Delay(800); Say((R(Native.Place(h)) == home && WindowState == state ? "ok   " : "FAIL ") + "and back " + R(Native.Place(h)) + " want " + home + " " + WindowState); if (WindowState != state) WindowState = state;
                }
                await Snap("after-full"); WindowState = WindowState.Normal; Close(Current);
            });
            Say((OtherStream("https://www.twitch.tv/StableRonaldo") == "https://player.twitch.tv/?channel=stableronaldo&enableExtensions=false&muted=false&parent=twitch.tv&player=popout" && OtherStream("https://player.twitch.tv/?channel=abc_1&muted=false") == "https://www.twitch.tv/abc_1" && OtherStream("https://www.twitch.tv/directory") == null && OtherStream("https://www.twitch.tv/") == null && OtherStream("https://eviltwitch.tv/abc") == null ? "ok   " : "FAIL ") + "stream button addresses");
            await Try("windows", async () =>
            {
                Open("https://en.wikipedia.org/wiki/Zandvoort", true, null); var t = Current; await Task.Delay(5000); await t.Core.ExecuteScriptAsync("window.mark=7;scrollTo(0,900)"); var before = Tabs.Count; var first = this;
                // A real drag with the mouse, down and out of the tab row
                [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void mouse_event(int f, int x, int y, int d, IntPtr e); [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetCursorPos(int x, int y);
                WindowState = WindowState.Normal; Width = 800; Height = 560; Left = 10; Top = 10; Activate(); await Task.Delay(800); var item = drawn[t].Value; var p = item.PointToScreen(new Point(18, 15)); int X = (int)p.X, Y = (int)p.Y;
                void Mouse(int[][] way) { var th = new System.Threading.Thread(() => { SetCursorPos(way[0][0], way[0][1]); System.Threading.Thread.Sleep(150); mouse_event(2, 0, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(150); foreach (var g in way.Skip(1)) { SetCursorPos(g[0], g[1]); mouse_event(1, 1, 0, 0, IntPtr.Zero); System.Threading.Thread.Sleep(120); } System.Threading.Thread.Sleep(500); mouse_event(4, 0, 0, 0, IntPtr.Zero); }); th.IsBackground = true; th.Start(); }
                Mouse(new[] { new[] { X, Y }, new[] { X, Y + 40 }, new[] { X, Y + 130 }, new[] { X + 60, Y + 170 }, new[] { X + 150, Y + 220 }, new[] { X + 200, Y + 260 } }); await Task.Delay(5000);
                var kept = t.Core == null ? "gone" : await t.Core.ExecuteScriptAsync("window.mark+' '+Math.round(scrollY)+' '+document.visibilityState+' '+innerWidth"); await Snap("two-windows");
                Say((All.Count == 2 && t.Win != first && kept.Contains("7 ") && kept.Contains("visible") && Tabs.Count == before - 1 ? "ok   " : "FAIL ") + "tab pulled into its own window: windows " + All.Count + ", page kept " + kept + ", at " + (int)t.Win.Left + "," + (int)t.Win.Top);
                if (All.Count == 2) { var w = t.Win; w.Activate(); await Task.Delay(500); w.Navigate("https://example.com/"); await Task.Delay(2500); Say((t.Url.Contains("example.com") && t.Win == w && Me == w ? "ok   " : "FAIL ") + "the second window browses on its own " + t.Url);
                    var g = w.drawn[t].Value.PointToScreen(new Point(18, 15)); var goal = first.strip.PointToScreen(new Point(60, 20)); int gx = (int)g.X, gy = (int)g.Y, hx = (int)goal.X, hy = (int)goal.Y;
                    Mouse(new[] { new[] { gx, gy }, new[] { gx, gy + 60 }, new[] { gx + 10, gy + 120 }, new[] { (gx + hx) / 2, (gy + hy) / 2 }, new[] { hx + 5, hy + 5 }, new[] { hx, hy } }); await Task.Delay(5000);
                    Say((All.Count == 1 && t.Win == first && Tabs.Contains(t) ? "ok   " : "FAIL ") + "dropped back into the first window: windows " + All.Count + ", tabs " + Tabs.Count); await Snap("one-window"); }
                NewWindow(); await Task.Delay(1500); Say((All.Count == 2 ? "ok   " : "FAIL ") + "ctrl+n opens a window"); if (All.Count == 2) { var w = All.Last(); w.closing = false; w.Close(); await Task.Delay(500); } Say((All.Count == 1 && Tabs.Count > 0 ? "ok   " : "FAIL ") + "closing it leaves the other alone"); Activate(); if (Tabs.Count > 1) Close(t);
            });
            await Try("private", async () => { NewPrivate(); await Task.Delay(9000); await Snap("private"); foreach (var p in Process.GetProcessesByName("Frostfox")) if (p.Id != Process.GetCurrentProcess().Id) p.CloseMainWindow(); await Task.Delay(6000); var tmp = Path.Combine(Path.GetTempPath(), "FrostfoxPrivate"); Say("private leftovers " + (Directory.Exists(tmp) ? Directory.GetDirectories(tmp).Length : 0)); });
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
