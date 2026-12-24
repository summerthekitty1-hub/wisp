using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Web.WebView2.Core;

namespace Wisp
{
    // Keeps video and sound smooth while another program, such as a game, is in front, and keeps everything else out of its way
    static class Play
    {
        class Held { public uint was; }
        static readonly Dictionary<int, Held> held = new Dictionary<int, Held>();
        static bool busy, again; public static int Boosted => held.Count;

        public static async void Balance()
        {
            if (busy) { again = true; return; } busy = true;
            try
            {
                do
                {
                    again = false; var keep = new HashSet<int>();
                    if (Engine.Env != null && Store.On("game") && !MainWindow.All.Any(w => w.IsActive))
                    {
                        foreach (var w in MainWindow.All.ToList()) if (w.Current != null) await w.Current.Watch();
                        var tops = new HashSet<uint>(MainWindow.Every.Where(t => t.Core != null && t.Lively).Select(t => t.Core.FrameId));
                        if (tops.Count > 0)
                            foreach (var p in await Engine.Env.GetProcessExtendedInfosAsync())
                            {
                                var k = p.ProcessInfo.Kind; if (k == CoreWebView2ProcessKind.Renderer ? p.AssociatedFrameInfos.Any(f => { while (f.ParentFrameInfo != null) f = f.ParentFrameInfo; return tops.Contains(f.FrameId); }) : k == CoreWebView2ProcessKind.Browser || k == CoreWebView2ProcessKind.Gpu || k == CoreWebView2ProcessKind.Utility) keep.Add(p.ProcessInfo.ProcessId);
                            }
                        if (MainWindow.All.Any(w => w.IsActive)) keep.Clear();
                    }
                    foreach (var id in held.Keys.Where(i => !keep.Contains(i)).ToList()) { Set(id, held[id].was, false); held.Remove(id); }
                    foreach (var id in keep) { var was = Set(id, 0x8000, true); if (was != 0 && !held.ContainsKey(id)) held[id] = new Held { was = was }; }
                } while (again);
            }
            catch (Exception e) { App.Log(e); }
            finally { busy = false; }
        }

        // A program that fills a whole screen
        public static bool Game()
        {
            var h = GetForegroundWindow(); if (h == IntPtr.Zero) return false; GetWindowThreadProcessId(h, out var id); if (id == System.Diagnostics.Process.GetCurrentProcess().Id) return false;
            var name = new StringBuilder(64); GetClassName(h, name, 64); if (name.ToString() is "WorkerW" or "Progman" or "Shell_TrayWnd" or "XamlExplorerHostIslandWindow" or "MultitaskingViewFrame" or "Windows.UI.Core.CoreWindow") return false;
            return Native.Fills(h);
        }

        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int id);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int n);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern uint GetPriorityClass(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool SetPriorityClass(IntPtr h, uint c);
        [StructLayout(LayoutKind.Sequential)] struct Throttle { public uint Version, Control, State; }
        [DllImport("kernel32.dll")] static extern bool SetProcessInformation(IntPtr h, int what, ref Throttle t, int size);

        // Returns the priority it had before
        static uint Set(int id, uint priority, bool full)
        {
            var h = OpenProcess(0x1200, false, id); if (h == IntPtr.Zero) return 0;
            try
            {
                var was = GetPriorityClass(h); if (priority != 0 && was != priority) SetPriorityClass(h, priority);
                // "full" asks Windows not to slow it down for being in the background
                try { var t = new Throttle { Version = 1, Control = full ? 5u : 0u }; SetProcessInformation(h, 4, ref t, 12); } catch (EntryPointNotFoundException) { }
                return was;
            }
            finally { CloseHandle(h); }
        }
    }
}
