using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Wpf;

namespace Wisp
{
    partial class MainWindow
    {
        FrameworkElement ExtFace(Ext x, double size)
        {
            var pic = Pages.Picture(x.Icon); if (pic != null) return new Image { Source = pic, Width = size, Height = size };
            return Look.Icon(Look.Icons.Puzzle, size);
        }

        // Toolbar buttons for pinned extensions, plus one button for all of them
        void ExtensionButtons()
        {
            pins.Children.Clear(); var mine = Extensions.All.ToList();
                        foreach (var x in mine.Where(e => e.Pinned && e.Enabled && (e.Popup != null || e.Options != null || e.Click))) { Button b = null; b = Look.Button(ExtFace(x, 16), x.Name, () => Press(x, b), 36, 36, "Round"); pins.Children.Add(b); }
            Update();
        }

        void ExtensionsCard()
        {
            var s = new StackPanel();
            foreach (var x in Extensions.All)
            {
                var g = new StackPanel { Orientation = Orientation.Horizontal }; g.Children.Add(ExtFace(x, 16)); var t = Look.Text(x.Name, Look.RowSize); t.MaxWidth = 230; t.Margin = new Thickness(9, 0, 0, 0); g.Children.Add(t);
                var b = Look.Button(g, null, () => Do(() => Press(x, puzzle)), double.NaN, 32); System.Windows.Automation.AutomationProperties.SetName(b, x.Name); b.HorizontalContentAlignment = HorizontalAlignment.Left; b.Padding = new Thickness(6, 0, 6, 0); b.IsEnabled = x.Enabled; s.Children.Add(b);
            }
            if (s.Children.Count > 0) s.Children.Add(Look.Rule()); else s.Children.Add(Look.Row("Get extensions", "", () => Do(() => Open("https://chromewebstore.google.com/category/extensions", true, Current))));
            s.Children.Add(Look.Row("Manage extensions", "", () => Do(() => OpenOwn("extensions"))));
            Pop(puzzle, s, 310);
        }

        void Press(Ext x, FrameworkElement at)
        {
            if (x.Popup != null) new ExtPopup(this, x, at).Show();
            else if (x.Options != null) Open($"chrome-extension://{x.Id}/{x.Options.TrimStart('/')}", true, Current);
            else if (x.Click) Tap(x);
            else OpenOwn("extensions");
        }

        // Tells an extension without a popup that its button was pressed
        async void Tap(Ext x)
        {
            var v = new WebView2 { Width = 10, Height = 10, Visibility = Visibility.Hidden, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
            try { Views.Children.Add(v); await v.EnsureCoreWebView2Async(Engine.Env); v.CoreWebView2.NewWindowRequested += (o, a) => { a.Handled = true; Open(a.Uri, true, Current); }; v.CoreWebView2.Navigate("chrome-extension://" + x.Id + "/wisp-click.html"); await Task.Delay(2000); }
            catch (Exception e) { App.Log(e); }
            finally { Views.Children.Remove(v); v.Dispose(); }
        }

        public async Task AddExtension(string id, string folder)
        {
            if (Engine.Profile == null) return;
            Tuple<string, string, string> got = null;
            try
            {
                addExt.IsEnabled = false; if (id == null && folder == null) return;
                if (id == "dhdgffkkebhmkfjojejmpbldmpobfkfo" && Look.Ask(this, "Frostfox can run scripts by itself", "Tampermonkey can't run scripts here, but Frostfox has its own script manager that does the same job. You can add scripts from Greasy Fork or paste your own.", "Open Scripts", "Add Tampermonkey anyway")) { OpenOwn("scripts"); return; }
                got = id != null ? await Extensions.Fetch(id) : Extensions.Read(folder);
                if (!Look.Ask(this, "Add " + got.Item2 + "?", got.Item3, "Add extension")) { Extensions.Drop(got.Item1); return; }
                await Extensions.Add(got.Item1, id); Update();
            }
            catch (Exception e) { App.Log(e); if (got != null) Extensions.Drop(got.Item1); Look.Ask(this, "Couldn't add the extension", e is FileNotFoundException ? "That folder has no manifest.json file in it." : e.Message, "OK", null); }
            finally { addExt.IsEnabled = true; }
        }
    }

