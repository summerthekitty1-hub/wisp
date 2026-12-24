using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Win32;
using I = Wisp.Look.Icons;

namespace Wisp
{
    partial class MainWindow : Window
    {
        // The window used last; there can be several, all sharing one engine
        public static MainWindow Me; public static readonly List<MainWindow> All = new List<MainWindow>(); public static IEnumerable<Tab> Every => All.SelectMany(w => w.Tabs);
        static Task starting; readonly bool extra;
        public readonly List<Tab> Tabs = new List<Tab>();
        readonly Stack<Store.OpenTab> closed = new Stack<Store.OpenTab>();
        public Tab Current;
        public readonly Grid Views = new Grid { ClipToBounds = true };

        readonly Grid root = new Grid(), content = new Grid();
        readonly Border topRow = new Border(), toolRow = new Border(), markRow = new Border(), sideCol = new Border();
        readonly TabStrip strip = new TabStrip();
        readonly StackPanel sideTabs = new StackPanel();
        readonly TextBox address = new TextBox { FontSize = 14 };
        readonly TextBlock hint = Look.Text("Search or type an address", 14, "Muted");
        readonly Button back, forward, reload, home, star, key, stream, menu, download, puzzle, addExt, min, max, shut;
        readonly StackPanel left = new StackPanel { Orientation = Orientation.Horizontal }, right = new StackPanel { Orientation = Orientation.Horizontal }, pins = new StackPanel { Orientation = Orientation.Horizontal }, captions = new StackPanel { Orientation = Orientation.Horizontal };
        readonly Border addressBox = new Border { CornerRadius = new CornerRadius(10), Height = 36 };
        readonly DispatcherTimer sleeper = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        readonly string[] startLinks;
        readonly List<Popup> cards = new List<Popup>();
        readonly Task engine; public Task Engined => engine;
        readonly StartPage startPage = new StartPage();
        bool typing, full, closing;
        WindowState before;

        bool Bar => Store.Str("layout") == "One bar";
        bool Side => Store.Str("layout") == "Side";

        public MainWindow(string[] links, bool another = false)
        {
            extra = another; if (Me == null) Me = this; All.Add(this); startLinks = links; engine = starting ?? (starting = Engine.Start()); if (!Store.Private && !extra) { Extensions.Preload(); Scripts.Load(); }
            Title = "Diglett"; FontFamily = App.Font; FontSize = 14; MinWidth = 480; MinHeight = 320; UseLayoutRounding = true;
            Icon = BitmapFrame.Create(new Uri("pack://application:,,,/Diglett;component/diglett.ico"));
            this.Res(BackgroundProperty, "Bar").Res(ForegroundProperty, "Ink");
            var spot = Store.Private || extra ? null : Store.Read<Store.Spot>("window.json");
            Width = Math.Min(1280, SystemParameters.WorkArea.Width * .9); Height = Math.Min(840, SystemParameters.WorkArea.Height * .9); WindowStartupLocation = WindowStartupLocation.CenterScreen;
            if (spot != null && spot.w > 300 && spot.x + 100 < SystemParameters.VirtualScreenLeft + SystemParameters.VirtualScreenWidth && spot.x + spot.w > SystemParameters.VirtualScreenLeft + 100 && spot.y >= SystemParameters.VirtualScreenTop - 10 && spot.y + 60 < SystemParameters.VirtualScreenTop + SystemParameters.VirtualScreenHeight)
            { WindowStartupLocation = WindowStartupLocation.Manual; Left = spot.x; Top = spot.y; Width = spot.w; Height = spot.h; if (spot.max) WindowState = WindowState.Maximized; }

            back = Look.Button(Look.Icon(I.Back), "Back (Alt+Left)", () => Current?.Core?.GoBack());
            forward = Look.Button(Look.Icon(I.Forward), "Forward (Alt+Right)", () => Current?.Core?.GoForward());
            reload = Look.Button(Look.Icon(I.Reload), "Reload (Ctrl+R)", Reload);
            home = Look.Button(Look.Icon(I.Home), "Start page", () => Current?.Go(Pages.Start));
            star = Look.Button(Look.Icon(I.Star, 16), "Bookmark this page (Ctrl+D)", Star, 30, 30);
            key = Look.Button(Look.Icon(I.Key, 17), "Fill in a saved login", LoginCard, 30, 30); key.Visibility = Visibility.Collapsed;
            stream = Look.Button(Look.Icon("M3 4h12v9H3zM7.6 6.4v4.2l3.6-2.1z", 17), "Play just the stream", JustStream, 30, 30); stream.Visibility = Visibility.Collapsed;
            puzzle = Look.Button(Look.Icon(I.Puzzle), "Extensions", ExtensionsCard);
            download = Look.Button(Look.Icon(I.Down), "Downloads (Ctrl+J)", () => OpenOwn("downloads")); download.Visibility = Visibility.Collapsed;
            menu = Look.Button(Look.Icon(I.Menu), "Menu", MenuCard);
            addExt = Look.Button(Look.Text("Add to Diglett", 14, "OnAccent"), "Add this extension to Diglett", async () => await AddExtension(Extensions.StoreId(Current?.Url), null), double.NaN, 34); addExt.Padding = new Thickness(12, 0, 12, 0); addExt.Margin = new Thickness(6, 0, 6, 0); addExt.SetResourceReference(BackgroundProperty, "Accent"); addExt.Visibility = Visibility.Collapsed;
            min = Look.Button(Look.Icon(I.Min, 10, null, 11), "Minimize", () => WindowState = WindowState.Minimized, 46, 36, "Caption");
            max = Look.Button(Look.Icon(I.Max, 10, null, 11), "Maximize", () => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized, 46, 36, "Caption");
            shut = Look.Button(Look.Icon(I.X, 10, null, 11), "Close", Close, 46, 36, "Caption"); shut.Tag = "close";
            foreach (var b in new[] { min, max, shut }) { b.Focusable = false; captions.Children.Add(b); }
            foreach (var b in new[] { back, forward, reload, home }) left.Children.Add(b);
            foreach (var b in new UIElement[] { addExt, pins, puzzle, download, menu }) right.Children.Add(b);
            left.VerticalAlignment = right.VerticalAlignment = pins.VerticalAlignment = VerticalAlignment.Center; captions.VerticalAlignment = VerticalAlignment.Top;

            address.SetResourceReference(StyleProperty, "Plain"); AutomationProperties.SetName(address, "Search or type an address");
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0);
            address.TextChanged += (s, e) => { hint.Visibility = address.Text == "" ? Visibility.Visible : Visibility.Collapsed; if (typing) { var k = Match(); Suggest(k); if (address.Text != "") Warm(); if (k != null) Finish(k); if (address.Text.Trim().Length > 2 && address.Text.IndexOf('.') < 0 && address.Text.IndexOf(':') < 0) Current?.Greet(Finder[0]); } };
            address.PreviewMouseLeftButtonDown += (s, e) => { if (!address.IsKeyboardFocusWithin) { address.Focus(); e.Handled = true; } };
            address.GotKeyboardFocus += (s, e) => { CloseCards(); if (Current != null) address.Text = Shown(Current.Url, true); address.SelectAll(); typing = true; was = ""; };
            address.LostKeyboardFocus += (s, e) => { typing = false; HideTips(); ShowAddress(); };
            address.PreviewKeyDown += AddressKey;

