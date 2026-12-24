#if SELFTEST
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Wisp
{
    // Measures memory in everyday situations
    partial class MainWindow
    {
        async Task Check(string to)
        {
            void Say(string s) => File.AppendAllText(to, s + "\r\n");
            string Parts() => (Native.InRam(Process.GetCurrentProcess().Id) >> 20) + " app" + (Tabs.Any(t => t.Core != null) ? string.Concat(Engine.Env.GetProcessInfos().Select(p => " " + (Native.InRam(p.ProcessId) >> 20) + " " + p.Kind)) : "");
            async Task Size(string name, int wait) { await Task.Delay(wait); Say("MEM " + name + " " + (Engine.Memory() >> 20) + " = " + Parts()); }
            async Task Web(string url) { var w = Stopwatch.StartNew(); await Current.Ready(); var done = new TaskCompletionSource<bool>(); Current.Core.NavigationCompleted += (s, e) => done.TrySetResult(true); Navigate(url); await Task.WhenAny(done.Task, Task.Delay(25000)); Say("load " + url + " " + w.ElapsedMilliseconds); }
            Store.Set("limit", "No limit"); Say("start " + (int)(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds); await Size("start", 10000);
            var n = Stopwatch.StartNew(); Open(Pages.Start, true, null); UpdateLayout(); Say("newtab " + n.ElapsedMilliseconds);
            await Web("https://en.wikipedia.org/wiki/Zandvoort"); await Size("one-wikipedia", 20000);
            await Web("https://www.youtube.com/"); await Size("one-youtube", 20000);
            await Web("https://en.wikipedia.org/wiki/Monaco"); foreach (var u in new[] { "Real_Madrid_CF", "Max_Verstappen", "Formula_One", "Web_browser" }) { Open(Pages.Start, true, null); await Web("https://en.wikipedia.org/wiki/" + u); }
            await Size("five-tabs", 20000); Store.Set("limit", "200 MB"); await Size("five-tabs-limit", 75000); Say("still loaded " + Tabs.Count(t => t.View != null) + " of " + Tabs.Count);
            Open(Pages.Start, true, null); foreach (var t in Tabs.ToList()) if (t != Current) Close(t); await Size("all-closed", 10000); await Web("https://en.wikipedia.org/wiki/Zandvoort"); Say("again " + Current.Title); await Size("again", 15000);
            Store.Set("warn", false); Close();
        }
    }
}
#endif
