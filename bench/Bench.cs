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
            async Task Web(string url) { Warm(); await Current.Ready(); var done = new TaskCompletionSource<bool>(); Current.Core.NavigationCompleted += (s, e) => done.TrySetResult(true); var w = Stopwatch.StartNew(); Navigate(url); await Task.WhenAny(done.Task, Task.Delay(25000)); Say("load " + w.ElapsedMilliseconds + " " + url); }
            void Mem(string n) => Say("MEM " + n + " " + (Engine.Memory() >> 20) + " =" + string.Concat(Engine.Env.GetProcessInfos().Select(p => " " + (Native.InRam(p.ProcessId) >> 20) + p.Kind.ToString().Substring(0, 1))));
            async Task Trim() { Current.Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Low; await Task.Delay(2500); Current.Core.MemoryUsageTargetLevel = CoreWebView2MemoryUsageTargetLevel.Normal; }
            async Task<string> Js(string c) => await Current.Core.ExecuteScriptAsync(c);
            long Commit() { long n = Process.GetCurrentProcess().PrivateMemorySize64; foreach (var p in Engine.Env.GetProcessInfos()) try { n += Process.GetProcessById(p.ProcessId).PrivateMemorySize64; } catch { } return n >> 20; }
            Store.Set("limit", "No limit");
            await Web("https://www.youtube.com/"); await Task.Delay(20000); Mem("home"); Say("commit " + Commit()); await Trim(); await Task.Delay(1500); Mem("home-trim"); Say("commit " + Commit());
            var scroll = Stopwatch.StartNew(); Say("busy ms after trim " + await Js("(()=>{const t=performance.now();for(const e of document.querySelectorAll('*'))e.getBoundingClientRect();document.body.style.width='90%';document.body.offsetHeight;document.body.style.width='';document.body.offsetHeight;return Math.round(performance.now()-t)})()"));
            Store.Set("limit", "200 MB");
            foreach (var u in new[] { "https://www.youtube.com/", "https://www.youtube.com/watch?v=aqz-KE-bpKQ", "https://www.reddit.com/", "https://www.twitch.tv/" }) { await Web(u); await Task.Delay(9000); Mem("auto-9s"); await Task.Delay(21000); Mem("auto-30s " + Current.Title); }
            // a video made on the spot, with frames counted before, during and after memory is handed back
            Store.Set("limit", "No limit"); await Web("https://example.com/"); await Js("(async()=>{const c=document.createElement('canvas');c.width=1280;c.height=720;const g=c.getContext('2d');let n=0;const draw=setInterval(()=>{n++;for(let i=0;i<60;i++){g.fillStyle='hsl('+(n*3+i*6)+' 80% 50%)';g.fillRect((i*137+n*5)%1280,(i*71+n*3)%720,160,90)}},33);const r=new MediaRecorder(c.captureStream(30),{mimeType:'video/webm;codecs=vp8'});const b=[];r.ondataavailable=e=>b.push(e.data);r.onstop=()=>{clearInterval(draw);document.body.innerHTML='<video muted autoplay loop style=\"width:900px\"></video>';const v=document.querySelector('video');v.src=URL.createObjectURL(new Blob(b));v.play()};r.start();setTimeout(()=>r.stop(),12000)})()"); await Task.Delay(12000);
            for (var i = 0; i < 30 && !(await Js("document.querySelector('video')&&document.querySelector('video').currentTime>3")).Contains("true"); i++) await Task.Delay(1000);
            async Task Frames(string n) { var q = "(()=>{const v=document.querySelector('video');if(!v)return'no video';const p=v.getVideoPlaybackQuality();return [v.currentTime.toFixed(1),p.totalVideoFrames,p.droppedVideoFrames].join(' ')})()"; Say("video " + n + " " + await Js(q)); }
            await Frames("start"); await Task.Delay(10000); await Frames("10s normal"); await Trim(); await Task.Delay(500); await Frames("just after trim"); await Task.Delay(7000); await Frames("10s with trim"); Mem("video");
            Close();
        }

        async Task PressKeys(Action<string> say)
        {
            const byte T = 0x54, W = 0x57, Ctrl = 0x11; Activate(); await Task.Delay(1500);
            Navigate("https://example.com/"); await Task.Delay(6000);
            foreach (var round in new[] { 1, 2 })
            {
                Open(Pages.Start, true, null); await Task.Delay(700); Close(Current); await Task.Delay(1200); Native.SetFocus(Current.View.Handle); await Task.Delay(200); var had = Tabs.Count;
                keybd_event(Ctrl, 0, 0, IntPtr.Zero); await Hit(T); keybd_event(Ctrl, 0, 2, IntPtr.Zero); await Task.Delay(1200); say((Tabs.Count == had + 1 ? "ok   " : "FAIL ") + "ctrl+t with the focus stuck on the page frame, round " + round); while (Tabs.Count > had) Close(Current); await Task.Delay(800);
            }
            Open(Pages.Start, true, null); Close(Tabs[0]); await Task.Delay(800);
            foreach (var round in new[] { 1, 2, 3 })
            {
                async Task Combo(byte k) { keybd_event(Ctrl, 0, 0, IntPtr.Zero); await Task.Delay(20); await Hit(k); keybd_event(Ctrl, 0, 2, IntPtr.Zero); await Task.Delay(1000); }
                var had = Tabs.Count; await Combo(T); await Hit(0x45, 0x58, 0x41, 0x4D, 0x50, 0x4C, 0x45, 0xBE, 0x43, 0x4F, 0x4D, 0x0D); await Task.Delay(5000); var at = Current.Url; await Combo(W);
                var state = "after closing: focus " + (Keyboard.FocusedElement?.GetType().Name ?? "none") + ", native " + (Native.GetFocus() == new WindowInteropHelper(this).Handle ? "window" : Native.GetFocus() == IntPtr.Zero ? "nowhere" : "child") + ", active " + IsActive;
                await Combo(T); say((Tabs.Count == had + 1 ? "ok   " : "FAIL ") + "new tab, open " + at + ", close it, ctrl+t: tabs " + Tabs.Count + " want " + (had + 1) + " " + state); while (Tabs.Count > had) Close(Current); await Task.Delay(1000);
            }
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