            for (var i = 0; i < 4; i++) root.RowDefinitions.Add(new RowDefinition { Height = i == 3 ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            Grid.SetRow(toolRow, 1); Grid.SetRow(markRow, 2); Grid.SetRow(content, 3);
            foreach (var e in new UIElement[] { topRow, toolRow, markRow, content }) root.Children.Add(e);
            content.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); content.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(Views, 1); Views.Res(Panel.BackgroundProperty, "Page"); content.Children.Add(sideCol); content.Children.Add(Views); Grid.SetColumn(startPage, 1); content.Children.Add(startPage); startPage.Go += q => Navigate(q); markRow.SizeChanged += (s, e) => { if (e.WidthChanged) FitBar(); }; startPage.Typing += () => { Warm(); if (startPage.Typed.Trim().Length > 2 && startPage.Typed.IndexOf('.') < 0) Current?.Greet(Finder[0]); }; startPage.Near += u => { Warm(); Current?.Guess(u); };
            toolRow.Res(Border.BackgroundProperty, "Page"); markRow.Res(Border.BackgroundProperty, "Page"); topRow.Background = Brushes.Transparent;
            Content = root;

            Chrome(); Arrange(); ExtensionButtons();
            Store.Changed += SettingChanged; Extensions.Changed += Changed;
            SystemEvents.UserPreferenceChanged += Theme;
            sleeper.Tick += async (s, e) => await SleepOld(); sleeper.Start();
            sleeper.Tick += (s, e) => RestCaret(); StateChanged += (s, e) => { Current?.Seen(); Maximized(); }; SizeChanged += (s, e) => Edges(); PreviewKeyDown += Keys; ComponentDispatcher.ThreadPreprocessMessage += RawKeys; Loaded += async (s, e) => await Begin(); Closing += Leaving;
            Deactivated += (s, e) => { away = DateTime.UtcNow; CloseCards(); Play.Balance(); }; Activated += (s, e) => { Me = this; WarmSoon(); Play.Balance(); };
        }

        void Theme(object s, UserPreferenceChangedEventArgs e) { if (e.Category == UserPreferenceCategory.General) Dispatcher.BeginInvoke(new Action(() => { if (Store.Str("theme") == "Match Windows") SettingChanged("theme"); })); }

