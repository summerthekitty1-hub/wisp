using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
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

        public CoreWebView2 Core => View?.CoreWebView2;
        public bool Internal => Url.StartsWith("wisp:");
        public bool Active => MainWindow.Me.Current == this;
        public bool Fresh; // the engine is warmed up for this tab, but no page has opened yet
        public bool OnStart => Url.StartsWith(Pages.Start) && (View == null || Fresh);
        public string Host => Uri.TryCreate(Url, UriKind.Absolute, out var u) && u.Scheme.StartsWith("http") ? u.Host : null;
        void Tell() => Changed?.Invoke(this);

        public Task Ready() => making ?? (making = Make());

        async Task Make()
        {
            Fresh = Url.StartsWith(Pages.Start); await MainWindow.Me.Engined;
            var v = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, Look.PageColor.R, Look.PageColor.G, Look.PageColor.B), Visibility = Active && !Fresh ? Visibility.Visible : Visibility.Hidden };
            View = v; MainWindow.Me.Views.Children.Add(v);
            await v.EnsureCoreWebView2Async(Engine.Env);
            if (View != v) return;
            var c = v.CoreWebView2; var s = c.Settings;
            // The web engine quits when the last website closes, so set it up again each time
            Engine.Tune(); if (!Engine.Started) { Engine.Started = true; LoadExtensions(); }
            v.ZoomFactor = double.Parse(Store.Str("zoom").TrimEnd('%')) / 100;
            s.IsSwipeNavigationEnabled = false; c.IsMuted = Muted;
            c.AddWebResourceRequestedFilter("wisp://*", CoreWebView2WebResourceContext.All);
            c.WebResourceRequested += Pages.Serve;
            c.WebMessageReceived += (o, e) => { if (e.Source.StartsWith("wisp://")) Pages.Message(this, e.WebMessageAsJson); };
            c.NavigationStarting += Starting;
            c.SourceChanged += (o, e) => { Url = c.Source; if (Internal) Icon = null; Tell(); };
            c.DocumentTitleChanged += (o, e) => { Title = string.IsNullOrWhiteSpace(c.DocumentTitle) ? Url : c.DocumentTitle; if (!Internal) Store.Retitle(Title, Url); Tell(); };
            c.HistoryChanged += (o, e) => Tell();
            c.NavigationCompleted += Completed;
            c.FaviconChanged += async (o, e) => { try { using (var png = await c.GetFaviconAsync(CoreWebView2FaviconImageFormat.Png)) Icon = Pages.KeepIcon(Host, png); } catch { Icon = null; } Tell(); };
            c.IsDocumentPlayingAudioChanged += (o, e) => { Playing = c.IsDocumentPlayingAudio; Tell(); };
            c.ContainsFullScreenElementChanged += (o, e) => { if (Active) MainWindow.Me.FullScreen(c.ContainsFullScreenElement); };
            c.WindowCloseRequested += (o, e) => MainWindow.Me.Close(this);
            c.NewWindowRequested += NewWindow;
            c.PermissionRequested += Permission;
            c.DownloadStarting += (o, e) => Downloads.Begin(this, e);
            c.ProcessFailed += Failed;
            v.GotFocus += (o, e) => MainWindow.Me.CloseCards();
        }

        static async void LoadExtensions() { try { await Extensions.Start(); } catch (Exception e) { App.Log(e); } }

        public async void Go(string url)
        {
            try
            {
                ours = url.StartsWith("wisp:"); Url = url;
                if (OnStart) { Title = "New tab"; Icon = null; Tell(); return; }
                Fresh = false; Tell();
                await Ready(); if (Core == null) return;
                ours = url.StartsWith("wisp:"); Fresh = false; Core.Navigate(url); if (Active) View.Visibility = Visibility.Visible; Tell();
                if (Active && !url.StartsWith(Pages.Start)) MainWindow.Me.FocusPage(this);
            }
            catch (Exception e) { App.Log(e); }
        }
        // An address typed without http tries the secure version first
        public void GoTyped(string url, bool guessed) { tryPlain = guessed; Go(url); }

        void Starting(object o, CoreWebView2NavigationStartingEventArgs e)
        {
            // Websites can't open Wisp's own pages
            if (e.Uri.StartsWith("wisp:") && !ours && !Internal && e.NavigationKind != CoreWebView2NavigationKind.BackOrForward) { e.Cancel = true; return; }
            ours = false; Loading = true; Tell();
        }

        void Completed(object o, CoreWebView2NavigationCompletedEventArgs e)
        {
            Loading = false; Opened = DateTime.UtcNow;
            if (!e.IsSuccess && tryPlain && Url.StartsWith("https://") && (e.WebErrorStatus == CoreWebView2WebErrorStatus.CannotConnect || e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionReset || e.WebErrorStatus == CoreWebView2WebErrorStatus.Timeout || e.WebErrorStatus == CoreWebView2WebErrorStatus.ConnectionAborted))
            { tryPlain = false; Go("http://" + Url.Substring(8)); return; }
            tryPlain = false;
            if (e.IsSuccess && Url.StartsWith("http")) Store.Visited(Title, Url);
            Tell();
        }

        async void NewWindow(object o, CoreWebView2NewWindowRequestedEventArgs e)
        {
            e.Handled = true;
            if (!e.IsUserInitiated && Store.On("popups")) return;
            var wait = e.GetDeferral();
            try
            {
                var quiet = (Native.Held.HasFlag(ModifierKeys.Control) || Native.MiddleClicked()) && !Store.On("switchTo") && !Native.Held.HasFlag(ModifierKeys.Shift);
                var t = MainWindow.Me.Open(null, !quiet, this); t.Url = e.Uri; t.Title = e.Uri;
                await t.Ready(); e.NewWindow = t.Core;
            }
            catch (Exception x) { App.Log(x); }
            finally { wait.Complete(); }
        }

        void Permission(object o, CoreWebView2PermissionRequestedEventArgs e)
        {
            var k = e.PermissionKind;
            var rule = k == CoreWebView2PermissionKind.Camera || k == CoreWebView2PermissionKind.Microphone ? "camera" : k == CoreWebView2PermissionKind.Geolocation ? "location" : k == CoreWebView2PermissionKind.Notifications ? "notify" : null;
            if (rule != null && Store.Str(rule) == "Block") { e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; }
        }

        void Failed(object o, CoreWebView2ProcessFailedEventArgs e)
        {
            if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.RenderProcessExited || e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
                MainWindow.Me.Dispatcher.BeginInvoke(new Action(() => { Unload(); if (e.ProcessFailedKind == CoreWebView2ProcessFailedKind.BrowserProcessExited) MainWindow.Me.EngineDied(); else if (Active) Wake(); }));
        }

        public void Hide()
        {
            Left = DateTime.UtcNow;
            if (Fresh) Unload(); else if (View != null) { View.Visibility = Visibility.Hidden; if (Core != null) Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; }
        }

        public async void Wake()
        {
            try
            {
                if (View == null) { making = null; var url = Url; Asleep = false; Go(url); if (View != null) View.Visibility = Visibility.Visible; return; }
                if (!Fresh) View.Visibility = Visibility.Visible;
                await Ready();
                if (Core != null) { if (Core.IsSuspended) Core.Resume(); Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; }
                Asleep = false; Tell();
            }
            catch (Exception e) { App.Log(e); }
        }

        // Asks the page to hand back memory it isn't using right now
        public DateTime Opened = DateTime.MaxValue, Trimmed; public bool Trimming;
        public async Task Trim()
        {
            if (Core == null || Trimming || Loading) return; Trimming = true; Trimmed = DateTime.UtcNow;
            try { Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; await Task.Delay(1500); if (Active && Core != null && MainWindow.Me.WindowState != WindowState.Minimized) Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; }
            catch { }
            finally { Trimming = false; }
        }

        // Pointing at a tab that was let go of starts loading it, so it is nearly ready by the click
        public void Peek() { if (View == null && Asleep && !OnStart) { Asleep = false; Left = DateTime.UtcNow; Go(Url); } }

        // Pauses the page. "unload" lets go of it completely; it loads again when the tab is opened.
        public async Task Sleep(bool unload)
        {
            if (Core == null || Active || Downloading || Playing && Store.On("sound")) return;
            try
            {
                if (unload && !Loading)
                {
                    if (!Core.IsSuspended && await Core.ExecuteScriptAsync("[...document.querySelectorAll('input,textarea')].some(e=>!/^(hidden|submit|button|checkbox|radio)$/.test(e.type)&&e.value!==e.defaultValue)") == "true") return;
                    if (Active) return;
                    Unload(); Asleep = true; Tell(); return;
                }
                if (!Asleep && await Core.TrySuspendAsync()) { if (Active) { Core.Resume(); return; } Asleep = true; Tell(); }
            }
            catch { }
        }

        public void Unload()
        {
            var v = View; View = null; making = null; Fresh = false; Loading = Playing = false;
            if (v != null) { MainWindow.Me.Views.Children.Remove(v); v.Dispose(); }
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
