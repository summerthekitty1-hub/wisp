using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace Wisp
{
    // The new tab page. It is part of the window itself, so an empty tab needs no web engine.
    class StartPage : Grid
    {
        const int Most = 24;
        readonly TextBox box = new TextBox { FontSize = 15 };
        readonly TextBlock hint = Look.Text(Store.Private ? "Search privately" : "Search the web", 15, "Muted"), clock = Look.Text("", 64, "Ink", FontWeights.Light);
        readonly WrapPanel tiles = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center };
        readonly Border area = new Border { Background = Brushes.Transparent, Padding = new Thickness(0, 6, 0, 8), MinHeight = 120, MaxWidth = 1000 };
        readonly StackPanel logo = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(24, 23, 0, 0), IsHitTestVisible = false };
        readonly Border find; readonly Button pen;
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        FrameworkElement plus; Store.Shortcut moving;
        public event Action<string> Go, Near; public event Action Typing;
        public string Typed => box.Text;

        // The icon file holds several sizes
        static ImageSource Sharpest()
        {
            var d = BitmapDecoder.Create(new Uri("pack://application:,,,/Frostfox;component/frostfox.ico"), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); BitmapSource f = d.Frames.OrderBy(x => x.PixelWidth >= 124 ? x.PixelWidth : 9999 - x.PixelWidth).First(); if (f.PixelWidth > 130) f = new CachedBitmap(new TransformedBitmap(f, new ScaleTransform(124.0 / f.PixelWidth, 124.0 / f.PixelHeight)), BitmapCreateOptions.None, BitmapCacheOption.OnLoad); f.Freeze(); return f;
        }

        public StartPage()
        {
            this.Res(BackgroundProperty, "Page"); Visibility = Visibility.Collapsed;
            box.SetResourceReference(StyleProperty, "Plain"); AutomationProperties.SetName(box, "Search the web");
            box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Hidden; if (box.Text != "") Typing?.Invoke(); };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter && box.Text.Trim() != "") { e.Handled = true; Go?.Invoke(box.Text); } };
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0);
            var mid = new Grid(); mid.Children.Add(hint); mid.Children.Add(box);
            var icon = Look.Icon("M3.5 9a5.5 5.5 0 1 0 11 0a5.5 5.5 0 1 0-11 0M13.2 13.2 17 17", 20, null, 20); icon.Margin = new Thickness(20, 0, 14, 0); DockPanel.SetDock(icon, Dock.Left);
            var row = new DockPanel(); row.Children.Add(icon); row.Children.Add(mid);
            find = new Border { Height = 48, MaxWidth = 620, Margin = new Thickness(0, 0, 0, 24), CornerRadius = new CornerRadius(24), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = row, Cursor = Cursors.IBeam }.Res(Border.BackgroundProperty, "Soft");
            find.MouseLeftButtonDown += (s, e) => box.Focus(); box.GotKeyboardFocus += (s, e) => find.SetResourceReference(Border.BorderBrushProperty, "Accent"); box.LostKeyboardFocus += (s, e) => find.BorderBrush = Brushes.Transparent;
            clock.HorizontalAlignment = HorizontalAlignment.Center; clock.Margin = new Thickness(0, 0, 0, 18);
            var all = new StackPanel { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(24, 98, 24, 24) }; all.Children.Add(clock); all.Children.Add(find); all.Children.Add(area); area.Child = tiles;
            area.MouseEnter += (s, e) => ShowPlus(); area.MouseLeave += (s, e) => ShowPlus();
            if (Store.Private) { var t = Look.Text("Frostfox forgets this window\u2019s history, cookies and logins when you close it. Files you download stay, and websites and your internet provider can still see what you visit.", 14, "Muted"); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.MaxWidth = 380; t.LineHeight = 21; t.Margin = new Thickness(0, 34, 0, 0); all.Children.Add(t); }
            Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = all, Focusable = false });
            var pic = new Image { Source = Sharpest(), Width = 62, Height = 62 }; RenderOptions.SetBitmapScalingMode(pic, BitmapScalingMode.HighQuality); logo.Children.Add(pic); var name = Look.Text("Frostfox", 31, "Ink", FontWeights.SemiBold); name.Margin = new Thickness(14, 0, 0, 3); logo.Children.Add(name); Children.Add(logo);
            pen = Look.Button(Look.Icon(Look.Icons.Pen, 16), "Customize this page", Customize, 36, 36, "Full"); pen.HorizontalAlignment = HorizontalAlignment.Right; pen.VerticalAlignment = VerticalAlignment.Bottom; pen.Margin = new Thickness(0, 0, 19, 19); pen.SetResourceReference(Control.BackgroundProperty, "Accent"); pen.SetResourceReference(Control.ForegroundProperty, "OnAccent"); pen.IsTabStop = false; if (!Store.Private) Children.Add(pen);
            tick.Tick += (s, e) => Time();
            IsVisibleChanged += (s, e) => { if (IsVisible) { box.Text = ""; Fill(); } else { tick.Stop(); Forget(); } };
        }

        void Time() { clock.Text = DateTime.Now.ToString(Store.On("clock24") ? "H:mm" : "h:mm"); }

        // ---------- background ----------
        static readonly string Own = Path.Combine(Store.Main, "background.jpg"); static ImageBrush stars; string back; int seen;
        void Backdrop()
        {
            seen++; var w = Store.Private ? "Plain" : Store.Str("wallpaper"); if (w == "My picture" && !File.Exists(Own)) w = "Plain"; var now = w + (w == "My picture" ? File.GetLastWriteTimeUtc(Own).Ticks.ToString() : ""); if (back == now) return; back = now;
            Look.Darken(this, w != "Plain"); if (w == "Plain") { this.Res(BackgroundProperty, "Page"); return; }
            try
            {
                if (w == "Stars")
                {
                    // One small picture with few colors, repeated: a megabyte instead of the fifteen a full screen one takes
                    if (stars == null) { var p = new BitmapImage(); p.BeginInit(); p.UriSource = new Uri("pack://application:,,,/Frostfox;component/pages/stars.png"); p.CreateOptions = BitmapCreateOptions.PreservePixelFormat; p.CacheOption = BitmapCacheOption.OnLoad; p.EndInit(); p.Freeze(); stars = new ImageBrush(p) { TileMode = TileMode.Tile, ViewportUnits = BrushMappingMode.Absolute, Viewport = new Rect(0, 0, 1024, 1024) }; stars.Freeze(); }
                    Background = stars; return;
                }
                var m = new BitmapImage(); m.BeginInit(); m.UriSource = new Uri(Own); m.CreateOptions = BitmapCreateOptions.IgnoreImageCache | BitmapCreateOptions.PreservePixelFormat; m.CacheOption = BitmapCacheOption.OnLoad; m.EndInit(); m.Freeze(); var b = new ImageBrush(m) { Stretch = Stretch.UniformToFill }; b.Freeze(); Background = b;
            }
            catch (Exception e) { App.Log(e); this.Res(BackgroundProperty, "Page"); }
        }
        // Your own picture is large, so it leaves memory a while after the last look at this page
        async void Forget() { if (Store.Str("wallpaper") != "My picture") return; var at = ++seen; await Task.Delay(20000); if (at == seen && !IsVisible) { back = null; Background = Brushes.Transparent; } }
        public static void Choose(MainWindow win)
        {
            var d = new Microsoft.Win32.OpenFileDialog { Filter = "Pictures|*.jpg;*.jpeg;*.png;*.bmp;*.webp;*.gif;*.tif;*.tiff", Title = "Choose a background" }; if (d.ShowDialog(win) != true) return;
            try
            {
                // Kept as a copy no larger than the screen
                double w = System.Windows.Forms.Screen.AllScreens.Max(x => x.Bounds.Width), h = System.Windows.Forms.Screen.AllScreens.Max(x => x.Bounds.Height); BitmapSource p = BitmapFrame.Create(new Uri(d.FileName), BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                var k = Math.Min(1, Math.Max(w / p.PixelWidth, h / p.PixelHeight)); if (k < 1) p = new TransformedBitmap(p, new ScaleTransform(k, k)); var j = new JpegBitmapEncoder { QualityLevel = 92 }; j.Frames.Add(BitmapFrame.Create(new FormatConvertedBitmap(p, PixelFormats.Bgr24, null, 0))); Directory.CreateDirectory(Store.Main); using (var f = File.Create(Own)) j.Save(f);
                Store.Set("wallpaper", "My picture"); foreach (var x in MainWindow.All) x.Redo();
            }
            catch (Exception e) { App.Log(e); Look.Ask(win, "That picture can't be opened", "Try a .jpg or .png file.", "OK", null); }
        }
        public void Customize()
        {
            var s = new StackPanel(); var h = Look.Text("Background", 12.5, "Muted"); h.Margin = new Thickness(6, 4, 0, 2); s.Children.Add(h);
            var win = MainWindow.Me; void Again(Action a) { a(); win.CloseCards(); Customize(); }
            s.Children.Add(Look.Choice(new[] { "Stars", "Plain", "My picture" }, Store.Str("wallpaper"), v => { if (v == "My picture" && !File.Exists(Own)) { win.CloseCards(); Choose(win); } else Again(() => Store.Set("wallpaper", v)); })); s.Children.Add(Look.Row("Choose a picture\u2026", "", () => { win.CloseCards(); Choose(win); })); s.Children.Add(Look.Rule());
            foreach (var o in new[] { Tuple.Create("pins", "Shortcuts"), Tuple.Create("finder", "Search box"), Tuple.Create("clock", "Clock"), Tuple.Create("logo", "Frostfox name") }) s.Children.Add(Look.Switch(o.Item2, Store.On(o.Item1), v => Again(() => Store.Set(o.Item1, v))));
            win.PopUp(pen, s, 290);
        }

        List<Store.Shortcut> drawn; string look;
        public void Fill()
        {
            Backdrop(); find.Visibility = Store.On("finder") ? Visibility.Visible : Visibility.Collapsed; logo.Visibility = Store.On("logo") ? Visibility.Visible : Visibility.Collapsed;
            clock.Visibility = Store.On("clock") ? Visibility.Visible : Visibility.Collapsed; if (Store.On("clock")) { Time(); tick.Start(); } else tick.Stop();
            area.Visibility = Store.On("pins") ? Visibility.Visible : Visibility.Collapsed; if (!Store.On("pins")) { tiles.Children.Clear(); drawn = null; return; }
            // Opening a tab only builds the shortcuts again when something about them changed
            var now = string.Join("|", Store.Shortcuts.Select(x => x.title + x.url + (Pages.HasIcon(Host(x.url) ?? "") ? "+" : ""))) + icons; if (drawn != null && look == now) { ShowPlus(); return; }
            look = now; drawn = Store.Shortcuts; tiles.Children.Clear(); foreach (var x in Store.Shortcuts) tiles.Children.Add(Tile(x));
            plus = null;
            if (!Store.Private && Store.Shortcuts.Count < Most)
            {
                var round = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = Look.Icon(Look.Icons.Plus, 22), HorizontalAlignment = HorizontalAlignment.Center }.Res(Border.BackgroundProperty, "Tile").Res(Border.BorderBrushProperty, "TileLine");
                var b = Look.Button(round, "Add a shortcut", () => Change(null), 86, 116, "Bare"); b.Padding = new Thickness(0, 6, 0, 0); b.GotKeyboardFocus += (s, e) => ShowPlus(); b.LostKeyboardFocus += (s, e) => ShowPlus(); plus = b; tiles.Children.Add(b);
            }
            var n = Store.Shortcuts.Count; tiles.MaxWidth = n > 8 ? 8 * 86 + 1 : double.PositiveInfinity; tiles.Margin = new Thickness(plus != null && n > 0 && n <= 8 ? 86 : 0, 0, 0, 0);
            ShowPlus(); Fetch();
        }
        // The + shows while the mouse is over the shortcuts, and stays while there are none yet
        void ShowPlus() { if (plus != null) plus.Opacity = area.IsMouseOver || plus.IsKeyboardFocused || Store.Shortcuts.Count == 0 ? 1 : 0; }

        FrameworkElement Tile(Store.Shortcut x)
        {
            var host = Host(x.url) ?? ""; var name = host.StartsWith("www.") ? host.Substring(4) : host; if (name == "") name = "?";
            var pic = Big(host); FrameworkElement face;
            if (pic != null) { face = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(8), Background = new ImageBrush(pic) { Stretch = Stretch.Uniform } }; RenderOptions.SetBitmapScalingMode(face, BitmapScalingMode.HighQuality); }
            else { var l = Look.Text(name.Substring(0, 1).ToUpperInvariant(), 18, "Ink", FontWeights.SemiBold); l.Foreground = Brushes.White; l.HorizontalAlignment = HorizontalAlignment.Center; face = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(8), Background = new SolidColorBrush(Look.Hex(new[] { "#A3385F", "#B24A2C", "#2F6BB0", "#6A4FB3", "#1F7A5A" }[name.Sum(c => c) % 5])), Child = l }; }
            var tile = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1), Child = face, HorizontalAlignment = HorizontalAlignment.Center }.Res(Border.BackgroundProperty, "Tile").Res(Border.BorderBrushProperty, "TileLine");
            var t = Look.Text(x.title, 12); t.MaxWidth = 78; t.MaxHeight = 34; t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.Margin = new Thickness(0, 8, 0, 0); t.HorizontalAlignment = HorizontalAlignment.Center;
            var s = new StackPanel { VerticalAlignment = VerticalAlignment.Top }; s.Children.Add(tile); s.Children.Add(t);
            var b = Look.Button(s, x.title + "\n" + x.url, () => Go?.Invoke(x.url), 86, 116, "Bare"); b.Padding = new Thickness(0, 6, 0, 0); b.ToolTip = null; AutomationProperties.SetName(b, x.title);
            var cell = new Grid { AllowDrop = true, Tag = x, Background = Brushes.Transparent }; cell.Children.Add(b);
            var dots = Look.Button(Look.Icon("M4 9h.01M9 9h.01M14 9h.01", 16), "Edit or remove " + x.title, () => MainWindow.Me.ShortcutMenu(cell, x, this), 28, 28, "Round"); dots.HorizontalAlignment = HorizontalAlignment.Right; dots.VerticalAlignment = VerticalAlignment.Top; dots.Opacity = 0; dots.SetResourceReference(Control.BackgroundProperty, "Pop"); cell.Children.Add(dots);
            cell.MouseEnter += async (o, e) => { dots.Opacity = 1; tile.SetResourceReference(Border.BackgroundProperty, "Soft"); await Task.Delay(80); if (cell.IsMouseOver && moving == null) Near?.Invoke(x.url); }; cell.MouseLeave += (o, e) => { dots.Opacity = 0; tile.SetResourceReference(Border.BackgroundProperty, "Tile"); }; dots.GotKeyboardFocus += (o, e) => dots.Opacity = 1; dots.LostKeyboardFocus += (o, e) => dots.Opacity = 0;
            cell.PreviewMouseRightButtonUp += (o, e) => { e.Handled = true; MainWindow.Me.ShortcutMenu(cell, x, this); };
            cell.PreviewMouseDown += (o, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; MainWindow.Me.Open(x.url, false, null); } };
            // Drag to put them in another order
            var from = new Point(); cell.PreviewMouseLeftButtonDown += (o, e) => from = e.GetPosition(tiles);
            cell.PreviewMouseMove += (o, e) =>
            {
                if (e.LeftButton != MouseButtonState.Pressed || moving != null || Store.Private || (e.GetPosition(tiles) - from).Length < 10) return;
                moving = x; b.ReleaseMouseCapture(); cell.Opacity = .5; try { DragDrop.DoDragDrop(cell, x.url, DragDropEffects.Move); } catch { } cell.Opacity = 1; moving = null; look = null; Store.SaveShortcuts(); Fill();
            };
            cell.DragOver += (o, e) =>
            {
                e.Handled = true; e.Effects = moving == null ? DragDropEffects.None : DragDropEffects.Move; if (moving == null || moving == x) return;
                int a = Store.Shortcuts.IndexOf(moving), z = Store.Shortcuts.IndexOf(x); if (a < 0 || z < 0) return; var half = e.GetPosition(cell).X > cell.ActualWidth / 2; if (a < z && !half || a > z && half) return;
                Store.Shortcuts.RemoveAt(a); Store.Shortcuts.Insert(z, moving); var el = tiles.Children[a]; tiles.Children.RemoveAt(a); tiles.Children.Insert(z, el);
            };
            return cell;
        }

        public void Change(Store.Shortcut x)
        {
            var got = Look.AskTwo(MainWindow.Me, x == null ? "Add a shortcut" : "Edit shortcut", "Website", x?.url ?? "", "Name (optional)", x?.title ?? "", x == null ? "Add" : "Save"); if (got == null) return;
            var url = MainWindow.Address(got.Item1, out _); if (got.Item1.Trim() == "" || !Regex.IsMatch(url, "^https?://") || !Regex.IsMatch(got.Item1.Trim(), @"^https?://|\.|^localhost")) { Look.Ask(MainWindow.Me, "That isn't a website address", "Type it like youtube.com or https://www.youtube.com.", "OK", null); return; }
            // Use the site's real front page if it's known, so the shortcut skips a redirect
            var known = x == null || x.url != url ? Store.Known(Regex.Replace(url.ToLowerInvariant(), "^https?://(www\\.)?|/$", ""), true) : null; if (known != null) url = known.url;
            var name = got.Item2.Trim(); if (name == "") { name = Regex.Replace(Host(url) ?? url, @"^www\.|\.(com|org|net|io|gg|tv|co|app)$", ""); if (name.Length > 0) name = char.ToUpperInvariant(name[0]) + name.Substring(1); }
            if (x == null) Store.Shortcuts.Add(new Store.Shortcut { title = name, url = url }); else { x.title = name; x.url = url; }
            Store.SaveShortcuts(); Fill();
        }
        public void Remove(Store.Shortcut x) { Store.Shortcuts.Remove(x); Store.SaveShortcuts(); Fill(); }

        // ---------- sharp icons ----------
        static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : null;
        internal static string BigFile(string host) => Path.Combine(Store.Main, "icons", "big-" + Regex.Replace(host, "[^a-z0-9.-]", "_") + ".png");
        static ImageSource Big(string host) => Pages.Picture(BigFile(host), 80) ?? Pages.SavedIcon("https://" + host + "/");
        static int icons; static readonly HashSet<string> tried = new HashSet<string>(); static bool fetching;
        // Asks a site once for its larger icon, the one phones use, and keeps a small copy
        async void Fetch()
        {
            if (fetching || Store.Private) return; fetching = true; var before = icons;
            try
            {
                foreach (var x in Store.Shortcuts.ToList())
                {
                    var host = Host(x.url); if (host == null || File.Exists(BigFile(host)) && new FileInfo(BigFile(host)).Length > 0 || !tried.Add(host)) continue;
                    try { var png = await Task.Run(() => Sharp(x.url)); if (png == null) continue; Directory.CreateDirectory(Path.GetDirectoryName(BigFile(host))); File.WriteAllBytes(BigFile(host), png); icons++; } catch { }
                }
            }
            finally { fetching = false; }
            if (icons != before && IsVisible && moving == null) Fill();
        }
        public static ImageSource Fetched(string host) => Pages.Picture(BigFile(host), 32);
        static bool online;
        public static async Task<bool> FetchOne(string host, string url)
        {
            // An empty file means the site had nothing to give; it is asked again after a week
            var f = BigFile(host); if (File.Exists(f) && (new FileInfo(f).Length > 0 || (DateTime.UtcNow - File.GetLastWriteTimeUtc(f)).TotalDays < 7) || !tried.Add(host)) return false;
            try
            {
                var png = await Task.Run(() => Sharp(url)); if (png == null && !online) return false; Directory.CreateDirectory(Path.GetDirectoryName(f));
                File.WriteAllBytes(f, png ?? new byte[0]); if (png != null) online = true; return png != null;
            }
            catch (Exception e) { App.Log(e); return false; }
        }
        static async Task<byte[]> Sharp(string url)
        {
            using (var web = new HttpClient { Timeout = TimeSpan.FromSeconds(12), MaxResponseContentBufferSize = 6_000_000 })
            {
                web.DefaultRequestHeaders.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/140.0.0.0 Safari/537.36");
                var page = new Uri(url); var list = new List<Tuple<int, Uri>>();
                try
                {
                    using (var r = await web.GetAsync(url)) { var html = await r.Content.ReadAsStringAsync(); page = r.RequestMessage.RequestUri; if (html.Length > 400_000) html = html.Substring(0, 400_000);
                    foreach (Match m in Regex.Matches(html, "<link\\b[^>]*>", RegexOptions.IgnoreCase))
                    {
                        string A(string n) => Regex.Match(m.Value, "\\b" + n + "\\s*=\\s*(?:\"([^\"]*)\"|'([^']*)'|([^\\s>]+))", RegexOptions.IgnoreCase) is Match a && a.Success ? System.Net.WebUtility.HtmlDecode(a.Groups[1].Value + a.Groups[2].Value + a.Groups[3].Value) : "";
                        var rel = A("rel").ToLowerInvariant(); if (!rel.Contains("icon") || rel.Contains("mask") || A("href") == "" || A("href").EndsWith(".svg")) continue;
                        var n2 = int.TryParse(Regex.Match(A("sizes"), @"\d+").Value, out var size) ? size : rel.Contains("apple") ? 180 : 30; if (Uri.TryCreate(page, A("href"), out var at)) list.Add(Tuple.Create(n2 > 400 ? 90 : n2, at));
                    } }
                }
                catch { }
                list = list.OrderByDescending(l => l.Item1).Take(4).ToList(); foreach (var p in new[] { "/apple-touch-icon.png", "/favicon.ico" }) list.Add(Tuple.Create(0, new Uri(page, p)));
                byte[] kept = null; var most = 0;
                foreach (var l in list)
                    try
                    {
                        if (l.Item2.Scheme != "https" && l.Item2.Scheme != "http") continue; var bytes = await web.GetByteArrayAsync(l.Item2); if (bytes.Length < 60) continue;
                        var best = BitmapDecoder.Create(new MemoryStream(bytes), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames.OrderByDescending(f => f.PixelWidth).First(); if (best.PixelWidth <= Math.Max(most, 15) || best.PixelWidth > 2000) continue; most = best.PixelWidth;
                        BitmapSource small = best.PixelWidth > 96 ? new TransformedBitmap(best, new ScaleTransform(96.0 / best.PixelWidth, 96.0 / best.PixelWidth)) : (BitmapSource)best; var png = new PngBitmapEncoder(); png.Frames.Add(BitmapFrame.Create(small)); using (var m = new MemoryStream()) { png.Save(m); kept = m.ToArray(); } if (most >= 80) return kept;
                    }
                    catch { }
                return kept;
            }
        }
    }
}
