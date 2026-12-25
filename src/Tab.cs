using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace Wisp
{
    class Tab
    {
        public string Title = "New tab", Url = Pages.Start;
        public ImageSource Icon;
        public WebView2 View;
        public bool Asleep, Loading, Playing, Muted, Downloading;
        public DateTime Left = DateTime.UtcNow;
        public event Action<Tab> Changed;
        Task making;
        bool ours, tryPlain;
        // A page Frostfox thinks is next. It opens out of sight in an empty tab and is shown if it turns out to be right.
        string guess, wanted; bool guessDone, guessOk, stale, unsaid; ulong nav;
        // A picture of the page from before it was let go of. It shows while the page loads again.
        byte[] shot; int scroll; bool again, leaving; Image still; DateTime shown;

        public CoreWebView2 Core => View?.CoreWebView2;
        public bool Internal => Url.StartsWith("frostfox:");
        public MainWindow Win = MainWindow.Me; // the window this tab is in right now
        public bool Active => Win.Current == this;
        public bool Fresh; // the engine is warmed up for this tab, but no page has opened yet
        public bool OnStart => Url.StartsWith(Pages.Start) && (View == null || Fresh);
        public string Host => Uri.TryCreate(Url, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http") ? u.Host : null;
        void Tell() => Changed?.Invoke(this);

        // Sound that stopped a moment ago may only be a quiet part of a call or a stream, and a page that uses the microphone is in one
        public DateTime Heard; public bool Cleaned; bool talking, watching;
        public bool InUse => Playing || talking || (DateTime.UtcNow - Heard).TotalMinutes < 10;
        public bool Lively => Playing || talking || Active && watching;
        // Videos without sound count too
        public async Task Watch() { var on = false; try { if (Core != null && !Internal && !Core.IsSuspended) on = await Core.ExecuteScriptAsync("[...document.querySelectorAll('video')].some(v=>!v.paused&&!v.ended&&v.readyState>2)") == "true"; } catch { } watching = on; }

        public Task Ready() => making ?? (making = Make());

        async Task Make()
        {
            Fresh = Url.StartsWith(Pages.Start); await Win.Engined;
            var v = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, Look.PageColor.R, Look.PageColor.G, Look.PageColor.B), Visibility = Visibility.Hidden };
            View = v; Place(); Win.Views.Children.Add(v);
            try { await v.EnsureCoreWebView2Async(Engine.Env); } catch when (View != v) { return; } // closed before it was ready
            if (View != v) return;
            var c = v.CoreWebView2; var s = c.Settings;
            // The web engine quits when the last website closes, so set it up again each time
            Engine.Tune(); if (!Engine.Started) { Engine.Started = true; LoadExtensions(); }
            v.ZoomFactor = double.Parse(Store.Str("zoom").TrimEnd('%')) / 100;
            s.IsSwipeNavigationEnabled = false; c.IsMuted = Muted;
            c.AddWebResourceRequestedFilter("frostfox://*", CoreWebView2WebResourceContext.All);
            c.WebResourceRequested += Pages.Serve;
            c.WebMessageReceived += (o, e) => { if (e.Source.StartsWith("frostfox://")) Pages.Message(this, e.WebMessageAsJson); };
            if (Store.On("early")) _ = c.AddScriptToExecuteOnDocumentCreatedAsync(Early);
            c.WebMessageReceived += (o, e) => { if (!e.Source.StartsWith("frostfox:")) Scripts.Got(this, e.Source, e, c.PostWebMessageAsJson); };
            c.FrameCreated += (o, e) => { var f = e.Frame; try { f.WebMessageReceived += (a, b) => Scripts.Got(this, b.Source, b, j => { if (f.IsDestroyed() == 0) f.PostWebMessageAsJson(j); }); } catch (Exception x) { App.Log(x); } };
            await Scripts.Attach(c); if (View != v) return;
            c.BasicAuthenticationRequested += (o, e) => { if (guess != null) e.Cancel = true; };
            c.LaunchingExternalUriScheme += (o, e) => { if (guess != null) e.Cancel = true; };
            c.DOMContentLoaded += Drawn;
            c.NavigationStarting += Starting;
            c.SourceChanged += (o, e) => { if (guess != null) return; Url = c.Source; if (Internal) Icon = null; Tell(); };
            c.DocumentTitleChanged += (o, e) => { if (guess != null) return; Title = string.IsNullOrWhiteSpace(c.DocumentTitle) ? Url : c.DocumentTitle; if (!Internal) Store.Retitle(Title, Url); Tell(); };
            c.HistoryChanged += (o, e) => { if (guess != null) return; if (stale) { stale = false; _ = c.CallDevToolsProtocolMethodAsync("Page.resetNavigationHistory", "{}"); } Tell(); };
            c.NavigationCompleted += Completed;
            c.FaviconChanged += (o, e) => { if (guess == null) ReadIcon(); };
            c.IsDocumentPlayingAudioChanged += (o, e) => { if (guess != null) return; Playing = c.IsDocumentPlayingAudio; Heard = DateTime.UtcNow; Tell(); Play.Balance(); };
            c.ContainsFullScreenElementChanged += (o, e) => { if (Active) Win.FullScreen(c.ContainsFullScreenElement); };
            c.WindowCloseRequested += (o, e) => { if (guess == null) Win.Close(this); };
            c.NewWindowRequested += NewWindow;
            c.PermissionRequested += Permission;
            c.DownloadStarting += (o, e) => { if (guess != null) e.Cancel = true; else Downloads.Begin(this, e); };
            c.ProcessFailed += Failed;
            v.GotFocus += (o, e) => Win.CloseCards();
        }

        static async void LoadExtensions() { try { await Extensions.Start(); } catch (Exception e) { App.Log(e); } }

        async void ReadIcon() { var c = Core; if (c == null) return; if (string.IsNullOrEmpty(c.FaviconUri)) { Icon = null; Tell(); return; } var from = asked; var fresh = Host != null && !Pages.HasIcon(Host); try { using (var png = await c.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)) Icon = Pages.KeepIcon(Host, png, from); if (fresh && Icon != null && Store.Marks.Any(m => m.url.Contains("//" + Host + "/"))) Win.MarksBar(); } catch { Icon = null; } Tell(); }

        // Gets a likely page ready while its address is still being typed
        public async void Guess(string url)
        {
            if (!OnStart || Store.Private || !Store.On("early") || !url.StartsWith("https://") || guess == url) return;
            wanted = url;
            try { await Ready(); if (wanted != url || !Fresh || !OnStart || Core == null || guess == url) return; guess = url; Guessed = DateTime.UtcNow; guessDone = guessOk = false; Place(); Core.IsMuted = true; Core.Navigate(url); }
            catch (Exception e) { guess = null; App.Log(e); }
        }
        // Got ready for nothing: the mouse moved on or the address was cleared
        public DateTime Guessed; public bool Unwanted => Fresh && guess != null && !guess.EndsWith("/generate_204") && (DateTime.UtcNow - Guessed).TotalSeconds > 10;
        // Opens a connection to the search engine while a search is being typed
        // This address answers with nothing at all, so there is no page that could show up
        public void Greet(string search) { if (guess == null && wanted == null && search.StartsWith("https://www.google.com/")) Guess("https://www.google.com/generate_204"); }
        // After a wrong guess the old page stays out of sight until the new one is there
        void Said() { if (!unsaid) return; unsaid = false; Place(); }
        // The guess was right: the page is already open or on its way
        void Adopt(string url)
        {
            Fresh = false; Url = Core.Source.StartsWith("http") ? Core.Source : url; Title = string.IsNullOrWhiteSpace(Core.DocumentTitle) ? Url : Core.DocumentTitle; Icon = Pages.SavedIcon(Url); Loading = !guessDone; Core.IsMuted = Muted;
            if (guessDone) { Opened = DateTime.UtcNow; Store.Visited(Title, Url); ReadIcon(); var at = nav; Passwords.Watch(this, () => nav == at); }
            Place(); Tell(); if (Active) Win.FocusPage(this);
        }
        // Loads the page behind a link the mouse rests on, so a click opens it from the cache. Only plain links within the same site.
        const string Early = @"if(top===self&&location.protocol==='https:'){let t;const seen=new Set;addEventListener('pointerover',e=>{clearTimeout(t);const a=e.pointerType==='mouse'&&e.target.closest&&e.target.closest('a[href]');if(!a)return;t=setTimeout(()=>{try{const u=new URL(a.href),p=u.pathname;if(!a.matches(':hover')||u.origin!==location.origin||u.search||p===location.pathname||seen.has(p)||seen.size>39||a.hasAttribute('download')||/log-?_?(out|off)|sign-?_?(out|off)|delete|remove|unsub|cart|basket|checkout|confirm|vote|\/api\/|\.(?!html?$)[a-z0-9]{2,5}$/i.test(p))return;seen.add(p);const l=document.createElement('link');l.rel='prefetch';l.as='document';l.href=u.href;document.head.append(l)}catch{}},70)},{passive:true,capture:true})}";

        // A page that is loading again keeps out of sight behind its picture until it has something to show
        bool wasFront;
        public void Seen() => Place(); // the window was minimized or is back
        void Place()
        {
            // A guessed page is drawn off to the side too, so it can appear at once
            if (View == null) return; bool front = Active && !Fresh && Win.WindowState != WindowState.Minimized, aside = still != null || unsaid || !front && (leaving || Fresh && guess != null && !guess.EndsWith("/generate_204")); var side = aside ? new Thickness(-20000, 0, 20000, 0) : new Thickness(); if (View.Margin != side) View.Margin = side;
            var v = front || aside ? Visibility.Visible : Visibility.Hidden; if (front && !wasFront) shown = DateTime.UtcNow; wasFront = front; if (View.Visibility != v) View.Visibility = v;
        }
        void Cover()
        {
            if (!again || shot == null || still != null) return;
            try
            {
                var b = new BitmapImage(); b.BeginInit(); b.CacheOption = BitmapCacheOption.OnLoad; b.StreamSource = new MemoryStream(shot); b.EndInit(); b.Freeze();
                still = new Image { Source = b, Stretch = Stretch.UniformToFill, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top }; Win.Views.Children.Add(still); Place(); var mine = still;
                Win.Dispatcher.InvokeAsync(async () => { await Task.Delay(4000); if (still == mine) Uncover(); });
            }
            catch (Exception e) { App.Log(e); }
        }
        void Uncover() { again = false; if (still == null) return; Win.Views.Children.Remove(still); still = null; Place(); }
        // Some sign-in pages never finish loading, so their boxes get filled after a moment anyway
        async void Slow(ulong at) { await Task.Delay(2500); if (Loading && nav == at && Core != null && guess == null) Passwords.Watch(this, () => nav == at); }
        async void Drawn(object o, CoreWebView2DOMContentLoadedEventArgs e)
        {
            if (guess != null) return;
            Slow(e.NavigationId);
            if (unsaid && e.NavigationId == nav) { await Task.Delay(50); Said(); }
            if (!again || Core == null) return; var c = Core;
            try
            {
                if (scroll > 0) _ = c.ExecuteScriptAsync("(y=>{let go=1;for(const n of['wheel','keydown','pointerdown'])addEventListener(n,()=>go=0,{once:true,passive:true,capture:true});const t=Date.now();(function f(){if(!go)return;if(Math.abs(scrollY-y)>4)scrollTo({top:y,behavior:'instant'});if(Date.now()-t<3000)setTimeout(f,60)})()})(" + scroll + ")");
                if (still != null) await Task.WhenAny(c.ExecuteScriptAsync("1"), Task.Delay(400)); await Task.Delay(still != null ? 180 : 0);
            }
            catch { }
            if (Core == c) Uncover();
        }
        // Takes the picture out of sight after the next tab is already showing
        async void Picture()
        {
            var v = View; var c = Core; leaving = true; Place();
            try { using (var m = new MemoryStream()) { var done = c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Jpeg, m); if (await Task.WhenAny(done, Task.Delay(1500)) == done) { await done; if (View == v) shot = m.ToArray(); } } } catch { }
            leaving = false; if (View == v) Place();
        }

        string asked;
        public async void Go(string url)
        {
            try
            {
                asked = Uri.TryCreate(url, UriKind.Absolute, out var to) ? to.Host : null;
                if (Scripts.IsLink(url)) { Scripts.Install(url); return; }
                wanted = null; var had = guess; guess = null; if (url != Url) Uncover();
                if (had != null && had == url && Core != null && (!guessDone || guessOk)) { Adopt(url); return; }
                if (had != null && Core != null) { stale = true; unsaid = !had.EndsWith("/generate_204"); Core.IsMuted = Muted; var v = View; _ = Win.Dispatcher.InvokeAsync(async () => { await Task.Delay(5000); if (View == v) Said(); }); }
                ours = url.StartsWith("frostfox:"); Url = url;
                if (OnStart) { Title = "New tab"; Icon = null; Tell(); return; }
                Fresh = false; began = true; Tell();
                await Ready(); if (Core == null) return;
                ours = url.StartsWith("frostfox:"); Fresh = false; Core.Navigate(url); Place(); Tell();
                if (Active && !url.StartsWith(Pages.Start)) Win.FocusPage(this);
            }
            catch (Exception e) { App.Log(e); }
        }
        // An address typed without http tries the secure version first
        public void GoTyped(string url, bool guessed) { tryPlain = guessed; Go(url); }

        void Starting(object o, CoreWebView2NavigationStartingEventArgs e)
        {
            if (guess == null && Scripts.IsLink(e.Uri)) { e.Cancel = true; Scripts.Install(e.Uri); return; }
            Scripts.Commands.GetOrCreateValue(this).Clear(); nav = e.NavigationId; if (e.IsUserInitiated) asked = null; if (guess != null) { if (!e.Uri.StartsWith("http")) e.Cancel = true; return; }
            // Websites can't open Frostfox's own pages
            if (e.Uri.StartsWith("frostfox:") && !ours && !Internal && e.NavigationKind != CoreWebView2NavigationKind.BackOrForward) { e.Cancel = true; return; }
            ours = false; Loading = true; if (e.NavigationKind != CoreWebView2NavigationKind.Reload) talking = false; Tell();
        }

        void Completed(object o, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (e.NavigationId != nav) return;
            if (guess != null) { guessDone = true; guessOk = e.IsSuccess; return; }
            Loading = false; Opened = DateTime.UtcNow; Said(); if (!e.IsSuccess) Uncover();
            if (!e.IsSuccess && tryPlain && Url.StartsWith("https://") && (e.WebErrorStatus == CoreWebView2WebErrorStatus.CannotConnect || e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionReset || e.WebErrorStatus == CoreWebView2WebErrorStatus.Timeout || e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted))
            { tryPlain = false; Go("http://" + Url.Substring(8)); return; }
            tryPlain = false;
            if (e.IsSuccess && Url.StartsWith("http")) { Store.Visited(Title, Url); Passwords.Watch(this, () => nav == e.NavigationId); }
            Tell();
        }

        async void NewWindow(object o, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true; if (guess != null) return; if (Scripts.IsLink(e.Uri)) { Scripts.Install(e.Uri); return; }
            if (!e.IsUserInitiated && Store.On("popups")) return;
            var wait = e.GetDeferral();
            try
            {
                var quiet = (Native.Held.HasFlag(ModifierKeys.Control) || Native.MiddleClicked()) && !Store.On("switchTo") && !Native.Held.HasFlag(ModifierKeys.Shift);
                var t = Win.Open(null, !quiet, this); t.Url = e.Uri; t.Title = e.Uri;
                await t.Ready(); e.NewWindow = t.Core;
            }
            catch (Exception x) { App.Log(x); }
            finally { wait.Complete(); }
        }

        void Permission(object o, CoreWebView2PermissionRequestedEventArgs e)
        {
            if (guess != null) { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; return; }
            var k = e.PermissionKind;
            var rule = k == CoreWebView2PermissionKind.Camera || k == CoreWebView2PermissionKind.Microphone ? "camera" : k == CoreWebView2PermissionKind.Geolocation ? "location" : k == CoreWebView2PermissionKind.Notifications ? "notify" : null;
            if (rule == "camera" && Store.Str(rule) != "Block") talking = true;
            if (rule != null && Store.Str(rule) == "Block") { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; }
        }

        void Failed(object o, CoreWebView2ProcessFailedEventArgs e)
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                Win.Dispatcher.BeginInvoke(new Action(() => { Unload(); if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) Win.EngineDied(); else if (Active) Wake(); }));
        }

        public void Hide()
        {
            var worth = Host != null && !Loading && !Asleep && still == null && Core != null && View.IsVisible && Store.Str("limit") != "No limit" && Win.Heavy && (DateTime.UtcNow - shown).TotalSeconds > 2 && Win.WindowState != WindowState.Minimized;
            Cleaned = false; Left = DateTime.UtcNow; if (still != null) { Win.Views.Children.Remove(still); still = null; Place(); }
            if (Fresh) Unload(); else if (worth) Picture(); else if (View != null) { Place(); View.Visibility = Visibility.Hidden; }
        }

        // Had a page once, but nothing is left of it or on its way
        public bool Gone => began && View == null && making == null && !OnStart;
        bool began;
        public async void Wake()
        {
            try
            {
                if (View == null)
                {
                    making = null; var url = Url; again = shot != null; Cover();
                    if (still != null) { await Win.Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Background); if (!Active || View != null || Url != url) return; }
                    Asleep = false; Go(url); Place(); return;
                }
                Cover(); Place();
                await Ready();
                Asleep = false; Tell();
            }
            catch (Exception e) { App.Log(e); }
        }

        public DateTime Opened = DateTime.MaxValue;

        // Pointing at a tab that was let go of starts loading it, so it is nearly ready by the click
        public void Peek() { if (View == null && Asleep && !OnStart) { Asleep = false; Left = DateTime.UtcNow; again = shot != null; Go(Url); } }

        // Lets go of the page; it loads again when the tab is opened. Never one that somebody typed into, that plays something or that is downloading.
        public async Task Sleep()
        {
            if (Core == null || Active || Loading || Downloading || InUse && Store.On("sound")) return;
            try
            {
                var c = Core; var asking = c.ExecuteScriptAsync("[...document.querySelectorAll('input,textarea')].some(e=>!/^(hidden|submit|button|checkbox|radio)$/.test(e.type)&&e.value!==e.defaultValue)||[...document.querySelectorAll('[contenteditable]')].some(e=>e.isContentEditable&&e.textContent.trim())?-1:Math.round(scrollY)");
                if (await Task.WhenAny(asking, Task.Delay(3000)) != asking || !int.TryParse(await asking, out var at) || at < 0) return;
                if (Active || Core != c || Loading) return; scroll = at; Unload(); Asleep = true; Tell();
            }
            catch { }
        }

        // Takes the page along when the tab moves to another window. Nothing is loaded again.
        public void Move(MainWindow to)
        {
            if (still != null) { Win.Views.Children.Remove(still); still = null; } if (View != null) Win.Views.Children.Remove(View);
            Win = to; if (View != null) { to.Views.Children.Add(View); Place(); }
        }

        public void Unload()
        {
            var v = View; View = null; making = null; Fresh = false; guess = wanted = null; stale = unsaid = false; if (still != null) { Win.Views.Children.Remove(still); still = null; } Loading = Playing = false;
            if (v != null) { Win.Views.Children.Remove(v); v.Dispose(); }
        }
    }

    static class Native
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern short GetAsyncKeyState(int k);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Last { public int Size; public uint Time; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetLastInputInfo(ref Last l);
        public static double IdleSeconds() { var l = new Last { Size = 8 }; return GetLastInputInfo(ref l) ? unchecked((uint)Environment.TickCount - l.Time) / 1000.0 : 0; }
        // Read straight from the keyboard. Keys held while the focus jumps between a page and the window can get lost otherwise.
        public static ModifierKeys Held => (GetAsyncKeyState(0x11) < 0 ? ModifierKeys.Control : 0) | (GetAsyncKeyState(0x10) < 0 ? ModifierKeys.Shift : 0) | (GetAsyncKeyState(0x12) < 0 ? ModifierKeys.Alt : 0);
        public static bool MiddleClicked() => GetAsyncKeyState(4) != 0;
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern IntPtr SetFocus(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern IntPtr GetFocus();
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool IsChild(IntPtr parent, IntPtr h);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct Box { public int L, T, R, B; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Screen { public int Size; public Box All, Work; public int Flags; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr h, int f);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetMonitorInfo(IntPtr m, ref Screen s);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Box b);
        public static bool Fills(IntPtr h) { var s = new Screen { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Screen)) }; return GetWindowRect(h, out var b) && GetMonitorInfo(MonitorFromWindow(h, 2), ref s) && b.L <= s.All.L && b.T <= s.All.T && b.R >= s.All.R && b.B >= s.All.B; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ShowWindow(IntPtr h, int c); public static void Restore(IntPtr h) => ShowWindow(h, 9);
        public static Box Place(IntPtr h) { GetWindowRect(h, out var b); return b; }
        public static Box ScreenOf(IntPtr h) { var s = new Screen { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Screen)) }; GetMonitorInfo(MonitorFromWindow(h, 2), ref s); return s.All; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr MonitorFromRect(ref Box b, int f);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Going { public IntPtr H, After; public int X, Y, W, T; public uint F; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Limits { public Spot None, Max, At, Least, Most; }
        // Answers for a window that covers its whole screen: where it may go (0x46) and how large it may be (0x24)
        public static bool Whole(IntPtr h, int m, IntPtr l)
        {
            if (m == 0x24) { var s = ScreenOf(h); var x = System.Runtime.InteropServices.Marshal.PtrToStructure<Limits>(l); x.At = new Spot(); x.Max = x.Most = new Spot { X = s.R - s.L, Y = s.B - s.T }; System.Runtime.InteropServices.Marshal.StructureToPtr(x, l, false); return true; }
            var g = System.Runtime.InteropServices.Marshal.PtrToStructure<Going>(l); if ((g.F & 3) == 3 || g.X < -30000) return false;
            var to = new Box { L = g.X, T = g.Y, R = g.X + g.W, B = g.Y + g.T }; if ((g.F & 3) != 0) to = Place(h);
            var a = new Screen { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Screen)) }; if (!GetMonitorInfo(MonitorFromRect(ref to, 2), ref a)) return false;
            g.X = a.All.L; g.Y = a.All.T; g.W = a.All.R - a.All.L; g.T = a.All.B - a.All.T; g.F &= ~3u; System.Runtime.InteropServices.Marshal.StructureToPtr(g, l, false); return true;
        }
        public static void PlaceAt(IntPtr h, Box b) => SetWindowPos(h, IntPtr.Zero, b.L, b.T, b.R - b.L, b.B - b.T, 0x334);
        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("602D4995-B13A-429b-A66E-1935E44F4317"), System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface ITaskbar { void HrInit(); void AddTab(IntPtr h); void DeleteTab(IntPtr h); void ActivateTab(IntPtr h); void SetActiveAlt(IntPtr h); void MarkFullscreenWindow(IntPtr h, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool on); }
        static ITaskbar bar; static readonly System.Collections.Generic.HashSet<IntPtr> untitled = new System.Collections.Generic.HashSet<IntPtr>(); [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int SetWindowLong(IntPtr h, int i, int v);
        // Full screen: square corners, no border, and the taskbar steps back
        public static void Bare(IntPtr h, bool on)
        {
            // A maximized window with a title bar is never let over the taskbar. Without one it is, and nobody sees the difference as Frostfox draws its own.
            var style = GetWindowLong(h, -16); if (on && (style & 0x1000000) != 0) { SetWindowLong(h, -16, style & ~0xC00000); untitled.Add(h); } else if (!on && untitled.Remove(h)) SetWindowLong(h, -16, style | 0xC00000);
            int corner = on ? 1 : 0, line = -2; DwmSetWindowAttribute(h, 33, ref corner, 4); if (on) DwmSetWindowAttribute(h, 34, ref line, 4);
            try { if (bar == null) { bar = (ITaskbar)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("56FDF344-FD6D-11d0-958A-006097C9A090"))); bar.HrInit(); } bar.MarkFullscreenWindow(h, on); } catch (Exception e) { App.Log(e); }
        }
        // Windows sometimes misses that a window covers the screen and leaves the taskbar on top of it
        public static bool BarOver(IntPtr h)
        {
            if (!GetWindowRect(h, out var b)) return false; int x = (b.L + b.R) / 2, y = (b.T + b.B) / 2;
            foreach (var c in new[] { new Spot { X = x, Y = b.B - 2 }, new Spot { X = x, Y = b.T + 1 }, new Spot { X = b.L + 1, Y = y }, new Spot { X = b.R - 2, Y = y } })
            { var u = Under(c, IntPtr.Zero); if (u == h || u == IntPtr.Zero) continue; var n = new System.Text.StringBuilder(40); GetClassName(u, n, 40); if (n.ToString().EndsWith("TrayWnd")) return true; }
            return false;
        }
        public static void Remind(IntPtr h) { try { bar?.MarkFullscreenWindow(h, false); bar?.MarkFullscreenWindow(h, true); } catch (Exception e) { App.Log(e); } }
        [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)] static extern int GetClassName(IntPtr h, System.Text.StringBuilder s, int n);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        // Above everything, or back to normal and behind the window in front if that is another one
        public static void Top(IntPtr h, bool on) { var f = GetForegroundWindow(); SetWindowPos(h, on ? (IntPtr)(-1) : f != h && f != IntPtr.Zero && (GetWindowLong(f, -20) & 8) == 0 ? f : (IntPtr)(-2), 0, 0, 0, 0, 0x13); }
        // How far a maximized window hangs over the edges of its screen
        public static Thickness Overhang(IntPtr h, FrameworkElement e, double scale)
        {
            var s = new Screen { Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Screen)) }; if (e.ActualWidth < 1 || !GetMonitorInfo(MonitorFromWindow(h, 2), ref s)) return e.Margin;
            Point a = e.PointToScreen(new Point()), b = e.PointToScreen(new Point(e.ActualWidth, e.ActualHeight)); double Fix(double now, double over) => Math.Max(0, Math.Min(24, now + Math.Round(over) / scale));
            return new Thickness(Fix(e.Margin.Left, s.Work.L - a.X), Fix(e.Margin.Top, s.Work.T - a.Y), Fix(e.Margin.Right, b.X - s.Work.R), Fix(e.Margin.Bottom, b.Y - s.Work.B));
        }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Counters { public int Size, Faults; public UIntPtr PeakSet, Set, PeakPaged, Paged, PeakNon, Non, File, PeakFile, Private, PrivateSet; public ulong Shared; }
        [System.Runtime.InteropServices.DllImport("psapi.dll")] static extern bool GetProcessMemoryInfo(IntPtr h, ref Counters c, int size);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] public struct Spot { public int X, Y; }
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern void keybd_event(byte k, byte scan, uint flags, IntPtr extra);
        public static void Press(byte with, byte key) { keybd_event(with, 0, 0, IntPtr.Zero); keybd_event(key, 0, 0, IntPtr.Zero); keybd_event(key, 0, 2, IntPtr.Zero); keybd_event(with, 0, 2, IntPtr.Zero); }
        [System.Runtime.InteropServices.DllImport("user32.dll")] public static extern bool GetCursorPos(out Spot p);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int t, uint f);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr h, int m, IntPtr w, IntPtr l);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, int c);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern int GetWindowLong(IntPtr h, int i);
        public static void PlaceAt(IntPtr h, int x, int y) => SetWindowPos(h, IntPtr.Zero, x, y, 0, 0, 0x15);
        // Hands the window to Windows as if its title bar was grabbed, so snapping and other screens work as usual
        public static void Drag(IntPtr h, Spot c) { ReleaseCapture(); if (GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0) SendMessage(h, 0xA1, (IntPtr)2, (IntPtr)((c.Y << 16) | (c.X & 0xFFFF))); }
        // The topmost window at a spot, not counting one of them
        public static IntPtr Under(Spot c, IntPtr not) { for (var h = GetTopWindow(IntPtr.Zero); h != IntPtr.Zero; h = GetWindow(h, 2)) if (h != not && IsWindowVisible(h) && (GetWindowLong(h, -20) & 0x20) == 0 && GetWindowRect(h, out var b) && c.X >= b.L && c.X < b.R && c.Y >= b.T && c.Y < b.B) return h; return IntPtr.Zero; }
        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)] struct Ram { public int Size, Load; public ulong A, B, C, D, E, F, G; }
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref Ram r);
        public static int RamUsed() { var r = new Ram { Size = 64 }; return GlobalMemoryStatusEx(ref r) ? r.Load : 0; }
        public static long InRam(int id)
        {
            var h = OpenProcess(0x1000, false, id); if (h == IntPtr.Zero) return 0;
            try
            {
                var c = new Counters(); c.Size = System.Runtime.InteropServices.Marshal.SizeOf(typeof(Counters)); if (GetProcessMemoryInfo(h, ref c, c.Size)) return (long)c.PrivateSet;
                c.Size -= 16; return GetProcessMemoryInfo(h, ref c, c.Size) ? (long)c.Private : 0; // older Windows
            }
            finally { CloseHandle(h); }
        }
        [System.Runtime.InteropServices.DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int a, ref int v, int s);
    }
}