    // The little window an extension opens from its toolbar button
    class ExtPopup : Window
    {
        readonly WebView2 view = new WebView2(); bool gone;
        public ExtPopup(MainWindow owner, Ext x, FrameworkElement at)
        {
            Owner = owner; WindowStyle = WindowStyle.None; ResizeMode = ResizeMode.NoResize; ShowInTaskbar = false; Title = x.Name; Width = 360; Height = 200; WindowStartupLocation = WindowStartupLocation.Manual;
            this.Res(BackgroundProperty, "Pop"); WindowChrome.SetWindowChrome(this, new WindowChrome { CaptionHeight = 0, GlassFrameThickness = new Thickness(0, 0, 0, 1), ResizeBorderThickness = new Thickness(0) });
            var dpi = VisualTreeHelper.GetDpi(owner); var p = at.PointToScreen(new Point(at.ActualWidth, at.ActualHeight)); var edge = p.X / dpi.DpiScaleX; Top = p.Y / dpi.DpiScaleY + 6; Left = edge - Width;
            Content = view;
            Deactivated += (s, e) => Shut(); Closed += (s, e) => { gone = true; view.Dispose(); };
            Loaded += async (s, e) =>
            {
                try
                {
                    await view.EnsureCoreWebView2Async(Engine.Env); var c = view.CoreWebView2; c.Settings.AreDefaultContextMenusEnabled = false; c.Settings.IsStatusBarEnabled = false;
                    c.NewWindowRequested += (o, a) => { a.Handled = true; owner.Open(a.Uri, true, owner.Current); Shut(); }; c.WindowCloseRequested += (o, a) => Shut();
                    await c.AddScriptToExecuteOnDocumentCreatedAsync(Extensions.Helper);
#if SELFTEST
                    await c.AddScriptToExecuteOnDocumentCreatedAsync("window.__e=[];addEventListener('error',e=>__e.push('ERR '+e.message));addEventListener('unhandledrejection',e=>__e.push('REJ '+((e.reason&&(e.reason.message||e.reason))+'')))");
#endif
                    c.Navigate($"chrome-extension://{x.Id}/{x.Popup.TrimStart('/')}");
                    for (var i = 0; i < 40 && !gone; i++)
                    {
                        await Task.Delay(i < 12 ? 60 : 300); if (gone) return;
                        var r = Regex.Matches(await c.ExecuteScriptAsync("(()=>{const b=document.body,h=document.documentElement;if(!b)return[0,0];const o=b.getBoundingClientRect(),w=h.style.width;h.style.width='max-content';const n=Math.max(b.scrollWidth,b.getBoundingClientRect().width);h.style.width=w;return[Math.ceil(n),Math.ceil(Math.max(o.height+o.top,b.scrollHeight))]})()"), @"\d+"); if (r.Count < 2 || gone) continue;
                        double w = Math.Min(800, Math.Max(120, int.Parse(r[0].Value))), h = Math.Min(600, Math.Max(60, int.Parse(r[1].Value)));
                        if (Math.Abs(w - Width) > 1 || Math.Abs(h - Height) > 1) { Width = w; Height = h; Left = Math.Max(8, edge - w); }
                    }
                }
                catch (Exception ex) { if (!gone) App.Log(ex); }
            };
        }
#if SELFTEST
        public async Task<string> Ask(string code) => await view.CoreWebView2.CallDevToolsProtocolMethodAsync("Runtime.evaluate", Store.Json.Serialize(new { expression = code, awaitPromise = true, returnByValue = true }));
#endif
        void Shut() { if (!gone) { gone = true; Dispatcher.BeginInvoke(new Action(Close)); } }
    }
}
