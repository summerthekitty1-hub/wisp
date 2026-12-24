using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Wisp
{
    // The new tab page. It is part of the window itself, so an empty tab needs no web engine.
    class StartPage : Grid
    {
        readonly TextBox box = new TextBox { FontSize = 17 };
        readonly TextBlock hint = Look.Text(Store.Private ? "Search privately" : "Search the web", 17, "Muted"), clock = Look.Text("", 72, "Ink", FontWeights.Light);
        readonly WrapPanel pins = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 630 };
        readonly DispatcherTimer tick = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
        public event Action<string> Go, Near; public event Action Typing;
        public string Typed => box.Text;

        public StartPage()
        {
            this.Res(BackgroundProperty, "Page"); Visibility = Visibility.Collapsed;
            box.SetResourceReference(StyleProperty, "Plain"); System.Windows.Automation.AutomationProperties.SetName(box, "Search the web");
            box.TextChanged += (s, e) => { hint.Visibility = box.Text == "" ? Visibility.Visible : Visibility.Hidden; if (box.Text != "") Typing?.Invoke(); };
            box.KeyDown += (s, e) => { if (e.Key == Key.Enter && box.Text.Trim() != "") { e.Handled = true; Go?.Invoke(box.Text); } };
            hint.IsHitTestVisible = false; hint.Margin = new Thickness(3, 0, 0, 0);
            var mid = new Grid(); mid.Children.Add(hint); mid.Children.Add(box);
            var icon = Look.Icon("M3.5 9a5.5 5.5 0 1 0 11 0a5.5 5.5 0 1 0-11 0M13.2 13.2 17 17", 20, null, 20); icon.Margin = new Thickness(20, 0, 14, 0); DockPanel.SetDock(icon, Dock.Left);
            var row = new DockPanel(); row.Children.Add(icon); row.Children.Add(mid);
            var find = new Border { Height = 56, MaxWidth = 560, CornerRadius = new CornerRadius(16), BorderThickness = new Thickness(2), BorderBrush = Brushes.Transparent, Child = row, Cursor = Cursors.IBeam }.Res(Border.BackgroundProperty, "Soft");
            find.MouseLeftButtonDown += (s, e) => box.Focus(); box.GotKeyboardFocus += (s, e) => find.SetResourceReference(Border.BorderBrushProperty, "Accent"); box.LostKeyboardFocus += (s, e) => find.BorderBrush = Brushes.Transparent;
            clock.HorizontalAlignment = HorizontalAlignment.Center; clock.Margin = new Thickness(0, 0, 0, 30); pins.Margin = new Thickness(0, 34, 0, 0);
            var all = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(24) }; all.Children.Add(clock); all.Children.Add(find); all.Children.Add(pins);
            if (Store.Private) { var t = Look.Text("Diglett forgets this window\u2019s history, cookies and logins when you close it. Files you download stay, and websites and your internet provider can still see what you visit.", 14, "Muted"); t.TextWrapping = TextWrapping.Wrap; t.TextAlignment = TextAlignment.Center; t.MaxWidth = 380; t.LineHeight = 21; t.Margin = new Thickness(0, 34, 0, 0); all.Children.Add(t); }
            Children.Add(new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Hidden, Content = all, Focusable = false });
            tick.Tick += (s, e) => Time();
            IsVisibleChanged += (s, e) => { if (IsVisible) { box.Text = ""; Fill(); } else tick.Stop(); };
        }

        void Time() { clock.Text = DateTime.Now.ToString(Store.On("clock24") ? "H:mm" : "h:mm"); }
        public void Fill()
        {
            clock.Visibility = Store.On("clock") ? Visibility.Visible : Visibility.Collapsed; if (Store.On("clock")) { Time(); tick.Start(); } else tick.Stop();
            pins.Children.Clear(); if (!Store.On("pins")) return;
            foreach (var m in Store.Marks.Where(m => m.folder == null).Take(12))
            {
                var pic = Pages.SavedIcon(m.url); var name = Uri.TryCreate(m.url, UriKind.Absolute, out var u) ? u.Host : m.title; if (name.StartsWith("www.")) name = name.Substring(4); if (name == "") name = "?";
                var face = new Border { Width = 40, Height = 40, CornerRadius = new CornerRadius(12), HorizontalAlignment = HorizontalAlignment.Center };
                if (pic != null) { face.SetResourceReference(Border.BackgroundProperty, "Soft"); face.Child = new Image { Source = pic, Width = 24, Height = 24 }; }
                else { face.Background = new SolidColorBrush(Look.Hex(new[] { "#A3385F", "#B24A2C", "#2F6BB0", "#6A4FB3", "#1F7A5A" }[name.Sum(c => c) % 5])); var l = Look.Text(name.Substring(0, 1).ToUpperInvariant(), 17, "Ink", FontWeights.SemiBold); l.Foreground = Brushes.White; l.HorizontalAlignment = HorizontalAlignment.Center; face.Child = l; }
                var t = Look.Text(m.title, 13); t.MaxWidth = 88; t.Margin = new Thickness(0, 10, 0, 0); t.HorizontalAlignment = HorizontalAlignment.Center;
                var s = new StackPanel(); s.Children.Add(face); s.Children.Add(t); var b = Look.Button(s, m.url, () => Go?.Invoke(m.url), 96, 96); System.Windows.Automation.AutomationProperties.SetName(b, m.title); b.Margin = new Thickness(4); b.MouseEnter += async (x, e) => { await System.Threading.Tasks.Task.Delay(80); if (b.IsMouseOver) Near?.Invoke(m.url); }; pins.Children.Add(b);
            }
        }
    }
}
