#if SELFTEST
using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

namespace Wisp
{
    // Measures YouTube and presses real shortcuts
    partial class MainWindow
    {
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
        static Task Hit(params byte[] keys) => Task.Run(async () => { foreach (var k in keys) { keybd_event(k, 0, 0, IntPtr.Zero); await Task.Delay(30); keybd_event(k, 0, 2, IntPtr.Zero); await Task.Delay(30); } });
        async Task Check(string to)
        {
            void Say(string s) => File.AppendAllText(to, s + "\r\n");
            Store.Set("warn", false);
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "keys") { try { await PressKeys(Say); } catch (Exception e) { Say("FAIL " + e); } Close(); return; }
            async Task Web(string url) { await Current.Ready(); var done = new TaskCompletionSource<bool>(); Current.Core.NavigationCompleted += (s, e) => done.TrySetResult(true); var w = Stopwatch.StartNew(); Navigate(url); await Task.WhenAny(done.Task, Task.Delay(25000)); Say("load " + w.ElapsedMilliseconds + " " + url); }
            void Mem(string n) => Say("MEM " + n + " " + (Engine.Memory() >> 20) + " =" + string.Concat(Engine.Env.GetProcessInfos().Select(p => " " + (Native.InRam(p.ProcessId) >> 20) + p.Kind.ToString().Substring(0, 1))));
            async Task Trim() { Current.Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; await Task.Delay(2500); Current.Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; }
            async Task<string> Js(string c) => await Current.Core.ExecuteScriptAsync(c);
            Store.Set("limit", "No limit");
            await Web("https://example.com/"); await Task.Delay(1500);
            for (var i = 0; i < 3; i++) Say("speed " + await Js("(()=>{const t=performance.now();let a=[];for(let i=0;i<300000;i++)a.push({i,s:'x'+i});a.sort((p,q)=>q.i-p.i);const j=JSON.parse(JSON.stringify(a));let n=0;for(let k=0;k<3e7;k++)n+=k%7;for(let k=0;k<3000;k++){const d=document.createElement('p');d.textContent=k;document.body.append(d);d.offsetHeight}return Math.round(performance.now()-t)})()"));
            await Web("https://www.youtube.com/"); await Task.Delay(25000); Mem("home"); await Trim(); await Task.Delay(2000); Mem("home-trim"); await Task.Delay(20000); Mem("home-later");
            await Web("https://www.youtube.com/watch?v=aqz-KE-bpKQ"); await Task.Delay(4000); await Js("(()=>{const v=document.querySelector('video');if(v){v.muted=true;v.play()}})()"); await Task.Delay(25000);
            var q = "(()=>{const v=document.querySelector('video');if(!v)return 'none '+document.title;const p=v.getVideoPlaybackQuality();return [v.currentTime|0,v.videoWidth,p.totalVideoFrames,p.droppedVideoFrames,v.error&&v.error.code,document.title].join(' ')})()";
            Mem("watch"); Say("video " + await Js(q)); await Trim(); await Task.Delay(2000); Mem("watch-trim"); await Task.Delay(20000); Mem("watch-later"); Say("video " + await Js(q));
            using (var b = new System.Drawing.Bitmap(1024, 768)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(0, 0, 0, 0, b.Size); b.Save(to + ".png"); }
            Close();
        }

        async Task PressKeys(Action<string> say)
        {
            const byte T = 0x54, W = 0x57, Ctrl = 0x11; Activate(); await Task.Delay(1500);
            foreach (var page in new[] { false, true })
            {
                if (page) { Navigate("https://example.com/"); await Task.Delay(6000); Current.View.Focus(); await Task.Delay(800); }
                foreach (var held in new[] { false, true })
                    foreach (var gap in new[] { 700, 120 })
                    {
                        var n = Tabs.Count; var log = "";
                        if (held) keybd_event(Ctrl, 0, 0, IntPtr.Zero);
                        foreach (var k in new[] { T, W, T, W, T, T, W, W })
                        {
                            if (!held) { keybd_event(Ctrl, 0, 0, IntPtr.Zero); await Task.Delay(20); }
                            await Hit(k); if (!held) keybd_event(Ctrl, 0, 2, IntPtr.Zero); n += k == T ? 1 : -1; await Task.Delay(gap);
                            if (gap > 500) log += " " + (char)k + (Tabs.Count == n ? "ok" : "BAD(" + Tabs.Count + "/" + n + " focus " + (Keyboard.FocusedElement?.GetType().Name ?? "none") + " native " + (Native.GetFocus() == new WindowInteropHelper(this).Handle ? "window" : Native.GetFocus() == IntPtr.Zero ? "elsewhere" : "child") + ")");
                        }
                        if (held) keybd_event(Ctrl, 0, 2, IntPtr.Zero); await Task.Delay(1500);
                        say((Tabs.Count == n ? "ok   " : "FAIL ") + (page ? "on a website" : "on a new tab") + (held ? ", Ctrl held" : "") + ", gap " + gap + ": tabs " + Tabs.Count + " want " + n + log);
                    }
            }
        }
    }
}
#endif
