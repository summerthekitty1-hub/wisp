using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Wisp
{
    // The bookmarks bar
    partial class MainWindow
    {
        const string Folder = "M2.5 5.2V13.5a1 1 0 0 0 1 1h11a1 1 0 0 0 1-1V6.7a1 1 0 0 0-1-1H9L7.4 4.2H3.5a1 1 0 0 0-1 1z", More = "M4.5 4.5 9 9l-4.5 4.5M9.5 4.5 14 9l-4.5 4.5";
        List<FrameworkElement> barItems = new List<FrameworkElement>(); List<object> barWhat = new List<object>(); Button barMore; Panel barRow;

        public void MarksBar()
        {
            markRow.Visibility = Store.On("marks") && !full ? Visibility.Visible : Visibility.Collapsed; toolRow.BorderThickness = new Thickness(0, 1, 0, Store.On("marks") ? 0 : 1); topRow.BorderThickness = new Thickness(0, 0, 0, (Bar || Side) && !Store.On("marks") ? 1 : 0); barItems.Clear(); barWhat.Clear(); barRow = null; if (markRow.Visibility != Visibility.Visible) { markRow.Child = null; return; }
            var all = new DockPanel { Height = 26, Margin = new Thickness(6, 0, 4, 0), LastChildFill = true };
            if (Store.Marks.Count == 0)
            {
                var hint = Look.Text("Bookmarks show up here. Click the star on a page to add it.", 12, "Muted"); hint.Margin = new Thickness(5, 0, 6, 0); DockPanel.SetDock(hint, Dock.Left); all.Children.Add(hint);
                var b = Look.Button(Look.Text("Import from another browser", 12, "Accent"), null, () => OpenOwn("bookmarks"), double.NaN, 24); b.Padding = new Thickness(8, 0, 8, 0); b.HorizontalAlignment = HorizontalAlignment.Left; all.Children.Add(b); markRow.Child = all; return;
            }
            if (!iconsAsked) { iconsAsked = true; MarkIcons(); }
            barMore = Look.Button(Look.Icon(More, 16), "More bookmarks", () => MarksCard(barMore, null, barWhat.Where((w, i) => barItems[i].Visibility != Visibility.Visible).ToList(), true), 30, 24); DockPanel.SetDock(barMore, Dock.Right); all.Children.Add(barMore);
            barRow = new StackPanel { Orientation = Orientation.Horizontal, ClipToBounds = true };
            foreach (var what in Inside(null).Take(80))
            {
                var folder = what as string; var m = what as Store.Mark; var name = folder ?? m.title; var icons = m != null && Store.On("markIcons");
                var c = new StackPanel { Orientation = Orientation.Horizontal }; c.Children.Add(folder != null ? Look.Icon(Folder, 16) : MarkFace(m)); if (!icons) { var t = Look.Text(name, 12); t.MaxWidth = 134; t.Margin = new Thickness(4, 0, 0, 0); c.Children.Add(t); }
                Button b = null; b = Look.Button(c, folder != null ? name : m.title + "\n" + m.url, () => { if (folder != null) MarksCard(b, folder, Inside(folder), false); else Current?.Go(m.url); }, double.NaN, 24); b.Padding = new Thickness(3, 0, 3, 0); AutomationProperties.SetName(b, name);
                Wire(b, what); barRow.Children.Add(b); barItems.Add(b); barWhat.Add(what);
            }
            all.Children.Add(barRow); markRow.Child = all; FitBar();
        }
        // Whatever doesn't fit goes behind the arrow
        void FitBar()
        {
            if (barRow == null || barItems.Count == 0) return; var room = markRow.ActualWidth > 0 ? markRow.ActualWidth - 10 : ActualWidth - 10; if (room <= 0) return;
            var need = new List<double>(); foreach (var b in barItems) { b.Visibility = Visibility.Visible; b.Measure(new Size(double.PositiveInfinity, 24)); need.Add(b.DesiredSize.Width); }
            var over = need.Sum() > room || Inside(null).Count > barItems.Count; barMore.Visibility = over ? Visibility.Visible : Visibility.Collapsed; if (over) room -= 30;
            double x = 0; for (var i = 0; i < need.Count; i++) { x += need[i]; barItems[i].Visibility = x <= room ? Visibility.Visible : Visibility.Collapsed; }
        }

        // The folders (as names with their path) and bookmarks directly inside a folder, in order
        static List<object> Inside(string folder)
        {
            var list = new List<object>(); var seen = new HashSet<string>(); var head = folder == null ? "" : folder + "/";
            foreach (var m in Store.Marks)
                if (m.folder == folder) list.Add(m);
                else if (m.folder != null && m.folder.StartsWith(head, StringComparison.Ordinal)) { var cut = m.folder.IndexOf('/', head.Length); var f = cut < 0 ? m.folder : m.folder.Substring(0, cut); if (seen.Add(f)) list.Add(f); }
            return list;
        }
        static string Last(string folder) => folder.Substring(folder.LastIndexOf('/') + 1);

        FrameworkElement MarkFace(Store.Mark m)
        {
            var at = Uri.TryCreate(m.url, UriKind.Absolute, out var w) ? w.Host : null; var pic = at != null && Pages.Doubtful(at) ? StartPage.Fetched(at) ?? Pages.SavedIcon(m.url) : Pages.SavedIcon(m.url); if (pic != null) return new Image { Source = pic, Width = 16, Height = 16 };
            var name = Uri.TryCreate(m.url, UriKind.Absolute, out var u) ? u.Host : m.title; if (name.StartsWith("www.")) name = name.Substring(4); if (name == "") name = "?";
            var l = Look.Text(name.Substring(0, 1).ToUpperInvariant(), 10, "Ink", FontWeights.SemiBold); l.Foreground = Brushes.White; l.HorizontalAlignment = HorizontalAlignment.Center;
            return new Border { Width = 16, Height = 16, CornerRadius = new CornerRadius(4), Background = new SolidColorBrush(Look.Hex(new[] { "#A3385F", "#B24A2C", "#2F6BB0", "#6A4FB3", "#1F7A5A" }[name.Sum(c => c) % 5])), Child = l };
        }

        // Bookmarks without a proper icon get one straight from their site: once, a few at a time, right after the window has opened
        bool redraw; static bool iconsAsked;
        public static void NewMarks() { iconsAsked = false; }
        public async void MarkIcons()
        {
            await Task.Delay(600); if (Store.Private || !Store.On("marks")) return; var got = 0;
            var hosts = Store.Marks.OrderBy(m => m.folder != null).Where(m => m.url.StartsWith("http")).Select(m => new { m.url, host = Uri.TryCreate(m.url, UriKind.Absolute, out var u) ? u.Host : null }).Where(x => x.host != null).GroupBy(x => x.host).Select(g => g.First()).Where(x => Pages.Doubtful(x.host)).Take(150).ToList();
            var next = 0; async Task Work() { while (next < hosts.Count) { var x = hosts[next++]; if (await StartPage.FetchOne(x.host, x.url)) { got++; if (!redraw) { redraw = true; await Task.Delay(250); redraw = false; MarksBar(); } } } }
            await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Work()));
        }

        void Wire(FrameworkElement b, object what)
        {
            var m = what as Store.Mark;
            b.PreviewMouseDown += (o, e) => { if (m == null || e.ChangedButton != MouseButton.Middle) return; e.Handled = true; Open(m.url, false, Current); };
            b.PreviewMouseRightButtonUp += (o, e) => { e.Handled = true; if (cards.Any(p => p.IsOpen)) CloseCards(); shutFor = null; MarkMenu(b, what); };
            if (m != null) b.MouseEnter += async (o, e) => { if (Current?.OnStart != true) return; await Task.Delay(80); if (b.IsMouseOver && Current?.OnStart == true) { Warm(); Current.Guess(m.url); } };
        }
        public void ShortcutMenu(FrameworkElement at, Store.Shortcut x, StartPage page)
        {
            var s = new StackPanel();
            s.Children.Add(Look.Row("Open in a new tab", "", () => Do(() => Open(x.url, true, null))));
            if (!Store.Private) { s.Children.Add(Look.Row("Edit", "", () => Do(() => page.Change(x)))); s.Children.Add(Look.Row("Remove", "", () => Do(() => page.Remove(x)))); }
            shutFor = null; Pop(at, s, 220, false);
        }
        void MarkMenu(FrameworkElement at, object what)
        {
            var s = new StackPanel();
            if (what is Store.Mark m)
            {
                s.Children.Add(Look.Row("Open in a new tab", "", () => Do(() => Open(m.url, true, Current))));
                s.Children.Add(Look.Row("Rename", "", () => Do(() => { var n = Look.AskText(this, "Rename bookmark", m.title, "Save"); if (n != null) Store.Rename(m, n); })));
                s.Children.Add(Look.Row("Remove", "", () => Do(() => Store.RemoveMark(m.url))));
            }
            else if (what is string f) s.Children.Add(Look.Row("Remove folder", "", () => Do(() => { var n = Store.Marks.Count(x => x.folder == f || x.folder?.StartsWith(f + "/") == true); if (Look.Ask(this, "Remove " + Last(f) + "?", "This removes the folder and the " + (n == 1 ? "bookmark" : n + " bookmarks") + " in it from Frostfox. It can't be undone.", "Remove")) Store.RemoveFolder(f); })));
            s.Children.Add(Look.Row("Hide the bookmarks bar", "Ctrl+Shift+B", () => Do(() => Store.Set("marks", false))));
            Pop(at, s, 280, false);
        }

        void MarksCard(FrameworkElement at, string folder, List<object> what, bool right)
        {
            var s = new StackPanel(); var scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, MaxHeight = Math.Max(200, Math.Min(560, ActualHeight - 160)), Content = s, Focusable = false };
            var trail = new Stack<KeyValuePair<string, List<object>>>();
            void Fill(string here, List<object> list)
            {
                s.Children.Clear(); scroll.ScrollToTop();
                if (trail.Count > 0) s.Children.Add(Look.Row("\u2039  " + Last(here), "", () => { var up = trail.Pop(); Fill(up.Key, up.Value); }));
                foreach (var w in list.Take(400))
                {
                    var f = w as string; var m = w as Store.Mark; var g = new DockPanel(); var face = f != null ? Look.Icon(Folder, 16) : MarkFace(m); face.Margin = new Thickness(0, 0, 9, 0); g.Children.Add(face);
                    if (f != null) { var n = Look.Icon(Look.Icons.Next, 15); DockPanel.SetDock(n, Dock.Right); g.Children.Add(n); } g.Children.Add(Look.Text(f != null ? Last(f) : m.title, Look.RowSize));
                    var b = Look.Button(g, f != null ? null : m.url, () => { if (f != null) { trail.Push(new KeyValuePair<string, List<object>>(here, list)); Fill(f, Inside(f)); } else Do(() => Current?.Go(m.url)); }, double.NaN, 30); b.HorizontalContentAlignment = HorizontalAlignment.Stretch; b.Padding = new Thickness(6, 0, 6, 0); AutomationProperties.SetName(b, f != null ? Last(f) : m.title);
                    if (m != null) { b.PreviewMouseDown += (o, e) => { if (e.ChangedButton == MouseButton.Middle) { e.Handled = true; Open(m.url, false, Current); } }; } s.Children.Add(b);
                }
            }
            Fill(folder, what); Pop(at, scroll, 320, right);
        }
    }
}