        void Chrome()
        {
            // A little glass stays, otherwise a maximized window gets cut off where the taskbar starts
            if (full) { WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0, 0, 0, 1), NonClientFrameEdges = NonClientFrameEdges.None, ResizeBorderThickness = new Thickness(0), UseAeroCaptionButtons = false }); return; }
            WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = Store.Str("size") == "Compact" ? 42 : 50, CornerRadius = new CornerRadius(0), GlassFrameThickness = new Thickness(0, 0, 0, 1), NonClientFrameEdges = NonClientFrameEdges.Left | NonClientFrameEdges.Right | NonClientFrameEdges.Bottom, ResizeBorderThickness = new Thickness(6), UseAeroCaptionButtons = false });
        }

        protected override void OnSourceInitialized(EventArgs e) { base.OnSourceInitialized(e); HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(Sized); Frame(); Maximized(); }
        // Windows keeps a maximized window to the space beside the taskbar unless it is told otherwise
        IntPtr Sized(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done) { if (full && (m == 0x46 || m == 0x24)) done = Native.Whole(h, m, l); return IntPtr.Zero; }
        void Frame()
        {
            var h = new WindowInteropHelper(this).Handle; if (h == IntPtr.Zero) return;
            var dark = Look.Dark ? 1 : 0; Native.DwmSetWindowAttribute(h, 20, ref dark, 4);
            var c = full ? -2 : Look.Dark ? 0x342D29 : 0xCFC7C2; Native.DwmSetWindowAttribute(h, 34, ref c, 4);
        }
        int edging;
        async void Edges()
        {
            // Windows settles a maximized window's size in a few steps
            var run = ++edging;
            foreach (var wait in new[] { 1, 100, 150, 400 })
            {
                await Task.Delay(wait); if (run != edging) return; root.UpdateLayout(); var m = WindowState == WindowState.Maximized && !full ? Native.Overhang(new WindowInteropHelper(this).Handle, root, VisualTreeHelper.GetDpi(this).DpiScaleX) : new Thickness();
                if (root.Margin != m) root.Margin = m;
            }
        }
        void Maximized()
        {
            if (full && WindowState != WindowState.Minimized) { var h = new WindowInteropHelper(this).Handle; if (!Native.Fills(h)) Native.PlaceAt(h, Native.ScreenOf(h)); } // back from the taskbar
            Edges();
            max.Content = Look.Icon(WindowState == WindowState.Maximized ? I.Restore : I.Max, 10, null, 11);
        }

        // A blinking text cursor keeps the window drawing all the time. Like elsewhere in Windows, it stops blinking when nobody has typed for a while; the next key starts it again.
        static void RestCaret()
        {
            if (!(Keyboard.FocusedElement is TextBox box) || Native.IdleSeconds() < 5) return;
            try
            {
                const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public;
                var selection = typeof(System.Windows.Controls.Primitives.TextBoxBase).GetProperty("TextSelectionInternal", any)?.GetValue(box); if (selection == null) return;
                var caret = selection.GetType().GetField("_caretElement", any)?.GetValue(selection); caret?.GetType().GetMethod("SetBlinking", any)?.Invoke(caret, new object[] { false });
            }
            catch { }
        }

        async Task Begin()
        {
            if (extra) { DownloadsChanged(); if (Tabs.Count == 0) Open(Pages.Start, true, null); return; }
            var old = Store.Private ? null : Store.Read<List<Store.OpenTab>>("tabs.json"); if (old != null) foreach (var o in old) if (o.url?.StartsWith("wisp:") == true) o.url = "diglett:" + o.url.Substring(5); // from before the new name
            if (startLinks.Length > 0) OpenLinks(startLinks);
            else if (Store.Str("open") == "Last tabs" && old != null && old.Count > 0)
            {
                foreach (var o in old) Add(new Tab { Title = o.title, Url = o.url, Asleep = !o.active, Icon = Pages.SavedIcon(o.url) }, Tabs.Count);
                Show(Tabs[Math.Max(0, old.FindIndex(o => o.active))]);
            }
            else Open(Pages.Start, true, null);
            try { await engine; }
            catch (Exception e) { App.Log(e); Look.Ask(this, "Diglett couldn't start its web engine", e.Message, "Close", null); Application.Current.Shutdown(); return; }
#if SELFTEST
            if (Environment.GetEnvironmentVariable("WISP_TEST") is string to && !Store.Private) _ = Check(to);
#endif
            MarkIcons(); await Task.Delay(20000); await Extensions.CheckUpdates(); await Scripts.CheckUpdates();
        }
        public void OpenLinks(string[] links)
        {
            if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal; Activate();
            foreach (var l in links) Open(File.Exists(l) ? new Uri(Path.GetFullPath(l)).AbsoluteUri : Address(l, out _), true, null);
        }
        public void EngineDied()
        {
            if (!Engine.Started) return; foreach (var t in Every) { t.Unload(); t.Asleep = !t.Active; }
            Engine.Started = false; Dispatcher.BeginInvoke(new Action(async () => { try { await Engine.Start(); foreach (var w in All.ToList()) w.Current?.Wake(); } catch (Exception e) { App.Log(e); } }));
        }

        // ---------- tabs ----------
        public Tab Open(string url, bool front, Tab from)
        {
            var t = new Tab(); var at = from != null && Tabs.Contains(from) && (url == null || Store.On("nextTo")) ? Tabs.IndexOf(from) + 1 : Tabs.Count;
            if (url != null) t.Url = url;
            Add(t, at); if (front) Show(t);
            if (url != null) t.Go(url);
            if (front && url == Pages.Start) FocusAddress();
            return t;
        }
        public async void FocusPage(Tab t)
        {
            for (var i = 0; i < 20 && t.View == null; i++) await Task.Delay(50);
            if (t != Current || t.View == null || !IsActive) return;
            // Sometimes the focus gets stuck on the empty frame around a page. Try until the page itself has it.
            var h = new WindowInteropHelper(this).Handle;
            for (var i = 0; i < 8 && t == Current && t.View != null && IsActive && !address.IsKeyboardFocusWithin | i == 0; i++)
            {
                if (i > 0 && Native.GetFocus() == IntPtr.Zero) return;
                Native.SetFocus(h); Keyboard.ClearFocus(); t.View.Focus(); await Task.Delay(80);
            }
        }
        // Web pages keep the real keyboard focus for a moment while they open or hide, so take it back until it sticks
        async void FocusAddress()
        {
            var h = new WindowInteropHelper(this).Handle; address.Focus(); if (!typing && Current != null) { address.Text = Shown(Current.Url, true); was = ""; typing = true; } address.SelectAll();
            for (var i = 0; i < 25 && IsActive && (i < 3 || address.IsKeyboardFocusWithin); i++) { if (Native.GetFocus() != h) { Native.SetFocus(h); if (!address.IsKeyboardFocusWithin) address.Focus(); } await Task.Delay(60); }
        }
        void Add(Tab t, int at) { t.Win = this; Tabs.Insert(at, t); t.Changed += TabChanged; Draw(); }

        public void Show(Tab t)
        {
            if (t == null) return;
            var old = Current; Current = t; if (old != null && old != t) old.Hide();
            if (pageFull && old != t) FullScreen(t.Core?.ContainsFullScreenElement == true);
            CloseCards(); if (t.View != null || t.Asleep || t.Gone) t.Wake();
            typing = false; Draw(); Update();
            if (t.OnStart) { FocusAddress(); WarmSoon(); } else if (t.View != null || t.Asleep) FocusPage(t);
        }

        public void Close(Tab t)
        {
            var i = Tabs.IndexOf(t); if (i < 0) return;
            if (!Store.Private && !t.Url.StartsWith(Pages.Start)) closed.Push(new Store.OpenTab { title = t.Title, url = t.Url });
            Tabs.RemoveAt(i); t.Changed -= TabChanged; t.Unload();
            if (Tabs.Count == 0) { Current = null; Close(); return; }
            if (Current == t) { Current = null; Show(Tabs[Math.Min(i, Tabs.Count - 1)]); } else Draw();
        }
        // ---------- several windows ----------
        void NewWindow() { CloseCards(); new MainWindow(new string[0], true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = Left + 40, Top = Top + 40 }.Show(); }
        // Moves a tab here from another window, page and all
        void Take(Tab t, int at)
        {
            var from = t.Win; if (from == this) return; var i = from.Tabs.IndexOf(t); var was = from.Current == t;
            from.CloseCards(); from.Tabs.Remove(t); t.Changed -= from.TabChanged; if (was) from.Current = null; t.Move(this);
            Add(t, Math.Max(0, Math.Min(at, Tabs.Count))); Show(t);
            if (from.Tabs.Count == 0) { from.closing = true; from.Gone(); from.Close(); } else if (was) from.Show(from.Tabs[Math.Min(i, from.Tabs.Count - 1)]); else from.Draw();
        }
        void Gone() { sleeper.Stop(); SystemEvents.UserPreferenceChanged -= Theme; Store.Changed -= SettingChanged; Extensions.Changed -= Changed; ComponentDispatcher.ThreadPreprocessMessage -= RawKeys; All.Remove(this); if (Me == this && All.Count > 0) Me = All.Last(); }
        void Changed() { ExtensionButtons(); Pages.Refresh(); }
        // The tab left the row of tabs: it gets a window of its own that follows the mouse, on any screen, and joins another window when it is let go of over its tabs
        void Pull(Tab t)
        {
            Drop(); var w = this; Native.GetCursorPos(out var c); var size = WindowState == WindowState.Maximized ? RestoreBounds.Size : new Size(ActualWidth, ActualHeight);
            if (Tabs.Count > 1)
            {
                w = new MainWindow(new string[0], true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = Left, Top = Top, Width = Math.Max(MinWidth, size.Width), Height = Math.Max(MinHeight, size.Height), ShowActivated = true };
                var h0 = new WindowInteropHelper(w).EnsureHandle(); Native.PlaceAt(h0, c.X - 120, c.Y - 24); w.Take(t, 0); w.Show(); w.Activate(); Native.PlaceAt(h0, c.X - 120, c.Y - 24);
            }
            var h = new WindowInteropHelper(w).Handle; Native.Drag(h, c); // comes back when the mouse button is let go
            Native.GetCursorPos(out c); var over = All.Where(x => x != w && x.WindowState != WindowState.Minimized && x.IsVisible).FirstOrDefault(x => x.OverTabs(c, out _) && Native.Under(c, h) == new WindowInteropHelper(x).Handle);
            if (over != null && w.Tabs.Count == 1) { over.OverTabs(c, out var at); var moving = w.Tabs[0]; over.Take(moving, at); over.Activate(); }
        }
        bool OverTabs(Native.Spot c, out int at)
        {
            at = Tabs.Count; try
            {
                var list = Side ? (FrameworkElement)sideCol : topRow; if (!list.IsVisible) return false; var p = list.PointFromScreen(new Point(c.X, c.Y)); if (p.X < 0 || p.Y < 0 || p.X > list.ActualWidth || p.Y > list.ActualHeight) return false;
                var row = Side ? (Panel)sideTabs : strip; for (var i = 0; i < Tabs.Count && i < row.Children.Count; i++) { var el = (FrameworkElement)row.Children[i]; var q = el.PointFromScreen(new Point(c.X, c.Y)); if (Side ? q.Y < el.ActualHeight / 2 : q.X < el.ActualWidth / 2) { at = i; break; } }
                return true;
            }
            catch { return false; }
        }

        void CloseMany(List<Tab> list) { if (list.Count > 1 && Store.On("warn") && !Look.Ask(this, "Close " + list.Count + " tabs?", "You can bring them back one at a time with Ctrl+Shift+T.", "Close tabs")) return; foreach (var t in list) Close(t); }
        void Reopen() { if (closed.Count > 0) Open(closed.Pop().url, true, null); }
        void Step(int by) { if (Tabs.Count > 1) Show(Tabs[(Tabs.IndexOf(Current) + by + Tabs.Count) % Tabs.Count]); }

        async Task SleepOld()
        {
            if (Current?.Fresh == true && Current.Core != null && address.Text == "" && startPage.Typed == "" && ((DateTime.UtcNow - warmed).TotalSeconds > 60 || Current.Unwanted)) Current.Unload();
            var others = Tabs.Where(x => x != Current && x.View != null).OrderBy(x => x.Left).ToList();
            if (!IsActive) Play.Balance(); if (Me == this) await Engine.Clean(); if (Current != null && others.Count > 0) await Current.Watch();
            if (Store.On("sleep"))
            {
                var s = Store.Str("sleepAfter"); var minutes = s.StartsWith("1 h") ? 60 : int.Parse(s.Split(' ')[0]);
                foreach (var t in others) if ((DateTime.UtcNow - t.Left).TotalMinutes >= minutes) await t.Sleep();
            }
            // Over the limit: let go of tabs that haven't been used for a while, longest first. That really frees their memory, where pausing them would have Windows write it to the disk.
            // They keep their picture and place, and load again when pointed at.
            if (!int.TryParse(Store.Str("limit").Split(' ')[0], out var limit)) { Heavy = false; return; }
            var tight = Native.RamUsed() > 88; var wait = tight ? 30 : All.Any(w => w.Current?.Lively == true) ? 60 : 120; var most = Math.Max(300, limit); Heavy = Engine.Memory() >> 20 > most * 2 / 3;
            foreach (var t in others) { if (Engine.Memory() >> 20 <= most && !tight) break; if (t.Loading || (DateTime.UtcNow - t.Left).TotalSeconds < wait) continue; await t.Sleep(); if (t.View == null) await Task.Delay(400); }
        }
        // Tabs may have to be let go of, so they get a picture to show when they come back
        public bool Heavy;

        DateTime away = DateTime.UtcNow;
        // Typing is a sign that a website is next, so the web engine gets a head start
        DateTime warmed;
        void Warm() { if (Current != null && Current.OnStart && Current.View == null) { warmed = DateTime.UtcNow; _ = Current.Ready(); } }

        // An empty tab gets its engine right away, so the first website opens without waiting for it. It is let go of again if nothing happens.
        async void WarmSoon() { var t = Current; if (!Store.On("early")) return; await Task.Delay(120); if (t == Current && IsActive) Warm(); }

        void TabChanged(Tab t) { Draw(); if (t == Current) Update(); }

        bool queued;
        void Draw() { if (queued) return; queued = true; Dispatcher.BeginInvoke(new Action(() => { queued = false; DrawNow(); }), DispatcherPriority.Render); }
        void DrawNow()
        {
            // Only tabs that changed are drawn again
            var list = new List<UIElement>(); foreach (var gone in drawn.Keys.Where(k => !Tabs.Contains(k)).ToList()) drawn.Remove(gone);
            foreach (var t in Tabs)
            {
                FrameworkElement e; var on = t == Current;
                if (on && Bar) { drawn.Remove(t); e = barTab ?? (barTab = BarTab()); }
                else
                {
                    var key = string.Join("|", on, Side, Store.Str("size"), t.Title, t.Internal ? t.Url : t.Host, t.Icon?.GetHashCode(), t.Loading, t.Asleep, t.Playing, t.Muted);
                    if (!drawn.TryGetValue(t, out var was) || was.Key != key) drawn[t] = was = new KeyValuePair<string, FrameworkElement>(key, TabItem(t));
                    e = was.Value;
                }
                list.Add(e); if (on) strip.Current = e;
            }
            if (plus == null) { plus = Look.Button(Side ? SideNew() : (object)Look.Icon(I.Plus), "New tab (Ctrl+T)", () => Open(Pages.Start, true, null), Side ? double.NaN : 36, Side ? 40 : 36); if (Side) { plus.HorizontalContentAlignment = HorizontalAlignment.Left; plus.Padding = new Thickness(10, 0, 0, 0); } }
            list.Add(plus); var row = Side ? (Panel)sideTabs : strip;
            for (var i = row.Children.Count - 1; i >= 0; i--) if (!list.Contains(row.Children[i])) row.Children.RemoveAt(i);
            for (var i = 0; i < list.Count; i++)
                if (i >= row.Children.Count || row.Children[i] != list[i]) { if (row.Children.Contains(list[i])) row.Children.Remove(list[i]); row.Children.Insert(i, list[i]); }
            strip.Wide = Bar; strip.InvalidateMeasure();
            Title = Current == null ? "Diglett" : Current.Title + " - Diglett";
        }
        readonly Dictionary<Tab, KeyValuePair<string, FrameworkElement>> drawn = new Dictionary<Tab, KeyValuePair<string, FrameworkElement>>(); FrameworkElement barTab; Button plus;
        object SideNew() { var s = new StackPanel { Orientation = Orientation.Horizontal }; s.Children.Add(Look.Icon(I.Plus)); var t = Look.Text("New tab", 14, "Muted"); t.Margin = new Thickness(10, 0, 0, 0); s.Children.Add(t); return s; }

        FrameworkElement Face(Tab t)
        {
            if (t.Icon != null) return new Image { Source = t.Icon, Width = 16, Height = 16 };
            var own = t.Internal; var name = own ? (t.Url.StartsWith(Pages.Start) ? "+" : t.Title) : t.Host ?? t.Title; name = Regex.Replace(name ?? "", "^www\\.", "");
            var l = Look.Text(name == "" ? "?" : name.Substring(0, 1).ToUpperInvariant(), 11, "Ink", FontWeights.SemiBold); l.Foreground = Brushes.White; l.HorizontalAlignment = HorizontalAlignment.Center;
            var colors = new[] { "#A3385F", "#B24A2C", "#2F6BB0", "#6A4FB3", "#1F7A5A" };
            return new Border { Width = 18, Height = 18, CornerRadius = new CornerRadius(5), Background = new SolidColorBrush(Look.Hex(own ? "#5F737D" : colors[name.Sum(c => c) % 5])), Child = l };
        }

        FrameworkElement TabItem(Tab t)
        {
            var on = t == Current; var g = new DockPanel { Margin = new Thickness(12, 0, 6, 0), LastChildFill = true };
            var face = Face(t); face.Margin = new Thickness(0, 0, 10, 0); face.Opacity = t.Loading ? .45 : 1; g.Children.Add(face);
            var x = Look.Button(Look.Icon(I.Close, 11, null, 12), "Close tab (Ctrl+W)", () => Close(t), 24, 24); DockPanel.SetDock(x, Dock.Right); g.Children.Add(x);
            x.Visibility = on ? Visibility.Visible : Visibility.Collapsed; x.Focusable = false;
            if (t.Playing || t.Muted) { var s = Look.Button(Look.Icon(t.Muted ? I.Mute : I.Sound, 15), t.Muted ? "Unmute tab" : "Mute tab", () => Mute(t), 24, 24); s.Focusable = false; DockPanel.SetDock(s, Dock.Right); g.Children.Add(s); }
            g.Children.Add(Look.Text(t.Internal && t.Url.StartsWith(Pages.Start) ? "New tab" : t.Title));
            var b = new Border { Height = Side ? 40 : Store.Str("size") == "Compact" ? 32 : 38, CornerRadius = new CornerRadius(10), Child = g, Opacity = t.Asleep ? .7 : 1, ToolTip = t.Asleep ? t.Title + "\nAsleep to save memory" : t.Title, Margin = new Thickness(0, 0, 0, Side ? 4 : 0) };
            if (on) b.SetResourceReference(Border.BackgroundProperty, "Page"); else b.Background = Brushes.Transparent;
            DispatcherTimer peek = null; b.MouseLeave += (s, e) => peek?.Stop();
            if (t.Asleep) b.MouseEnter += (s, e) => { peek = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) }; peek.Tick += (o, a) => { peek.Stop(); t.Peek(); }; peek.Start(); };
            b.MouseEnter += (s, e) => { x.Visibility = Visibility.Visible; if (!on) b.SetResourceReference(Border.BackgroundProperty, "Hover"); };
            b.MouseLeave += (s, e) => { if (!on) x.Visibility = Visibility.Collapsed; if (!on) b.Background = Brushes.Transparent; };
            AutomationProperties.SetName(b, t.Title); Handle(b, t); return b;
        }

        FrameworkElement BarTab()
        {
            var g = new DockPanel(); var b = new Border { Height = Store.Str("size") == "Compact" ? 34 : 38, Child = g };
            if (addressBox.Parent is Panel p) p.Children.Remove(addressBox);
            addressBox.Margin = new Thickness(0); addressBox.MaxWidth = double.PositiveInfinity; g.Children.Add(addressBox); WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.MouseDown += (s, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; Close(Current); } };
            return b;
        }

        Tab dragged; Point grab; bool dragging;
        void Handle(Border b, Tab t)
        {
            WindowChrome.SetIsHitTestVisibleInChrome(b, true);
            b.MouseDown += (s, e) =>
            {
                e.Handled = true;
                if (e.ChangedButton == MouseButton.Left) { dragged = t; dragging = false; grab = e.GetPosition(root); if (t != Current) Show(t); root.CaptureMouse(); }
                else if (e.ChangedButton == MouseButton.Middle) Close(t);
                else if (e.ChangedButton == MouseButton.Right) TabCard(b, t);
            };
        }
        protected override void OnPreviewMouseMove(MouseEventArgs e)
        {
            base.OnPreviewMouseMove(e); if (dragged == null) return;
            if (e.LeftButton != MouseButtonState.Pressed) { Drop(); return; }
            var p = e.GetPosition(root); if (!dragging && (p - grab).Length < 8) return; dragging = true;
            var place = Side ? (FrameworkElement)sideCol : topRow; var q = e.GetPosition(place); if (q.X < -30 || q.Y < -30 || q.X > place.ActualWidth + 30 || q.Y > place.ActualHeight + 30) { Pull(dragged); return; }
            var list = Side ? (Panel)sideTabs : strip; var at = e.GetPosition(list); var i = Tabs.IndexOf(dragged); if (i < 0) { Drop(); return; }
            for (var n = 0; n < Tabs.Count && n < list.Children.Count; n++)
            {
                if (n == i) continue;
                var el = (FrameworkElement)list.Children[n]; var o = el.TranslatePoint(new Point(), list); var half = Side ? o.Y + el.ActualHeight / 2 : o.X + el.ActualWidth / 2; var v = Side ? at.Y : at.X;
                if (n > i && v > half || n < i && v < half) { Tabs.RemoveAt(i); Tabs.Insert(n, dragged); Draw(); break; }
            }
        }
        protected override void OnPreviewMouseUp(MouseButtonEventArgs e) { base.OnPreviewMouseUp(e); if (dragged != null) Drop(); }
        void Drop() { dragged = null; dragging = false; root.ReleaseMouseCapture(); }
        void Mute(Tab t) { t.Muted = !t.Muted; if (t.Core != null) t.Core.IsMuted = t.Muted; Draw(); }

        // ---------- layout ----------
        void Arrange()
        {
            var small = Store.Str("size") == "Compact"; double h1 = small ? 42 : 50, h2 = small ? 42 : 48;
            foreach (var e in new FrameworkElement[] { left, right, captions, addressBox, strip, sideTabs, star, key, stream, address, hint }) Free(e);
            strip.Children.Clear(); sideTabs.Children.Clear(); drawn.Clear(); barTab = null; plus = null;
            var box = new DockPanel { Margin = new Thickness(12, 0, 3, 0) }; DockPanel.SetDock(star, Dock.Right); DockPanel.SetDock(key, Dock.Right); DockPanel.SetDock(stream, Dock.Right); box.Children.Add(star); box.Children.Add(key); box.Children.Add(stream); var mid = new Grid(); mid.Children.Add(hint); mid.Children.Add(address); box.Children.Add(mid); addressBox.Child = box;
            addressBox.Height = small ? 32 : Bar ? 38 : 36; addressBox.SetResourceReference(Border.BackgroundProperty, Bar || Side ? "Field" : "Soft"); WindowChrome.SetIsHitTestVisibleInChrome(addressBox, true);
            var top = new DockPanel { Height = h1, LastChildFill = true }; DockPanel.SetDock(captions, Dock.Right); top.Children.Add(captions);
            if (Store.Private) { var p = Look.Text("Private", 13, "Accent", FontWeights.SemiBold); p.Margin = new Thickness(16, 0, 8, 0); DockPanel.SetDock(p, Dock.Left); top.Children.Add(p); }
            strip.Margin = new Thickness(8, 0, 40, 0); toolRow.CornerRadius = new CornerRadius(12, 12, 0, 0);
            if (Bar || Side)
            {
                left.Margin = new Thickness(8, 0, 4, 0); right.Margin = new Thickness(4, 0, 4, 0); DockPanel.SetDock(left, Dock.Left); DockPanel.SetDock(right, Dock.Right); top.Children.Add(left); top.Children.Add(right);
                if (Bar) { strip.Margin = new Thickness(0, 0, 8, 0); top.Children.Add(strip); }
                else { addressBox.MaxWidth = 720; addressBox.Margin = new Thickness(12, 0, 12, 0); top.Children.Add(addressBox); }
                toolRow.Visibility = Visibility.Collapsed;
            }
            else
            {
                top.Children.Add(strip); var bar = new DockPanel { Height = h2, Margin = new Thickness(8, 0, 8, 0) };
                left.Margin = right.Margin = new Thickness(0); DockPanel.SetDock(left, Dock.Left); DockPanel.SetDock(right, Dock.Right); bar.Children.Add(left); bar.Children.Add(right);
                addressBox.MaxWidth = 860; addressBox.Margin = new Thickness(12, 0, 12, 0); bar.Children.Add(addressBox); toolRow.Child = bar; toolRow.Visibility = Visibility.Visible;
            }
            topRow.Child = top;
            sideCol.Visibility = Side ? Visibility.Visible : Visibility.Collapsed;
            if (Side) { sideCol.Width = 220; sideCol.Padding = new Thickness(8, 2, 8, 8); sideCol.Child = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = sideTabs }; }
            home.Visibility = Store.On("homeBtn") ? Visibility.Visible : Visibility.Collapsed;
            if (full) topRow.Visibility = toolRow.Visibility = sideCol.Visibility = Visibility.Collapsed;
            MarksBar(); Draw(); Update();
        }
        static void Free(FrameworkElement e)
        {
            if (e.Parent is Panel p) p.Children.Remove(e); else if (e.Parent is Decorator d) d.Child = null; else if (e.Parent is ContentControl c) c.Content = null;
        }

        void SettingChanged(string key)
        {
            try
            {
                if (key == "theme" || key == "accent" || key == "*") { Look.Apply(); Frame(); foreach (var t in Tabs) if (t.View != null) t.View.DefaultBackgroundColor = System.Drawing.Color.FromArgb(255, Look.PageColor.R, Look.PageColor.G, Look.PageColor.B); }
                if (key == "layout" || key == "size" || key == "homeBtn" || key == "*") { Chrome(); Arrange(); }
                if (key == "marks" || key == "bookmarks" || key == "markIcons") MarksBar(); if (startPage.IsVisible) startPage.Fill();
                if (key == "zoom" || key == "*") foreach (var t in Tabs) if (t.Core != null) t.View.ZoomFactor = double.Parse(Store.Str("zoom").TrimEnd('%')) / 100;
                Engine.Tune(); Update(); Pages.Refresh();
            }
            catch (Exception e) { App.Log(e); }
        }

        void Update()
        {
            var t = Current; var c = t?.Core;
            try { back.IsEnabled = c?.CanGoBack == true; forward.IsEnabled = c?.CanGoForward == true; } catch { }
            var icon = t?.Loading == true ? I.Stop : I.Reload; if (!Equals(reload.Tag, icon)) { reload.Tag = icon; reload.Content = Look.Icon(icon); }
            if (!address.IsKeyboardFocusWithin) ShowAddress();
            key.Visibility = t != null && !t.Internal && Passwords.For(t.Url).Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            stream.Visibility = OtherStream(t?.Url) != null ? Visibility.Visible : Visibility.Collapsed; stream.ToolTip = t?.Host == "player.twitch.tv" ? "Back to the whole page" : "Play just the stream (much less memory, no chat)";
            startPage.Visibility = t != null && t.OnStart ? Visibility.Visible : Visibility.Collapsed;
            var marked = t != null && Store.IsMarked(t.Url); star.Visibility = t == null || t.Internal ? Visibility.Collapsed : Visibility.Visible;
            star.SetResourceReference(ForegroundProperty, marked ? "Accent" : "Muted"); if (((Viewbox)star.Content).Child is Canvas cv && cv.Children[0] is System.Windows.Shapes.Path sp) { if (marked) sp.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "Accent"); else sp.Fill = null; }
            addExt.Visibility = !Store.Private && Extensions.StoreId(t?.Url) is string id && Extensions.All.All(x => x.Id != id) ? Visibility.Visible : Visibility.Collapsed;
        }

        static string Shown(string url, bool whole) => url.StartsWith(Pages.Start) ? "" : url.StartsWith("diglett://") ? "diglett:" + Regex.Replace(url.Substring(10), "/?(#.*)?$", "") : whole ? url : Regex.Replace(url, "^https://(www\\.)?|/$", "");
        void ShowAddress() { typing = false; address.Text = Current == null ? "" : Shown(Current.Url, false); address.CaretIndex = 0; address.ScrollToHome(); }

        // Full screen has two reasons: F11, and a page showing something (such as a video) on the whole screen
        bool keyFull, pageFull; Native.Box small; Thickness hang;
        public void FullScreen(bool on) { pageFull = on; Cover(pageFull || keyFull); }
        void KeyFull()
        {
            if (!full) { keyFull = true; Cover(true); return; }
            var page = pageFull; keyFull = pageFull = false; Cover(false); if (page && Current?.Core != null) _ = Current.Core.ExecuteScriptAsync("document.exitFullscreen&&document.exitFullscreen()");
        }
        // The window goes from its place to the whole screen and back in one step. Changing its state or style instead makes Windows animate it through other sizes.
        void Cover(bool on)
        {
            if (on == full) return; var h = new WindowInteropHelper(this).Handle; if (h == IntPtr.Zero) return; full = on;
            if (on)
            {
                before = WindowState; small = Native.Place(h); hang = root.Margin; root.Margin = new Thickness(); topRow.Visibility = toolRow.Visibility = markRow.Visibility = sideCol.Visibility = Visibility.Collapsed;
                Chrome(); Native.Bare(h, true); Native.PlaceAt(h, Native.ScreenOf(h));
            }
            else
            {
                topRow.Visibility = Visibility.Visible; toolRow.Visibility = Bar || Side ? Visibility.Collapsed : Visibility.Visible; sideCol.Visibility = Side ? Visibility.Visible : Visibility.Collapsed; MarksBar();
                Chrome(); Native.Bare(h, false); Frame(); if (WindowState == before) { root.Margin = hang; Native.PlaceAt(h, small); }
            }
            root.UpdateLayout(); Maximized();
        }

        async void Leaving(object s, System.ComponentModel.CancelEventArgs e)
        {
            if (closing) return; Store.Flush(true); // saved even if the question below is never answered
            if (All.Count > 1)
            {
                // Other windows stay open, so only this one's tabs go
                if (Tabs.Count > 1 && Store.On("warn") && !Look.Ask(this, "Close " + Tabs.Count + " tabs?", "This closes the window and the tabs in it. Your other windows stay open.", "Close window")) { e.Cancel = true; return; }
                closing = true; if (!Store.Private) foreach (var t in Tabs) if (t.Url.StartsWith("http")) foreach (var w in All) if (w != this) w.closed.Push(new Store.OpenTab { title = t.Title, url = t.Url });
                Stop(); Gone(); return;
            }
            if (Tabs.Count > 1 && Store.On("warn") && Store.Str("open") != "Last tabs" && !Look.Ask(this, "Close " + Tabs.Count + " tabs?", "Diglett will close all of them.", "Close Diglett")) { e.Cancel = true; return; }
            if (Downloads.Busy && !Look.Ask(this, "Stop the downloads?", "Files are still downloading. Closing Diglett stops them.", "Close Diglett")) { e.Cancel = true; return; }
            if (!Store.Private)
            {
                var r = RestoreBounds; if (!r.IsEmpty && !full) Store.Write("window.json", new Store.Spot { x = r.X, y = r.Y, w = r.Width, h = r.Height, max = WindowState == WindowState.Maximized });
                Store.Write("tabs.json", Tabs.Where(t => t.Url.StartsWith("http") || t.Url.StartsWith("diglett:")).Select(t => new Store.OpenTab { title = t.Title, url = t.Url, active = t == Current }).ToList());
            }
            closing = true; SystemEvents.UserPreferenceChanged -= Theme;
            if (!Store.Private && (Store.On("clear") || Store.On("clearCookies")) && Engine.Started)
            {
                e.Cancel = true; Hide();
                try { if (Engine.Profile == null) { var t = new Tab { Url = "about:blank" }; Tabs.Add(t); await t.Ready(); } await Task.WhenAny(Pages.Clear(Store.On("clear"), Store.On("clearCookies")), Task.Delay(5000)); } catch { }
                Stop(); Close(); return;
            }
            Stop();
        }
        void Stop() { sleeper.Stop(); foreach (var t in Tabs) t.Unload(); }

        // ---------- address bar ----------
        static readonly Dictionary<string, string[]> Engines = new Dictionary<string, string[]>
        {
            ["Google"] = new[] { "https://www.google.com/search?q=", "https://suggestqueries.google.com/complete/search?client=firefox&q=" }, ["DuckDuckGo"] = new[] { "https://duckduckgo.com/?q=", "https://duckduckgo.com/ac/?type=list&q=" },
            ["Bing"] = new[] { "https://www.bing.com/search?q=", "https://api.bing.com/osjson.aspx?query=" }, ["Brave Search"] = new[] { "https://search.brave.com/search?q=", "https://search.brave.com/api/suggest?q=" }, ["Startpage"] = new[] { "https://www.startpage.com/sp/search?query=", null },
        };
        static string[] Finder => Engines.TryGetValue(Store.Str("engine"), out var e) ? e : Engines["Google"];

        public static string Address(string text, out bool guessed)
        {
            text = (text ?? "").Trim(); guessed = false;
            if (text == "") return Pages.Start;
            if (Regex.IsMatch(text, "^(wisp|diglett):/*[a-z]+/?$")) return "diglett://" + Regex.Replace(text, "^(wisp|diglett):/*|/$", "") + "/";
            if (Regex.IsMatch(text, @"^(https?|file|chrome-extension|view-source|about|edge):", RegexOptions.IgnoreCase) && !text.Contains(" ")) return text;
            if (Regex.IsMatch(text, @"^[a-z]:\\", RegexOptions.IgnoreCase) && File.Exists(text)) return new Uri(text).AbsoluteUri;
            if (Regex.IsMatch(text, @"^(localhost|\d{1,3}(\.\d{1,3}){3}|\[[0-9a-f:]+\])(:\d+)?([/?#]\S*)?$", RegexOptions.IgnoreCase)) return "http://" + text;
            if (Regex.IsMatch(text, @"^[^\s/?#@:]+\.[^\s/?#@:.\d][^\s/?#@:.]+(:\d+)?([/?#]\S*)?$")) { guessed = true; return "https://" + text; }
            return Finder[0] + Uri.EscapeDataString(text);
        }
        public void Navigate(string text, bool newTab = false)
        {
            var url = Address(text, out var guessed); HideTips(); typing = false;
            if (newTab || Current == null) { Open(url, true, Current); return; }
            if (guessed && Store.Known(Regex.Replace(text.Trim().ToLowerInvariant(), "^www\\.|/$", ""), true) is Store.Site known) { url = known.url; guessed = false; }
            Current.GoTyped(url, guessed); address.Text = Shown(url, false); Current.View?.Focus();
        }
        void Reload() { if (Current?.Core == null) return; if (Current.Loading) Current.Core.Stop(); else Current.Core.Reload(); }
        void Star() { if (Current != null && !Current.Internal) { Store.ToggleMark(Current.Title, Current.Url); } }

        Popup tips; readonly StackPanel tipList = new StackPanel(); List<string> tipUrls = new List<string>(); int tipAt = -1, asked; string typed;
        static readonly HttpClient web = new HttpClient { Timeout = TimeSpan.FromSeconds(4) };
        // Finishes the address of a site you've been to, and starts opening it if you go there often
        string was = "";
        Store.Site Match()
        {
            var t = address.Text; var grew = t.Length > was.Length; was = t;
            return grew && Store.On("fromHistory") && address.CaretIndex == t.Length ? Store.Known(t.ToLowerInvariant()) : null;
        }
        void Finish(Store.Site k)
        {
            var n = address.Text.Length; if (k.name.Length > n) { typing = false; address.Text += k.name.Substring(n); typing = true; address.Select(n, k.name.Length - n); }
            if (n > 1 && k.count > 1) Current?.Guess(k.url);
        }
        async void Suggest(Store.Site site = null)
        {
            var q = typed = address.Text.Trim(); var me = ++asked; tipAt = -1;
            if (q == "" || q.StartsWith("http") && q == Current?.Url) { HideTips(); return; }
            var rows = new List<string[]> { new[] { q, Address(q, out _).StartsWith(Finder[0]) ? "Search " + Store.Str("engine") : "Open site", q } };
            if (Store.On("fromHistory"))
            {
                var low = q.ToLowerInvariant(); bool Hit(string t, string u) => t.ToLowerInvariant().Contains(low) || Regex.Replace(u, "^https?://(www\\.)?", "").ToLowerInvariant().Contains(low);
                var seen = new HashSet<string>(); if (site != null) { seen.Add(site.url); typed = site.name; rows[0][1] = "Search " + Store.Str("engine"); if (site.name == q.ToLowerInvariant()) rows.Clear(); rows.Insert(0, new[] { site.name, "Open site", site.url }); }
                foreach (var m in Store.Marks.Where(m => Hit(m.title, m.url)).Take(3)) if (seen.Add(m.url)) rows.Add(new[] { m.title, Shown(m.url, false), m.url });
                foreach (var h in Store.History.Where(h => h.Has(low)).OrderByDescending(h => h.count).Take(8)) if (seen.Add(h.url) && rows.Count < 7) rows.Add(new[] { h.title, Shown(h.url, false), h.url });
            }
            // The letter shows up first, the list right after it
            await Dispatcher.Yield(DispatcherPriority.Background); if (me != asked) return; Tips(rows);
            if (!Store.On("suggest") || Store.Private || Finder[1] == null || q.Contains("://") || !Address(q, out _).StartsWith(Finder[0])) return;
            await Task.Delay(160); if (me != asked) return;
            try
            {
                var bytes = await web.GetByteArrayAsync(Finder[1] + Uri.EscapeDataString(q)); if (me != asked || !address.IsKeyboardFocusWithin) return;
                var list = (Store.Json.DeserializeObject(System.Text.Encoding.UTF8.GetString(bytes)) as object[])?.ElementAtOrDefault(1) as object[]; if (list == null) return;
                foreach (var s in list.OfType<string>().Where(s => s != q).Take(5)) rows.Add(new[] { s, "Search", s }); if (tipAt < 0) Tips(rows);
            }
            catch { }
        }
        void Tips(List<string[]> rows)
        {
            tipList.Children.Clear(); tipUrls = rows.Select(r => r[2]).ToList();
            foreach (var r in rows)
            {
                var g = new DockPanel(); var n = Look.Text(r[1], 13, "Muted"); n.MaxWidth = 260; n.Margin = new Thickness(16, 0, 0, 0); DockPanel.SetDock(n, Dock.Right); g.Children.Add(n); g.Children.Add(Look.Text(r[0]));
                var b = new Border { Height = 38, CornerRadius = new CornerRadius(9), Padding = new Thickness(12, 0, 12, 0), Child = g, Background = Brushes.Transparent }; var go = r[2];
                b.MouseEnter += async (s, e) => { b.SetResourceReference(Border.BackgroundProperty, "Hover"); await Task.Delay(80); if (b.IsMouseOver && tips.IsOpen) Current?.Guess(go); }; b.MouseLeave += (s, e) => b.Background = Brushes.Transparent;
                b.PreviewMouseDown += (s, e) => { e.Handled = true; Navigate(go, e.ChangedButton == MouseButton.Middle); }; tipList.Children.Add(b);
            }
            if (tips == null) { tips = Look.Card(addressBox, tipList, 500, false); tips.StaysOpen = true; tips.PopupAnimation = PopupAnimation.None; }
            ((Border)tips.Child).Width = Math.Max(360, addressBox.ActualWidth);
            tips.CustomPopupPlacementCallback = (pop, tgt, off) => new[] { new CustomPopupPlacement(new Point((tgt.Width - pop.Width) / 2, tgt.Height), PopupPrimaryAxis.Horizontal) };
            tips.IsOpen = true;
        }
        void HideTips() { asked++; if (tips != null) tips.IsOpen = false; }
        void AddressKey(object s, KeyEventArgs e)
        {
            var open = tips?.IsOpen == true;
            if (e.Key == Key.Enter || e.SystemKey == Key.Enter) { e.Handled = true; Navigate(open && tipAt > 0 ? tipUrls[tipAt] : address.Text, Native.Held == ModifierKeys.Alt); }
            else if (e.Key == Key.Escape) { e.Handled = true; if (open) HideTips(); else { ShowAddress(); Current?.View?.Focus(); } }
            else if (open && (e.Key == Key.Down || e.Key == Key.Up))
            {
                e.Handled = true; var n = tipUrls.Count; tipAt = tipAt < 0 ? (e.Key == Key.Down ? Math.Min(1, n - 1) : n - 1) : (tipAt + (e.Key == Key.Down ? 1 : n - 1)) % n;
                for (var i = 0; i < n; i++) { var b = (Border)tipList.Children[i]; if (i == tipAt) b.SetResourceReference(Border.BackgroundProperty, "Hover"); else b.Background = Brushes.Transparent; }
                typing = false; address.Text = tipAt == 0 ? typed : tipUrls[tipAt]; address.CaretIndex = address.Text.Length; typing = true; if (tipAt > 0) Current?.Guess(tipUrls[tipAt]);
            }
        }

        // ---------- keys ----------
        void Keys(object s, KeyEventArgs e) { if (Shortcut(e.Key == Key.System ? e.SystemKey : e.Key, e.IsRepeat)) e.Handled = true; }
        // Catches shortcuts even when nothing in the window has the focus, such as right after a tab closed
        void RawKeys(ref MSG m, ref bool handled)
        {
            if (handled || m.message != 0x100 && m.message != 0x104 || !IsActive || m.hwnd != new WindowInteropHelper(this).Handle && !Native.IsChild(new WindowInteropHelper(this).Handle, m.hwnd)) return;
            if (Shortcut(KeyInterop.KeyFromVirtualKey((int)m.wParam), ((long)m.lParam & 0x40000000) != 0)) handled = true;
        }
        bool Shortcut(Key k, bool again)
        {
            var c = Keyboard.Modifiers.HasFlag(ModifierKeys.Control); var sh = Keyboard.Modifiers.HasFlag(ModifierKeys.Shift); var alt = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
            Action a = null;
            if (c && !alt)
            {
                if (k == Key.T) a = sh ? Reopen : (Action)(() => Open(Pages.Start, true, null));
                else if (k == Key.W || k == Key.F4) a = () => Close(Current);
                else if (k == Key.Tab) a = () => Step(sh ? -1 : 1);
                else if (k == Key.L) a = FocusAddress;
                else if (k == Key.D) a = Star;
                else if (k == Key.H) a = () => OpenOwn("history"); else if (k == Key.J) a = () => OpenOwn("downloads"); else if (k == Key.O && sh) a = () => OpenOwn("bookmarks"); else if (k == Key.OemComma) a = () => OpenOwn("settings");
                else if (k == Key.N) a = sh ? NewPrivate : (Action)NewWindow;
                else if (k == Key.B && sh) a = () => Store.Set("marks", !Store.On("marks"));
                else if (k >= Key.D1 && k <= Key.D8) a = () => Show(Tabs.ElementAtOrDefault(k - Key.D1)); else if (k == Key.D9) a = () => Show(Tabs.Last());
                else if (k == Key.R && !address.IsKeyboardFocusWithin && Current?.View?.IsKeyboardFocusWithin != true) a = Reload;
            }
            else if (alt && k == Key.D) a = FocusAddress;
            else if (alt && k == Key.Left) a = () => { if (Current?.Core?.CanGoBack == true) Current.Core.GoBack(); };
            else if (alt && k == Key.Right) a = () => { if (Current?.Core?.CanGoForward == true) Current.Core.GoForward(); };
            else if (k == Key.F6) a = FocusAddress;
            else if (k == Key.F11) a = KeyFull;
            else if (k == Key.Escape && cards.Any(p => p.IsOpen)) a = CloseCards;
            if (a == null) return false; if (!again || k == Key.Tab) Dispatcher.BeginInvoke(a); return true;
        }

        public void OpenOwn(string page)
        {
            CloseCards(); var url = "diglett://" + page + "/"; var t = Tabs.FirstOrDefault(x => x.Url.StartsWith(url));
            if (t != null) Show(t); else if (Current != null && Current.Url.StartsWith(Pages.Start)) Current.Go(url); else Open(url, true, Current);
        }
        void NewPrivate() { CloseCards(); try { Process.Start(Path.Combine(Store.AppDir, "Diglett.exe"), "--private"); } catch (Exception e) { App.Log(e); } }

        // ---------- cards ----------
        public void Refocus() { Update(); }
        public void CloseCards() { foreach (var p in cards) p.IsOpen = false; cards.Clear(); }
        DateTime shutAt; object shutFor;
        Popup Pop(FrameworkElement at, UIElement body, double width, bool right = true)
        {
            CloseCards(); if (shutFor == at && DateTime.UtcNow - shutAt < TimeSpan.FromMilliseconds(250)) { shutFor = null; return null; }
            var p = Look.Card(at, body, width, right); p.Closed += (s, e) => { shutAt = DateTime.UtcNow; shutFor = at; }; cards.Add(p); p.IsOpen = true; return p;
        }
        void Do(Action a) { CloseCards(); shutFor = null; a(); }

        void MenuCard()
        {
            var s = new StackPanel();
            if (Current != null && Scripts.Commands.TryGetValue(Current, out var cmds)) foreach (var c in cmds.Take(12).ToList()) s.Children.Add(Look.Row(c.Name, c.By.Name.Length > 22 ? c.By.Name.Substring(0, 21) + "\u2026" : c.By.Name, () => Do(c.Run)));
            s.Children.Add(Look.Row("New window", "Ctrl+N", () => Do(NewWindow)));
            s.Children.Add(Look.Row("New private window", "Ctrl+Shift+N", () => Do(NewPrivate)));
            s.Children.Add(Look.Row("Bookmarks", "Ctrl+Shift+O", () => Do(() => OpenOwn("bookmarks"))));
            s.Children.Add(Look.Row("History", "Ctrl+H", () => Do(() => OpenOwn("history"))));
            s.Children.Add(Look.Row("Downloads", "Ctrl+J", () => Do(() => OpenOwn("downloads"))));
            s.Children.Add(Look.Row("Extensions", "", () => Do(() => OpenOwn("extensions"))));
            if (!Store.Private) s.Children.Add(Look.Row("Scripts", "", () => Do(() => OpenOwn("scripts"))));
            s.Children.Add(Look.Row("Print", "Ctrl+P", () => Do(() => Current?.Core?.ShowPrintUI())));
            s.Children.Add(Look.Row("Settings", "Ctrl+,", () => Do(() => OpenOwn("settings"))));
            if (Store.On("showMemory")) { var m = Look.Row("Memory in use", (Engine.Memory() / 1048576).ToString("N0", CultureInfo.CurrentCulture) + " MB", () => { }); m.IsHitTestVisible = false; s.Children.Add(m); }
            s.Children.Add(Look.Choice(new[] { "Light", "Dark", "Match Windows" }, Store.Str("theme"), v => Do(() => Store.Set("theme", v))));
            Pop(menu, s, 330);
        }

        async void JustStream()
        {
            var t = Current; var to = OtherStream(t?.Url); if (to == null) return; t.Go(to); if (!to.Contains("//player.")) return;
            // Players start without sound until somebody clicks on them; the click on the button counts as that
            for (var i = 0; i < 24; i++)
            {
                await Task.Delay(500); if (t.Core == null || !t.Core.Source.StartsWith("https://player.twitch.tv/")) { if (i > 12) return; continue; }
                try { if ((await t.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"userGesture\":true,\"returnByValue\":true,\"expression\":\"(()=>{const v=document.querySelector('video'),b=document.querySelector('[data-a-target=player-mute-unmute-button]');if(!v||!b||v.readyState<2)return 'wait';if(v.muted)b.click();return 'done'})()\"}")).Contains("done")) return; } catch { return; }
            }
        }
        // Twitch's page, its chat, add-ons and ads take far more memory than the stream itself. Twitch has a player without all that; this goes there from a channel, and back again.
        public static string OtherStream(string url)
        {
            if (!Uri.TryCreate(url ?? "", UriKind.Absolute, out var u) || u.Scheme != "https") return null;
            if (u.Host == "player.twitch.tv") { var c = Regex.Match(u.Query, @"[?&]channel=(\w+)"); return c.Success ? "https://www.twitch.tv/" + c.Groups[1].Value : null; }
            if (u.Host != "www.twitch.tv" && u.Host != "twitch.tv") return null; var m = Regex.Match(u.AbsolutePath, @"^/(\w{3,25})/?$");
            if (!m.Success || Regex.IsMatch(m.Groups[1].Value, "^(directory|videos|settings|downloads|search|subscriptions|inventory|wallet|drops|popout|moderator|team|jobs|store|turbo|login|signup|following|friends|prime|bits|payments|privacy|legal)$", RegexOptions.IgnoreCase)) return null;
            return "https://player.twitch.tv/?channel=" + m.Groups[1].Value.ToLowerInvariant() + "&enableExtensions=false&muted=false&parent=twitch.tv&player=popout";
        }

        void LoginCard()
        {
            var t = Current; if (t == null) return; var s = new StackPanel(); var head = Look.Text("Fill in a login", 14, "Ink", FontWeights.SemiBold); head.Margin = new Thickness(12, 10, 12, 6); s.Children.Add(head);
            foreach (var l in Passwords.For(t.Url).Take(8)) s.Children.Add(Look.Row(l.user == "" ? "(no username)" : l.user, "", () => Do(async () =>
            {
                var ok = false; try { ok = await Passwords.Fill(t, l.id); } catch (Exception e) { App.Log(e); }
                if (!ok) Look.Ask(this, "No login boxes here", "Open the site's sign-in page first, then click the key again.", "OK", null); else FocusPage(t);
            })));
            s.Children.Add(Look.Row("Manage passwords", "", () => Do(() => OpenOwn("passwords")))); Pop(key, s, 300);
        }

        void TabCard(FrameworkElement at, Tab t)
        {
            var s = new StackPanel();
            s.Children.Add(Look.Row("Reload", "", () => Do(() => { if (t.Core != null) t.Core.Reload(); })));
            s.Children.Add(Look.Row("Duplicate", "", () => Do(() => Open(t.Url, true, t))));
            s.Children.Add(Look.Row(t.Muted ? "Unmute" : "Mute", "", () => Do(() => Mute(t))));
            if (t != Current && !t.Asleep) s.Children.Add(Look.Row("Put to sleep", "", () => Do(async () => { await t.Sleep(); })));
            s.Children.Add(Look.Row("Bring back closed tab", "Ctrl+Shift+T", () => Do(Reopen)));
            if (Tabs.Count > 1) s.Children.Add(Look.Row("Move to a new window", "", () => Do(() => { var w = new MainWindow(new string[0], true) { WindowStartupLocation = WindowStartupLocation.Manual, Left = Left + 40, Top = Top + 40, Width = WindowState == WindowState.Maximized ? RestoreBounds.Width : ActualWidth, Height = WindowState == WindowState.Maximized ? RestoreBounds.Height : ActualHeight }; w.Take(t, 0); w.Show(); })));
            if (Tabs.Count > 1) s.Children.Add(Look.Row("Close other tabs", "", () => Do(() => CloseMany(Tabs.Where(x => x != t).ToList()))));
            s.Children.Add(Look.Row("Close", "Ctrl+W", () => Do(() => Close(t))));
            Pop(at, s, 280, false);
        }

        // ---------- downloads ----------
        public void DownloadsChanged() { download.Visibility = Downloads.List.Count > 0 ? Visibility.Visible : Visibility.Collapsed; download.SetResourceReference(ForegroundProperty, Downloads.Busy ? "Accent" : "Ink"); }
        // A short message from a script
        public void Note(string title, string text)
        {
            if (!IsActive || full) return; if (text.Length > 300) text = text.Substring(0, 300);
            var s = new StackPanel(); var n = Look.Text(title, 14, "Ink", FontWeights.SemiBold); n.Margin = new Thickness(12, 8, 12, 2); s.Children.Add(n); var t = Look.Text(text, 13, "Muted"); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(12, 0, 12, 8); s.Children.Add(t);
            shutFor = null; var p = Pop(menu, s, 300); if (p == null) return; p.StaysOpen = true; var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; timer.Tick += (o, e) => { timer.Stop(); p.IsOpen = false; }; timer.Start();
        }
        public void Finished(Download d)
        {
            if (!IsActive || full) return;
            var s = new StackPanel(); var n = Look.Text(Path.GetFileName(d.Path), 14, "Ink", FontWeights.SemiBold); n.Margin = new Thickness(12, 8, 12, 2); s.Children.Add(n); var t = Look.Text("Download finished", 13, "Muted"); t.Margin = new Thickness(12, 0, 12, 6); s.Children.Add(t);
            s.Children.Add(Look.Row("Open file", "", () => Do(() => Downloads.Act(d.Id, "open")))); s.Children.Add(Look.Row("Show in folder", "", () => Do(() => Downloads.Act(d.Id, "show"))));
            shutFor = null; var p = Pop(download, s, 300); if (p == null) return; p.StaysOpen = true;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) }; timer.Tick += (o, e) => { timer.Stop(); p.IsOpen = false; }; timer.Start();
        }
    }
}
