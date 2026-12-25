using System;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Wisp
{
    static class App
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI");
        static string Pipe => "Frostfox-" + Environment.UserName;

        [STAThread]
        static void Main(string[] args)
        {
            ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
            var links = args.Where(a => !a.StartsWith("--")).ToArray();
            Store.Private = args.Contains("--private");
#if SELFTEST
            Store.Main = Store.Data = Path.Combine(Path.GetTempPath(), "wisp-selftest");
            if (!Store.Private && Environment.GetEnvironmentVariable("WISP_KEEP") == null && Directory.Exists(Store.Data)) Directory.Delete(Store.Data, true);
#endif
            var temp = Path.Combine(Path.GetTempPath(), "FrostfoxPrivate");
            if (Store.Private) Store.Data = Path.Combine(temp, Process.GetCurrentProcess().Id.ToString());
            Mutex one = null;
            if (!Store.Private)
            {
                one = new Mutex(true, "Local\\" + Pipe, out var first);
                if (!first) { Send(links); return; }
            }
            // The window does little work but should always answer at once, even while a heavy page loads
            try { using (var me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.AboveNormal; } catch { }
            var app = new Application { ShutdownMode = ShutdownMode.OnLastWindowClose };
            app.DispatcherUnhandledException += (s, e) => { Log(e.Exception); e.Handled = MainWindow.All.Any(w => w.IsLoaded); };
            TaskScheduler.UnobservedTaskException += (s, e) => { Log(e.Exception); e.SetObserved(); };
            // Windows remembers which code runs at the start and gets it ready on another core next time
            Store.Load(); try { System.Runtime.ProfileOptimization.SetProfileRoot(Store.Data); System.Runtime.ProfileOptimization.StartProfile("startup.jit"); } catch { }
            Look.Styles(); Look.Apply();
            try { CoreWebView2Environment.GetAvailableBrowserVersionString(); }
            catch (WebView2RuntimeNotFoundException)
            {
                if (MessageBox.Show("Frostfox needs a free Windows part called WebView2, and this PC doesn't have it. Open Microsoft's download page?", "Frostfox", MessageBoxButton.YesNo) == MessageBoxResult.Yes)
                    Process.Start("https://go.microsoft.com/fwlink/p/?LinkId=2124703");
                return;
            }
            var win = new MainWindow(links);
            if (!Store.Private) { Listen(win); Task.Run(() => { foreach (var n in new[] { "FrostfoxPrivate", "DiglettPrivate", "WispPrivate" }) Clean(Path.Combine(Path.GetTempPath(), n)); }); }
            app.Run(win);
            Store.Flush(); Scripts.Flush();
            if (Store.Private) Wipe(Store.Data);
            GC.KeepAlive(one);
        }

        public static void Log(Exception e) { if (Store.Private) return; try { File.AppendAllText(Path.Combine(Store.Data, "errors.txt"), DateTime.Now + " " + e + "\r\n\r\n"); } catch { } }

        // Private windows keep their files in a temporary folder that is deleted when they close
        static void Wipe(string dir) { for (var i = 0; i < 40 && Directory.Exists(dir); i++) { try { Directory.Delete(dir, true); } catch { Thread.Sleep(250); } } }
        static void Clean(string temp)
        {
            if (!Directory.Exists(temp)) return;
            foreach (var d in Directory.GetDirectories(temp))
                if (!int.TryParse(Path.GetFileName(d), out var id) || !Process.GetProcessesByName("Frostfox").Any(p => p.Id == id)) try { Directory.Delete(d, true); } catch { }
        }

        static void Send(string[] links)
        {
            try { using (var p = new NamedPipeClientStream(".", Pipe, PipeDirection.Out)) { p.Connect(3000); using (var w = new StreamWriter(p)) w.Write(links.Length == 0 ? "\n" : string.Join("\n", links)); } } catch { }
        }
        static void Listen(MainWindow win)
        {
            var t = new Thread(() =>
            {
                while (true)
                    try
                    {
                        using (var p = new NamedPipeServerStream(Pipe, PipeDirection.In, 1, PipeTransmissionMode.Byte))
                        {
                            p.WaitForConnection();
                            using (var r = new StreamReader(p)) { var links = r.ReadToEnd().Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries); win.Dispatcher.BeginInvoke(new Action(() => MainWindow.Me.OpenLinks(links))); }
                        }
                    }
                    catch { Thread.Sleep(500); }
            }) { IsBackground = true };
            t.Start();
        }
    }
}
