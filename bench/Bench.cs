#if SELFTEST
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;

namespace Wisp
{
    // Times the same steps in two versions of Wisp
    partial class MainWindow
    {
        async Task Check(string to)
        {
            void Say(string s) => File.AppendAllText(to, s + "\r\n");
            double Since() => (DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds;
            bool Up() => Current?.Core != null && Current.View.IsVisible && !Current.Loading && Current.Core.DocumentTitle == "New tab";
            while (!Up()) await Task.Delay(5); Say("start " + (int)Since()); await Task.Delay(6000);
            for (var i = 0; i < 6; i++) { var w = Stopwatch.StartNew(); Open(Pages.Start, true, null); while (!Up()) await Task.Delay(1); Say("newtab " + w.ElapsedMilliseconds); await Task.Delay(3500); }
            foreach (var u in new[] { "Zandvoort", "Real_Madrid_CF", "Monaco" })
            {
                Open(Pages.Start, true, null); await Task.Delay(3500); var done = new TaskCompletionSource<bool>(); Current.Core.NavigationCompleted += (s, e) => done.TrySetResult(true);
                var w = Stopwatch.StartNew(); Navigate("https://en.wikipedia.org/wiki/" + u); await Task.WhenAny(done.Task, Task.Delay(20000)); Say("page " + w.ElapsedMilliseconds);
            }
            for (var i = 0; i < 40; i++) Add(new Tab { Title = "Tab " + i, Url = "https://site" + i + ".com/", Asleep = true }, Tabs.Count);
            await Task.Delay(1500); var d = Stopwatch.StartNew(); for (var i = 0; i < 40; i++) { Current.Title = "Changed " + i; DrawNow(); UpdateLayout(); } Say("draw " + (d.Elapsed.TotalMilliseconds / 40).ToString("0.0"));
            Say("memory " + Engine.Memory() / 1048576); Store.Set("warn", false); Close();
        }
    }
}
#endif
