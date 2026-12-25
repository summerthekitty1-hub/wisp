#if SELFTEST
using System;
using System.Collections.Generic;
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
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out Native.Box b);
        [DllImport("user32.dll")] static extern void keybd_event(byte vk, byte scan, int flags, IntPtr extra);
        static Task Hit(params byte[] keys) => Task.Run(async () => { foreach (var k in keys) { keybd_event(k, 0, 0, IntPtr.Zero); await Task.Delay(30); keybd_event(k, 0, 2, IntPtr.Zero); await Task.Delay(30); } });
        async Task Check(string to)
        {
            void Say(string s) => File.AppendAllText(to, s + "\r\n");
            Store.Set("warn", false);
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "game") { try { await Gaming(Say); } catch (Exception e) { Say("Z FAIL " + e); } Process.GetProcessesByName("fakegame").ToList().ForEach(p => p.Kill()); Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "cpu") { try { await Cpu(Say); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "disk") { try { await Disk(Say); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "twitch") { try { await Twitch(Say); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "video") { try { await Video(Say); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "mem") { try { await Weigh(Say, to); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "ext") { try { await Exts(Say, to); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "smooth") { try { await Smooth(Say); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "perf") { Say("Z speed engine ready after start " + (int)(DateTime.Now - Process.GetCurrentProcess().StartTime).TotalMilliseconds + "ms"); try { await Perf(Say, to); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
            if (Environment.GetEnvironmentVariable("WISP_MODE") == "tabs") { try { await Speed(Say, to); } catch (Exception e) { Say("Z FAIL " + e); } Close(); return; }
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

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetProcessIoCounters(IntPtr h, ulong[] c);
        // What each way of saving memory costs: disk work, and how long pages take with few and many tabs open
        async Task Disk(Action<string> say)
        {
            Activate(); await Task.Delay(1500); var pin = new PerformanceCounter("Memory", "Pages Input/sec"); var pout = new PerformanceCounter("Memory", "Pages Output/sec");
            long[] Now() { long r = 0, w = 0; foreach (var id in Engine.Env.GetProcessInfos().Select(p => p.ProcessId).Concat(new[] { Process.GetCurrentProcess().Id })) try { var c = new ulong[6]; using (var p = Process.GetProcessById(id)) GetProcessIoCounters(p.Handle, c); r += (long)c[3]; w += (long)c[4]; } catch { } return new[] { pin.RawValue * 4 >> 10, pout.RawValue * 4 >> 10, r >> 20, w >> 20 }; }
            string Since(long[] a) { var b = Now(); return "paged in " + (b[0] - a[0]) + " MB, out " + (b[1] - a[1]) + " MB, files read " + (b[2] - a[2]) + ", written " + (b[3] - a[3]); }
            async Task<long> Load(string u) { var w = Stopwatch.StartNew(); Open(u, true, null); var t = Current; while (t.Opened == DateTime.MaxValue && w.ElapsedMilliseconds < 20000) await Task.Delay(5); return w.ElapsedMilliseconds; }
            var probes = new[] { "https://en.wikipedia.org/wiki/Zandvoort", "https://github.com/dotnet/runtime", "https://news.ycombinator.com/", "https://www.reddit.com/" }; var many = new[] { "https://www.youtube.com/", "https://www.bbc.com/", "https://github.com/dotnet/wpf", "https://en.wikipedia.org/wiki/New_York_City", "https://www.cnn.com/", "https://www.theverge.com/" };
            async Task<string> Probe() { var l = ""; foreach (var p in probes) { l += " " + await Load(p); await Task.Delay(700); Close(Current); await Task.Delay(500); } return l; }
            // Memory the programs asked for that isn't in RAM; it grows when something is pushed out to the disk
            long Outside() { long n = 0; foreach (var id in Engine.Env.GetProcessInfos().Select(p => p.ProcessId).Concat(new[] { Process.GetCurrentProcess().Id })) try { using (var p = Process.GetProcessById(id)) n += p.PrivateMemorySize64 - Native.InRam(id); } catch { } return n >> 20; }
            var z = Now(); await Task.Delay(45000); say("Z load only a new tab, 45s: " + Since(z));
            foreach (var way in new[] { "warm up", "awake", "final", "awake", "final" })
            {
                Store.Set("limit", way == "awake" ? "No limit" : "200 MB"); while (Tabs.Count > 1) Close(Current); await Task.Delay(3000);
                var a = Now(); var few = await Probe(); foreach (var u in many) { await Load(u); await Task.Delay(1500); } var opened = Since(a); var mb1 = Engine.Memory() >> 20; var o1 = Outside();
                a = Now(); await Task.Delay(45000); var sat = Since(a); var mb2 = Engine.Memory() >> 20; var o2 = Outside(); a = Now(); var lot = await Probe(); var probed = Since(a);
                a = Now(); var sw = ""; foreach (var t in Tabs.Skip(1).ToList()) { var w = Stopwatch.StartNew(); Show(t); await Task.WhenAny(t.Core == null ? Task.Delay(1) : t.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1))))\",\"awaitPromise\":true}"), Task.Delay(5000)); sw += " " + w.ElapsedMilliseconds; await Task.Delay(1500); }
                say("Z speed " + way + ": 1 tab" + few + " | 7 tabs" + lot + " | switching" + sw); say("Z weigh " + way + ": after opening " + mb1 + " MB (outside RAM " + o1 + "), 45s later " + mb2 + " MB (outside " + o2 + "), sleeping " + Tabs.Count(t => t.Asleep)); say("Z load " + way + " opening: " + opened + " | sitting: " + sat + " | loading more: " + probed + " | switching: " + Since(a));
            }
            for (var i = 1; i <= 5; i++) { z = Now(); await Task.Delay(60000); say("Z load left alone, minute " + i + ": " + Since(z) + ", " + (Engine.Memory() >> 20) + " MB, outside " + Outside()); }
            say("Z ok   done");
        }
        // A video in front, alone and with other tabs: memory by part, and frames missed while cleaning up
        async Task Twitch(Action<string> say)
        {
            Activate(); await Task.Delay(1500); async Task<string> Js(string c) => await Current.Core.ExecuteScriptAsync(c);
            async Task Mem(string n)
            {
                var who = ""; try { foreach (var p in (await Engine.Env.GetProcessExtendedInfosAsync()).OrderBy(p => p.ProcessInfo.Kind)) who += " " + (Native.InRam(p.ProcessInfo.ProcessId) >> 20) + p.ProcessInfo.Kind.ToString().Substring(0, 1) + (p.AssociatedFrameInfos.Count > 0 ? "(" + string.Join(",", p.AssociatedFrameInfos.Select(f => Uri.TryCreate(f.Source, UriKind.Absolute, out var u) ? u.Host : "?").Distinct().Take(3)) + ")" : ""); } catch (Exception e) { who = e.Message; }
                say("Z weigh " + n + ": " + (Engine.Memory() >> 20) + " MB = own " + (Native.InRam(Process.GetCurrentProcess().Id) >> 20) + who + " " + await Js("(()=>{const v=document.querySelector('video'),m=performance.memory,b=v&&v.buffered,p=v&&v.getVideoPlaybackQuality();return 'heap '+(m.usedJSHeapSize/1048576|0)+' of '+(m.totalJSHeapSize/1048576|0)+', nodes '+document.getElementsByTagName('*').length+', video '+(v?(v.paused?'paused ':'playing ')+v.videoHeight+'p at '+v.currentTime.toFixed(0)+' buffered '+(b.length?b.start(0).toFixed(0)+'-'+b.end(b.length-1).toFixed(0):'none')+' frames '+p.totalVideoFrames+' dropped '+p.droppedVideoFrames:'none')})()"));
            }
            Navigate("https://www.twitch.tv/directory/all"); await Task.Delay(15000); var link = await Js("[...document.querySelectorAll('a[data-a-target=\"preview-card-image-link\"],article a')].map(a=>a.href).find(h=>/twitch\\.tv\\/[a-z0-9_]+$/i.test(h))||''"); link = link.Trim('"'); say("Z load channel " + link);
            var way = Environment.GetEnvironmentVariable("WISP_WAY") ?? ""; var name = link == "" ? "monstercat" : link.Substring(link.LastIndexOf('/') + 1); var purge = way.Contains("purge"); var first = Current; Open(way.Contains("player") ? "https://player.twitch.tv/?channel=" + name + "&enableExtensions=false&muted=false&parent=twitch.tv&player=popout&volume=0.5" : "https://www.twitch.tv/" + name, true, null); Close(first);
            if (way.StartsWith("long"))
            {
                await Task.Delay(8000); try { await Current.Core.ExecuteScriptAsync("document.querySelector('[data-a-target=content-classification-gate-overlay-start-watching-button]')?.click()"); } catch { }
                await Task.Delay(12000); if (way.Contains("full")) await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"document.querySelector('.video-player__container,.video-player,video').requestFullscreen()\",\"userGesture\":true}");
                await Mem("minute 0"); var most = 0L; var sum = 0L; var n = 0; long Commit() { long c = Process.GetCurrentProcess().PrivateMemorySize64; foreach (var p in Engine.Env.GetProcessInfos()) try { c += Process.GetProcessById(p.ProcessId).PrivateMemorySize64; } catch { } return c >> 20; }
                double Cpu() { var c = 0.0; foreach (var p in Engine.Env.GetProcessInfos()) try { c += Process.GetProcessById(p.ProcessId).TotalProcessorTime.TotalSeconds; } catch { } return c; } var c0 = Cpu(); var w0 = Stopwatch.StartNew(); var csum = 0L;
                for (var i = 1; i <= 9; i++)
                {
                    for (var k = 0; k < 12; k++) { await Task.Delay(5000); var m = Engine.Memory() >> 20; most = Math.Max(most, m); if (i > 3) { sum += m; csum += Commit(); n++; } }
                    await Mem("minute " + i); var t = Stopwatch.StartNew();
                    if (way.Contains("gc")) await Task.WhenAny(Current.Core.CallDevToolsProtocolMethodAsync("HeapProfiler.collectGarbage", "{}"), Task.Delay(4000));
                    if (way.Contains("press")) await Task.WhenAny(Current.Core.CallDevToolsProtocolMethodAsync("Memory.simulatePressureNotification", "{\"level\":\"critical\"}"), Task.Delay(4000));
                    if (way.Contains("gc") || way.Contains("press")) { var ms = t.ElapsedMilliseconds; await Task.Delay(3000); say("Z load cleaned in " + ms + "ms, now " + (Engine.Memory() >> 20) + " MB"); }
                }
                var cpu = (Cpu() - c0) / w0.Elapsed.TotalSeconds * 100;
                var js = "(()=>{const r=[];for(let k=0;k<8;k++){const t=performance.now();let s=0;const m=new Map;for(let i=0;i<300000;i++){const o={a:i,b:'x'+i%997};m.set(o.b,(m.get(o.b)||0)+o.a);s+=Math.sqrt(i)*o.a%7}const a=Array.from({length:200000},(_,i)=>(i*7919)%100003).sort((x,y)=>x-y);JSON.parse(JSON.stringify([...m]));const d=document.createElement('div');d.innerHTML=Array.from({length:3000},(_,i)=>'<p class=c'+i%9+'><b>'+i+'</b></p>').join('');document.body.append(d);d.offsetHeight;d.remove();r.push(Math.round(performance.now()-t))}return r.join(' ')})()";
                Navigate("https://example.com/?js"); await Task.Delay(6000); for (var i = 0; i < 3; i++) { say("Z speed scripts " + await Js(js)); await Task.Delay(1500); }
                foreach (var u in new[] { "https://www.youtube.com/", "https://www.reddit.com/", "https://github.com/dotnet/wpf", "https://en.wikipedia.org/wiki/Formula_One" }) { var l = ""; for (var i = 0; i < 4; i++) { Navigate(u + (i % 2 == 0 ? "" : "?x=" + i)); await Task.Delay(11000); l += await Js("(()=>{const e=performance.getEntriesByType('navigation')[0];return Math.round(e.domContentLoadedEventEnd-e.responseStart)+'/'+Math.round(e.loadEventEnd-e.responseStart)})()") + " "; } say("Z speed page " + new Uri(u).Host + " " + l + (Engine.Memory() >> 20) + " MB"); }
                say("Z weigh RESULT " + way + ": reserved " + csum / n + " MB, cpu " + cpu.ToString("0") + "% of a core, average " + sum / n + " MB, most " + most + " MB, screen " + SystemParameters.PrimaryScreenWidth + "x" + SystemParameters.PrimaryScreenHeight); say("Z load title " + Current.Title); say("Z ok   done"); return;
            }
            async Task Cdp(string m, string a) { await Task.WhenAny(Current.Core.CallDevToolsProtocolMethodAsync(m, a), Task.Delay(4000)); await Task.Delay(4000); }
            async Task Tidy() { if (!purge) return; await Cdp("HeapProfiler.collectGarbage", "{}"); await Cdp("Memory.simulatePressureNotification", "{\"level\":\"critical\"}"); }
            await Task.Delay(30000); await Mem("30s"); await Tidy(); await Mem("40s"); await Task.Delay(50000); await Mem("90s"); await Task.Delay(60000); await Mem("150s"); await Tidy(); await Task.Delay(30000); await Mem("190s"); await Frames2(); 
            await Cdp("Runtime.evaluate", "{\"expression\":\"document.querySelector('.video-player__container,.video-player,video').requestFullscreen()\",\"userGesture\":true}"); await Task.Delay(15000); await Mem("full screen"); await Tidy(); await Task.Delay(60000); await Mem("full screen, a minute later"); if (way == "page") { await Cdp("Runtime.evaluate", "{\"expression\":\"document.exitFullscreen()\"}"); say("Z load stream button " + stream.Visibility); JustStream(); await Task.Delay(20000); await Mem("after the stream button"); say("Z load sound " + await Js("(()=>{const v=document.querySelector('video');return 'muted '+v.muted+' volume '+v.volume+' paused '+v.paused})()") + " at " + Current.Url); JustStream(); await Task.Delay(12000); say("Z load back at " + Current.Url); } say("Z load title " + Current.Title + " | " + await Js("document.body.innerText.slice(0,300)")); say("Z ok   done");
            async Task Frames2() { say("Z load machine memory used " + Native.RamUsed() + "%"); await Task.Delay(1); }
        }
        async Task Video(Action<string> say)
        {
            Activate(); await Task.Delay(1500); async Task<string> Js(string c) => await Current.Core.ExecuteScriptAsync(c);
            string Mem() => (Engine.Memory() >> 20) + " MB = own " + (Native.InRam(Process.GetCurrentProcess().Id) >> 20) + string.Concat(Engine.Env.GetProcessInfos().OrderBy(p => p.Kind).Select(p => " " + (Native.InRam(p.ProcessId) >> 20) + p.Kind.ToString().Substring(0, 1)));
            void Parts() { try { var i = new ProcessStartInfo("powershell", "-NoProfile -Command \"Get-CimInstance Win32_Process -Filter \\\"name='msedgewebview2.exe'\\\" | ForEach-Object { 'PART ' + [int]($_.WorkingSetSize/1MB) + ' ' + [regex]::Match($_.CommandLine,'--type=\\S+').Value + ' ' + [regex]::Match($_.CommandLine,'--utility-sub-type=\\S+').Value }\"") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true }; using (var p = Process.Start(i)) foreach (var l in p.StandardOutput.ReadToEnd().Split('\n')) if (l.Contains("PART")) say("Z " + l.Trim()); } catch (Exception e) { say("Z parts " + e.Message); } }
            const string q = "(()=>{const v=document.querySelector('video');if(!v)return'no video';const p=v.getVideoPlaybackQuality(),b=v.buffered;return 'at '+v.currentTime.toFixed(1)+(v.paused?' paused':' playing')+' '+v.videoHeight+'p, frames '+p.totalVideoFrames+' dropped '+p.droppedVideoFrames+', buffered '+(b.length?b.start(0).toFixed(0)+'-'+b.end(b.length-1).toFixed(0):'none')+(window.held?', held '+held():'')})()";
            async Task Steps(string n) { say("Z weigh " + n + ": " + Mem() + " " + await Js(q)); await Current.Core.CallDevToolsProtocolMethodAsync("HeapProfiler.collectGarbage", "{}"); await Task.Delay(3000); say("Z weigh " + n + ", after cleaning: " + Mem() + " " + await Js(q)); await Current.Core.CallDevToolsProtocolMethodAsync("Memory.simulatePressureNotification", "{\"level\":\"critical\"}"); await Task.Delay(4000); say("Z weigh " + n + ", after a purge: " + Mem() + " " + await Js(q)); }
            Navigate("https://www.youtube.com/watch?v=aqz-KE-bpKQ"); await Task.Delay(25000); await Js("document.querySelector('video')?.play();1"); await Task.Delay(5000); say("Z load page " + Current.Title + " " + await Js("document.body.innerText.match(/not a bot|Sign in to confirm|Before you continue/i)?.[0]||''")); await Steps("youtube video page");
            Navigate("https://example.com/?js"); await Task.Delay(3000); say("Z speed scripts " + await Js("(()=>{const r=[];for(let k=0;k<5;k++){const t=performance.now();let s=0;const m=new Map;for(let i=0;i<300000;i++){const o={a:i,b:'x'+i%997};m.set(o.b,(m.get(o.b)||0)+o.a);s+=Math.sqrt(i)*o.a%7}const a=Array.from({length:200000},(_,i)=>(i*7919)%100003).sort((x,y)=>x-y);JSON.parse(JSON.stringify([...m]));r.push(Math.round(performance.now()-t))}return r.join(' ')})()"));
            // Pausing: a page stops where it is and goes on afterwards
            // A video streamed the way YouTube does it, made on the spot, noisy so it is as heavy as a sharp one
            Navigate("https://example.com/"); await Task.Delay(3000);
            await Js("(async()=>{const c=document.createElement('canvas');c.width=1280;c.height=720;const g=c.getContext('2d'),im=g.createImageData(1280,720);let n=0;const d=setInterval(()=>{n++;const u=new Uint32Array(im.data.buffer);for(let i=0;i<u.length;i+=3)u[i]=0xff000000|(Math.imul(i+n,2654435761)>>>8);g.putImageData(im,0,0)},40);const r=new MediaRecorder(c.captureStream(25),{mimeType:'video/webm;codecs=vp8',videoBitsPerSecond:20000000}),b=[];r.ondataavailable=e=>b.push(e.data);r.onstop=async()=>{clearInterval(d);const a=await new Blob(b).arrayBuffer();document.body.innerHTML='<video muted style=\"width:900px\"></video>';const v=document.querySelector('video'),m=new MediaSource;v.src=URL.createObjectURL(m);await new Promise(r=>m.onsourceopen=r);const s=m.addSourceBuffer('video/webm;codecs=vp8');s.mode='sequence';window.size=a.byteLength;let put=0,full=0;window.held=()=>Math.round(size/1e6)+' MB pieces, put '+put+', full '+full;const more=()=>{if(s.updating)return;try{s.appendBuffer(a);put++}catch(e){full++;const t=v.currentTime-5;if(t>s.buffered.start(0))s.remove(0,t)}};s.onupdateend=()=>{if(v.paused)v.play().catch(()=>0)};more();setInterval(()=>{if(put<40)more()},700)};r.start();setTimeout(()=>r.stop(),8000)})();1");
            await Task.Delay(50000); await Steps("streamed video"); await Task.Delay(20000); say("Z weigh streamed video, 20s later: " + Mem() + " " + await Js(q));
            if (Environment.GetEnvironmentVariable("WISP_FLAGS")?.Trim() != "") { say("Z ok   done"); return; }
            // With other tabs, left to Frostfox itself
            var film = Current; foreach (var u in new[] { "https://github.com/dotnet/wpf", "https://www.reddit.com/", "https://en.wikipedia.org/wiki/New_York_City", "https://www.bbc.com/", "https://www.cnn.com/" }) { Open(u, true, null); await Task.Delay(5000); }
            await Task.Run(() => Parts()); Show(film); for (var i = 0; i < 9; i++) { say("Z weigh video with 5 tabs, " + i * 15 + "s: " + Mem() + ", paused " + Tabs.Count(t => t.Asleep && t.View != null) + ", let go " + Tabs.Count(t => t.View == null) + ", " + await Js(q)); await Task.Delay(15000); }
            for (var i = 1; i < Tabs.Count; i++) { var t = Tabs[i]; if (t == film) continue; var c = t.View == null; var w = Stopwatch.StartNew(); if (c) { t.Peek(); await Task.Delay(200); } Show(t); while ((t.Core == null || t.Loading) && w.ElapsedMilliseconds < 15000) await Task.Delay(10); say("Z speed back to " + t.Host + (c ? " (let go of) " : " ") + w.ElapsedMilliseconds + "ms"); }
            say("Z ok   done");
        }
        // Processor time while nothing in particular is going on, in percent of one core
        async Task Cpu(Action<string> say)
        {
            Activate(); await Task.Delay(8000);
            Dictionary<string, double> Now() { var d = new Dictionary<string, double>(); void Add(string n, int id) { try { using (var p = Process.GetProcessById(id)) d[n + ":" + id] = p.TotalProcessorTime.TotalMilliseconds; } catch { } } Add("Frostfox", Process.GetCurrentProcess().Id); if (Engine.Env != null) try { foreach (var p in Engine.Env.GetProcessInfos()) Add(p.Kind.ToString(), p.ProcessId); } catch { } return d; }
            async Task Run(string n)
            {
                var a = Now(); var gc = GC.CollectionCount(0); var w = Stopwatch.StartNew(); await Task.Delay(30000); var b = Now(); var ms = w.Elapsed.TotalMilliseconds;
                var all = b.Select(x => new { kind = x.Key.Split(':')[0], cpu = (x.Value - (a.TryGetValue(x.Key, out var was) ? was : 0)) / ms * 100 }).ToList();
                say("Z cpu " + n + ": total " + all.Sum(x => x.cpu).ToString("0.00") + "% =" + string.Concat(all.GroupBy(x => x.kind).Select(g => " " + g.Key + " " + string.Join("+", g.OrderByDescending(x => x.cpu).Where(x => x.cpu > .005).Select(x => x.cpu.ToString("0.00"))))) + " | gc " + (GC.CollectionCount(0) - gc) + ", asleep " + Tabs.Count(t => t.Asleep) + "/" + Tabs.Count);
            }
            const string count = "(()=>{window.n=0;if(!window.on){window.on=1;requestAnimationFrame(function f(){n++;requestAnimationFrame(f)})}})()";
            { const System.Reflection.BindingFlags any = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public; var sel = typeof(System.Windows.Controls.Primitives.TextBoxBase).GetProperty("TextSelectionInternal", any)?.GetValue(address); var car = sel?.GetType().GetField("_caretElement", any)?.GetValue(sel); say("Z cpu caret " + (sel != null) + " " + (car != null) + " " + (car?.GetType().GetMethod("SetBlinking", any) != null) + " focus " + (Keyboard.FocusedElement as System.Windows.Controls.TextBox != null) + " blinking " + car?.GetType().GetField("_isBlinkEnabled", any)?.GetValue(car) + " opacity " + (car as UIElement)?.Opacity); }
            await Run("start page, first seconds"); await Task.Delay(35000); await Run("start page, a minute later");
            Navigate("https://en.wikipedia.org/wiki/Formula_One"); await Task.Delay(8000); await Run("one Wikipedia tab"); await Run("one Wikipedia tab, later");
            foreach (var u in new[] { "https://www.youtube.com/", "https://www.bbc.com/", "https://github.com/dotnet/wpf", "https://www.reddit.com/", "https://www.cnn.com/" }) { Open(u, true, null); await Task.Delay(6000); }
            Show(Tabs[0]); await Task.Delay(2000); await Run("5 tabs behind, first 30s"); await Run("5 tabs behind, next 30s"); await Run("5 tabs behind, later");
            var np = Process.Start("notepad"); await Task.Delay(1500); keybd_event(18, 0, 0, IntPtr.Zero); Front(np.MainWindowHandle); keybd_event(18, 0, 2, IntPtr.Zero); await Task.Delay(1500); say("Z cpu in front " + IsActive); await Run("another program in front"); try { np.Kill(); } catch { } Activate();
            await Current.Core.ExecuteScriptAsync(count); await Task.Delay(1000); WindowState = WindowState.Minimized; await Task.Delay(1500); await Current.Core.ExecuteScriptAsync("n=0"); await Run("page that animates, minimized"); say("Z cpu frames drawn while minimized " + await Current.Core.ExecuteScriptAsync("n+' '+document.visibilityState")); { await Current.Core.ExecuteScriptAsync("document.onvisibilitychange=()=>{window.back=document.visibilityState+' '+n}"); var w = Stopwatch.StartNew(); WindowState = WindowState.Normal; Activate(); await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"new Promise(r=>{const f=()=>document.hidden?setTimeout(f,2):requestAnimationFrame(()=>requestAnimationFrame(r));f()})\",\"awaitPromise\":true}"); say("Z speed back from minimized " + w.ElapsedMilliseconds + "ms " + View0()); }
            string View0() => Current.View.Visibility + " " + Current.View.ActualWidth;
            Navigate("https://example.com/"); await Task.Delay(4000); await Current.Core.ExecuteScriptAsync("(()=>{const c=document.createElement('canvas');c.width=1280;c.height=720;const g=c.getContext('2d');let n=0;const draw=setInterval(()=>{n++;for(let i=0;i<60;i++){g.fillStyle='hsl('+(n*3+i*6)+' 80% 50%)';g.fillRect((i*137+n*5)%1280,(i*71+n*3)%720,160,90)}},33);const r=new MediaRecorder(c.captureStream(30),{mimeType:'video/webm;codecs=vp8'});const b=[];r.ondataavailable=e=>b.push(e.data);r.onstop=()=>{clearInterval(draw);const v=document.createElement('video');v.muted=v.loop=v.autoplay=true;v.style.width='900px';document.body.prepend(v);v.src=URL.createObjectURL(new Blob(b));v.play()};r.start();setTimeout(()=>r.stop(),12000)})()"); await Task.Delay(17000);
            await Run("video playing, tabs behind"); say("Z video " + await Current.Core.ExecuteScriptAsync("(()=>{const q=document.querySelector('video').getVideoPlaybackQuality();return q.totalVideoFrames+' frames, dropped '+q.droppedVideoFrames})()"));
            WindowState = WindowState.Minimized; await Task.Delay(1000); await Run("silent video, minimized"); say("Z video still going " + await Current.Core.ExecuteScriptAsync("document.querySelector('video').paused+' '+document.visibilityState")); WindowState = WindowState.Normal; say("Z ok   done");
        }
        [DllImport("user32.dll", EntryPoint = "SetForegroundWindow")] static extern bool Front(IntPtr h);

        async Task Weigh(Action<string> say, string to)
        {
            { Activate(); await Task.Delay(1500); async Task<double> Time(Action a) { var w = Stopwatch.StartNew(); a(); await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.ContextIdle); return w.Elapsed.TotalMilliseconds; }
              var ms = new List<string>(); for (var i = 0; i < 12; i++) { shutFor = null; ms.Add((await Time(MenuCard)).ToString("0")); await Task.Delay(150); CloseCards(); await Task.Delay(150); } say("Z speed menu opens ms: " + string.Join(" ", ms));
              ms.Clear(); for (var i = 0; i < 12; i++) { ms.Add((await Time(() => Open(Pages.Start, true, null))).ToString("0")); await Task.Delay(250); } say("Z speed new tab ms: " + string.Join(" ", ms)); ms.Clear(); while (Tabs.Count > 1) { ms.Add((await Time(() => Close(Current))).ToString("0")); await Task.Delay(100); } say("Z speed close tab ms: " + string.Join(" ", ms)); say("Z weigh own window " + (Native.InRam(Process.GetCurrentProcess().Id) >> 20) + " MB"); }

            Activate(); await Task.Delay(1500); long Commit() { long n = Process.GetCurrentProcess().PrivateMemorySize64; foreach (var p in Engine.Env.GetProcessInfos()) try { n += Process.GetProcessById(p.ProcessId).PrivateMemorySize64; } catch { } return n >> 20; }
            void Mem(string n) => say("Z weigh " + n + ": " + (Engine.Memory() >> 20) + " MB, reserved " + (Current.Core == null ? 0 : Commit()) + " = own " + (Native.InRam(Process.GetCurrentProcess().Id) >> 20) + (Current.Core == null ? "" : string.Concat(Engine.Env.GetProcessInfos().OrderBy(p => p.Kind).Select(p => " " + (Native.InRam(p.ProcessId) >> 20) + p.Kind.ToString().Substring(0, 1)))));
            async Task<long> Load(string u) { Warm(); await Current.Ready(); var d = new TaskCompletionSource<bool>(); EventHandler<CoreWebView2DOMContentLoadedEventArgs> f = (s, e) => d.TrySetResult(true); Current.Core.DOMContentLoaded += f; var w = Stopwatch.StartNew(); Navigate(u); await Task.WhenAny(d.Task, Task.Delay(15000)); Current.Core.DOMContentLoaded -= f; return w.ElapsedMilliseconds; }
            if (Environment.GetEnvironmentVariable("WISP_FLAGS")?.Trim() == "")
            {
                void Snap(string n) { var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var b = new System.Drawing.Bitmap(s.Width, s.Height)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.Location, System.Drawing.Point.Empty, s.Size); b.Save(Path.Combine(Path.GetDirectoryName(to), "pic-" + n + ".png")); } }
                Snap("1-empty"); foreach (var x in new[] { ("YouTube", "https://www.youtube.com/"), ("Discord", "https://discord.com/"), ("Home - Roblox", "https://www.roblox.com/"), ("Gmail", "https://mail.google.com/"), ("Google Gemini", "https://gemini.google.com/"), ("Instagram", "https://www.instagram.com/"), ("GitHub", "https://github.com/"), ("Wikipedia", "https://www.wikipedia.org/"), ("Nothing", "https://nothing.invalid/") }) Store.Shortcuts.Add(new Store.Shortcut { title = x.Item1, url = x.Item2 });
                startPage.Fill(); await Task.Delay(500); Snap("2-first"); await Task.Delay(20000); Snap("3-icons"); System.Windows.Forms.Cursor.Position = new System.Drawing.Point((int)(Left + Width / 2), (int)(Top + 470)); await Task.Delay(800); Snap("4-hover"); Store.Set("theme", "Dark"); await Task.Delay(500); ShortcutMenu(startPage, Store.Shortcuts[1], startPage); await Task.Delay(500); Snap("5-menu"); CloseCards();
                _ = Dispatcher.InvokeAsync(async () => { await Task.Delay(1500); Snap("6-add"); foreach (Window w in System.Windows.Application.Current.Windows) if (w.Owner == this) { var boxes = new System.Collections.Generic.List<System.Windows.Controls.TextBox>(); void Find(DependencyObject o) { if (o is System.Windows.Controls.TextBox t) boxes.Add(t); for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(o); i++) Find(System.Windows.Media.VisualTreeHelper.GetChild(o, i)); } Find(w); boxes[0].Text = "twitch.tv"; w.DialogResult = true; break; } }); startPage.Change(null);
                var last = Store.Shortcuts.Last(); say((last.title == "Twitch" && last.url == "https://twitch.tv/" || last.url == "https://twitch.tv" ? "Z ok   " : "Z FAIL ") + "added " + last.title + " " + last.url); startPage.Remove(last); await Task.Delay(300); var tm = Stopwatch.StartNew(); for (var i = 0; i < 20; i++) startPage.Fill(); say("Z speed 20 refills " + tm.ElapsedMilliseconds + "ms"); Mem("start page with 9 shortcuts");
                Open(Pages.Start, true, null); await Task.Delay(300); Close(Current); Store.Shortcuts.Clear(); startPage.Fill();
            }
            await Task.Delay(8000); Mem("empty tab, engine ready"); say("Z speed wiki cold " + await Load("https://en.wikipedia.org/wiki/Formula_One") + " warm " + await Load("https://en.wikipedia.org/wiki/Real_Madrid_CF") + " " + await Load("https://en.wikipedia.org/wiki/New_York_City")); await Task.Delay(12000); Mem("one wikipedia tab");
            say("Z speed github " + await Load("https://github.com/dotnet/wpf") + " bbc " + await Load("https://www.bbc.com/") + " youtube " + await Load("https://www.youtube.com/")); await Task.Delay(20000); Mem("one youtube tab");
            foreach (var u in new[] { "Max_Verstappen", "Web_browser", "Haarlem", "Zandvoort" }) { Open("https://en.wikipedia.org/wiki/" + u, true, null); await Task.Delay(3500); } await Task.Delay(15000); Mem("youtube and 4 wikipedia"); await Task.Delay(30000); Mem("the same 30s later");
            var b2 = Stopwatch.StartNew(); Show(Tabs[0]); await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1))))\",\"awaitPromise\":true}"); say("Z speed back to youtube " + b2.ElapsedMilliseconds + "ms");
            WindowState = WindowState.Minimized; await Task.Delay(500); await Task.Delay(20000); Mem("another program in front"); WindowState = WindowState.Normal; Activate(); await Task.Delay(3000); Mem("back in front"); say("Z ok   done");
        }

        async Task Exts(Action<string> say, string to)
        {
            if (Environment.GetEnvironmentVariable("WISP_LIST") == "scripts")
            {
                Activate(); await Task.Delay(1500); Store.Set("theme", "Dark"); var pic = 0; void Snap(string n) { var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var b = new System.Drawing.Bitmap(s.Width, s.Height)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.Location, System.Drawing.Point.Empty, s.Size); b.Save(Path.Combine(Path.GetDirectoryName(to), $"pic-{++pic:00}-{n}.png")); } }
                async Task<string> Js(string c) => Store.Json.Deserialize<object>(await Current.Core.ExecuteScriptAsync(c))?.ToString(); void Is(string n, string got, string want) => say((got == want ? "X ok   " : "X FAIL ") + n + ": " + got + (got == want ? "" : " WANT " + want));
                async Task Load(string u) { Navigate(u); await Task.Delay(3500); }
                foreach (var c in new[] { ("*://*.youtube.com/*", "https://www.youtube.com/watch?v=1", true), ("*://*.youtube.com/*", "https://youtube.com/", true), ("*://*.youtube.com/*", "https://notyoutube.com/", false), ("https://a.com/x*", "https://a.com/xyz?q", true), ("https://a.com/x*", "http://a.com/xyz", false), ("*://a.com/*", "https://a.com:8080/", true), ("*://*/*", "https://evil.com/?https://youtube.com/", true), ("https://a.com/", "https://a.com/b", false) }) Is("match " + c.Item1 + " " + c.Item2, System.Text.RegularExpressions.Regex.IsMatch(c.Item2, Script.Match(c.Item1)).ToString(), c.Item3.ToString());
                Is("glob", string.Join(" ", new[] { ("http*://*.a.com/*", "https://x.a.com/1"), ("*google.tld/*", "https://www.google.co.uk/"), ("/^https:\\/\\/b\\.com/", "https://b.com/x"), ("https://a.com/", "https://a.com/z") }.Select(c => System.Text.RegularExpressions.Regex.IsMatch(c.Item2, Script.Glob(c.Item1)))), "True True True False"); Is("versions", Scripts.Newer("1.10", "1.9") + " " + Scripts.Newer("1.9", "1.10") + " " + Scripts.Newer("2", "2.0"), "True False False");
                string Head(string more, string match = "https://example.com/*") => "// ==UserScript==\n// @name " + more.Split('|')[0] + "\n// @version 1\n// @match " + match + "\n" + string.Concat(more.Split('|').Skip(1).Select(x => "// @" + x + "\n")) + "// ==/UserScript==\n";
                await Scripts.Put(null, Head("Early|run-at document-start|grant none") + "window.early=[document.readyState,!!document.body,typeof GM_info,(function(){return this===window})()].join();", null);
                await Scripts.Put(null, Head("Tools|grant GM_setValue|grant GM_xmlhttpRequest|connect httpbin.org|connect api.github.com|require https://cdnjs.cloudflare.com/ajax/libs/jquery/3.7.1/jquery.min.js|resource note https://raw.githubusercontent.com/dotnet/wpf/main/LICENSE.TXT") + @"window.out={};out.jq=typeof jQuery;const n=GM_getValue('n',0);out.n=n;GM_setValue('n',n+1);GM_setValue('o',{a:[1,'\u2028<b>é']});out.o=JSON.stringify(GM_getValue('o'));GM_addStyle('body{color:rgb(1,2,3)!important}');out.style=getComputedStyle(document.body).color;out.res=(GM_getResourceText('note')||'').slice(0,23);
GM_registerMenuCommand('Do the thing',()=>{out.menu='ran'});GM_addValueChangeListener('far',(k,a,b,r)=>{out.far=b+' '+r});
GM_xmlhttpRequest({method:'POST',url:'https://httpbin.org/post',headers:{'X-Test':'yes'},data:'a=1&b=é',onload:r=>{try{const j=JSON.parse(r.responseText);out.post=r.status+' '+j.data+(j.form&&Object.keys(j.form).length?JSON.stringify(j.form):'')+' '+j.headers['X-Test']}catch(e){out.post='bad '+r.status}},onerror:e=>out.post='error '+e.error});
GM.xmlHttpRequest({url:'https://api.github.com/repos/dotnet/wpf',responseType:'json'}).then(r=>out.json=r.response.name,e=>out.json='error '+e.error);
let tries=0;const x=GM_xmlhttpRequest({url:'https://httpbin.org/delay/5',onabort:()=>out.abort='aborted',onload:()=>out.abort='loaded'});setTimeout(()=>x.abort(),300);GM_xmlhttpRequest({url:'https://httpbin.org/delay/6',timeout:500,ontimeout:()=>out.timeout='timed out'});", null);
                await Scripts.Put(null, Head("Broken") + "this is not javascript(", null); await Scripts.Put(null, Head("Throws") + "null.x", null); await Scripts.Put(null, Head("Else", "https://example.org/*") + "document.title='changed by script'", null);
                await Load("https://example.com/"); await Task.Delay(9000); Is("runs before the page", await Js("window.early"), "loading,true,object,true"); say("X got " + await Js("JSON.stringify(window.out)"));
                Is("nothing left behind", await Js("Object.getOwnPropertyNames(window).filter(k=>/^_[0-9a-f]{32}$/.test(k)).length+' '+typeof GM_setValue"), "0 undefined"); Is("page can't ask", await Js("(()=>{chrome.webview.postMessage('gm:'+'0'.repeat(32)+JSON.stringify({k:'tab',url:'https://evil.test/',back:false}));return 'sent'})()"), "sent"); await Task.Delay(500); Is("no tab opened", Tabs.Count.ToString(), "1");
                await Js("chrome.webview.addEventListener('message',e=>{window.leak=(window.leak||0)+1});1"); Scripts.Commands.TryGetValue(Current, out var cm); Is("menu commands", string.Join(",", cm.Select(c => c.Name)), "Do the thing"); MenuCard(); await Task.Delay(500); Snap("menu"); CloseCards(); cm[0].Run(); await Task.Delay(500); Is("menu ran, page heard", await Js("out.menu+' '+(window.leak||0)"), "ran 0");
                Current.Core.Reload(); await Task.Delay(4000); Is("value kept after reload", await Js("String(out.n)"), "1"); var first = Current; Open("https://example.com/?two", true, null); await Task.Delay(4000); Is("value in another tab", await Js("String(out.n)"), "2"); await Scripts.Put(null, Head("Other tab") + "1", null); Close(Current); await Task.Delay(500);
                await Load("https://example.org/"); Is("other site only gets its own", await Js("document.title+' '+typeof window.early"), "changed by script undefined");
                foreach (var s in Scripts.All.ToList()) await Scripts.Remove(s); await Load("https://example.com/"); Is("removed scripts are gone", await Js("typeof window.early"), "undefined");
                await Js("window.info=[];chrome.webview.addEventListener('message',e=>{const p=[];let o=e;while(o){p.push((o.constructor&&o.constructor.name)+':'+Object.getOwnPropertyNames(o).join())+o;o=Object.getPrototypeOf(o)}info.push(p.slice(0,3).join(' | '),e instanceof MessageEvent,e.stopImmediatePropagation===Event.prototype.stopImmediatePropagation);try{e.stopImmediatePropagation()}catch(x){info.push('stop '+x)}});chrome.webview.addEventListener('message',e=>info.push('second still heard'));1"); Current.Core.PostWebMessageAsJson("{\"a\":1}"); await Task.Delay(500); say("X event " + await Js("JSON.stringify(info)")); say("X webview " + await Js("(()=>{const w=chrome.webview,p=[];let o=w;while(o){p.push((o.constructor&&o.constructor.name)+':'+Object.getOwnPropertyNames(o).join());o=Object.getPrototypeOf(o)}return p.join(' | ')})()"));
                // real ones, on sites with strict rules
                await Scripts.Put(null, Head("Strict", "https://github.com/*") + "GM_addStyle('body{outline:3px solid rgb(9,8,7)}');document.documentElement.dataset.ran='yes '+getComputedStyle(document.body).outlineColor;", null); await Scripts.Put(null, Head("Tube", "*://*.youtube.com/*") + "document.documentElement.dataset.ran='yes';", null);
                await Load("https://github.com/dotnet/wpf"); await Task.Delay(2000); Is("github", await Js("document.documentElement.dataset.ran"), "yes rgb(9, 8, 7)"); await Load("https://www.youtube.com/"); await Task.Delay(2000); Is("youtube", await Js("document.documentElement.dataset.ran"), "yes");
                foreach (var u in new string[0]) { await Load(u); await Task.Delay(3000); say("X greasy " + Current.Title + " " + await Js("[...document.querySelectorAll('a.install-link,a[href$=\".user.js\"]')].length+' links; '+[...document.querySelectorAll('article h2 a.script-link')].slice(0,8).map(a=>a.href).join(' ')")); }
                var pages = (await Js("[...document.querySelectorAll('article h2 a.script-link')].slice(0,8).map(a=>a.href).join(' ')"))?.Split(' ') ?? new string[0]; var links = new System.Collections.Generic.List<string> { "https://raw.githubusercontent.com/Anarios/return-youtube-dislike/main/Extensions/UserScript/Return%20Youtube%20Dislike.user.js", "https://github.com/xxxily/h5player/raw/master/dist/h5player.user.js", "https://raw.githubusercontent.com/StylishThemes/GitHub-Dark-Script/master/github-dark-script.user.js" };
                foreach (var g in pages.Where(x => x.StartsWith("http"))) { await Load(g); var l = await Js("(document.querySelector('a.install-link')||{}).href||''"); if (l != "") links.Add(l); if (links.Count == 1) Snap("greasyfork"); }
                foreach (var l in links) try { var code = System.Text.Encoding.UTF8.GetString(await new System.Net.Http.HttpClient().GetByteArrayAsync(l)); var s = await Scripts.Put(null, code, l); say("X ok   added " + s.Name + " " + s.Version + " on " + s.Where + ", libs " + s.Libs.Count + ", link " + Scripts.IsLink(l)); } catch (Exception e) { say("X FAIL " + l + " " + e.Message); }
                OpenOwn("scripts"); await Task.Delay(2500); Snap("scripts"); await Js("[...document.querySelectorAll('button')].find(b=>b.textContent==='Edit').click()"); await Task.Delay(1000); Snap("editor"); var errs = ""; await Load("https://www.youtube.com/watch?v=aqz-KE-bpKQ"); await Task.Delay(5000); Snap("youtube"); say("X dislikes shown " + await Js("(document.querySelector('dislike-button-view-model')||{}).innerText||''"));
                say("X clicking install"); var asked = Dispatcher.InvokeAsync(async () => { await Task.Delay(3500); Snap("ask"); foreach (Window w in System.Windows.Application.Current.Windows) if (w.Owner == this) { errs += w.Title; w.DialogResult = true; break; } }); if (links.Count > 0) { await Scripts.Remove(Scripts.All.First(x => x.from == links[0])); var had = Scripts.All.Count; Navigate(links[0]); await Task.Delay(9000); Is("install from a link", errs + " " + (Scripts.All.Count - had) + " " + Current.Url, errs + " 1 frostfox://scripts/"); }
                say("X done"); return;
            }
            if (Environment.GetEnvironmentVariable("WISP_LIST") == "switch")
            {
                Activate(); Navigate("https://example.com/"); await Task.Delay(4000); var tm = "dhdgffkkebhmkfjojejmpbldmpobfkfo"; var g = await Extensions.Fetch(tm); await Extensions.Add(g.Item1, tm); await Task.Delay(5000);
                foreach (var u in new[] { "edge://extensions/", "chrome://extensions/", "edge://extensions/?id=" + tm, "edge://version/", "edge://settings/" })
                    try { Current.Core.Navigate(u); await Task.Delay(3000); say("X page " + u + " -> " + Current.Core.Source + " title " + Current.Core.DocumentTitle + " api " + await Current.Core.ExecuteScriptAsync("[typeof chrome,Object.keys(self.chrome||{}).join(),typeof (self.chrome&&chrome.developerPrivate)].join(' ')")); } catch (Exception e) { say("X page " + u + " " + e.Message); }
                try { say("X cdp " + await Current.Core.CallDevToolsProtocolMethodAsync("Extensions.getExtensions", "{}")); } catch (Exception e) { say("X cdp " + e.Message); }
                foreach (var f in new[] { "Preferences", "Secure Preferences" }) try { var t = System.IO.File.ReadAllText(Path.Combine(Store.Data, "Profile", "EBWebView", "Default", f)); var i = t.IndexOf("\"" + tm + "\":"); while (i >= 0) { say("X " + f + " " + t.Substring(i, Math.Min(500, t.Length - i))); i = t.IndexOf("\"" + tm + "\":", i + 9); } say("X " + f + " " + t.Length + " super_mac " + t.Contains("super_mac")); } catch (Exception e) { say("X " + f + " " + e.Message); }
                say("X done"); return;
            }
            Activate(); await Task.Delay(1500); Navigate("https://www.youtube.com/watch?v=aqz-KE-bpKQ"); await Task.Delay(6000); var shot = 0;
            foreach (var line in System.IO.File.ReadAllLines(Environment.GetEnvironmentVariable("WISP_LIST") ?? "bench/extensions.txt").Where(l => l.Trim() != ""))
            {
                var id = line.Split(' ')[0]; var name = line.Substring(33); Ext x = null;
                try
                {
                    var got = await Extensions.Fetch(id); x = await Extensions.Add(got.Item1, id); await Task.Delay(9000); var popup = "no popup, options " + x.Options; var log = "";
                    foreach (var t in Tabs.Skip(1).ToList()) Close(t);
                    if (x.Popup != null)
                    {
                        var p = new ExtPopup(this, x, menu); p.Show(); await Task.Delay(3000);
                        var ask = p.Ask("(async()=>{const s=await (chrome.storage?chrome.storage.local.get('__err'):{});return JSON.stringify({text:(document.body&&document.body.innerText||'').replace(/\\s+/g,' ').slice(0,90),us:typeof chrome.userScripts,nodes:document.querySelectorAll('*').length,popup:(window.__e||[]).slice(0,4),worker:(s.__err||['?']).slice(0,6)})})()"); popup = await Task.WhenAny(ask, Task.Delay(8000)) == ask ? await ask : "popup closed or busy"; popup = popup.Replace("\\\"", "'"); var i = popup.IndexOf("'text'"); if (i > 0) popup = popup.Substring(i);
                        try { var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var b = new System.Drawing.Bitmap(s.Width, s.Height)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.Location, System.Drawing.Point.Empty, s.Size); b.Save(Path.Combine(Path.GetDirectoryName(to), $"pic-{++shot:00}-{name.Replace(' ', '_')}.png")); } } catch { } p.Close();
                    }
                    if (x.Click) { var n = Tabs.Count; Tap(x); await Task.Delay(4000); log += " button pressed, tabs " + n + " to " + Tabs.Count + " now " + Current.Url; }
                    say("X " + name + " " + x.Version + ": " + popup + log);
                }
                catch (Exception e) { say("X FAIL " + name + ": " + e.Message); }
                finally { if (x != null) try { await Extensions.Remove(x); } catch (Exception e) { say("X remove " + e.Message); } }
            }
            say("X done");
        }
        // Holds the window's own thread to account: how late it answers while things happen, and how evenly pages scroll
        async Task Smooth(Action<string> say)
        {
            Activate(); Store.Set("limit", "200 MB"); await Task.Delay(1500); long worst = 0; var late = new System.Collections.Generic.List<long>(); var stop = false;
            var clock = Stopwatch.StartNew(); var starts = new System.Collections.Generic.Stack<long>();
            Dispatcher.Hooks.OperationStarted += (s, e) => starts.Push(clock.ElapsedMilliseconds);
            Dispatcher.Hooks.OperationCompleted += (s, e) => { if (starts.Count == 0) return; var ms = clock.ElapsedMilliseconds - starts.Pop(); if (ms > 45) { var m = typeof(System.Windows.Threading.DispatcherOperation).GetField("_method", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(e.Operation) as Delegate; var a = typeof(System.Windows.Threading.DispatcherOperation).GetField("_args", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)?.GetValue(e.Operation) as Delegate; say("Z load slow step " + ms + "ms " + e.Operation.Priority + " " + m?.Method.DeclaringType?.Name + "." + m?.Method.Name + " / " + m?.Target?.GetType().Name + " / " + a?.Method.DeclaringType?.Name + "." + a?.Method.Name); } };
            var beat = new System.Threading.Thread(() => { while (!stop) { var w = Stopwatch.StartNew(); try { Dispatcher.Invoke(() => { }, System.Windows.Threading.DispatcherPriority.Input); } catch { } lock (late) { late.Add(w.ElapsedMilliseconds); } System.Threading.Thread.Sleep(4); } }) { IsBackground = true }; beat.Start();
            void Mark(string n) { lock (late) { var a = late.OrderBy(x => x).ToList(); if (a.Count > 0) { worst = a.Last(); say("Z speed window during " + n + ": slowest " + worst + "ms, over 16ms " + a.Count(x => x > 16) + " of " + a.Count + ", over 50ms " + a.Count(x => x > 50)); } late.Clear(); } }
            await Task.Delay(3000); Mark("idle"); for (var i = 0; i < 3; i++) { Open(Pages.Start, true, null); await Task.Delay(1500); } Mark("ctrl+t"); while (Tabs.Count > 1) { Close(Current); await Task.Delay(300); } Mark("ctrl+w");
            var sites = new[] { "https://en.wikipedia.org/wiki/Formula_One", "https://www.youtube.com/", "https://github.com/dotnet/wpf", "https://www.reddit.com/", "https://www.bbc.com/", "https://news.ycombinator.com/" };
            foreach (var u in sites) { Open(u, true, null); await Task.Delay(5000); Mark("open " + u); }
            for (var r = 0; r < 2; r++) foreach (var t in Tabs.ToList()) { Show(t); await Task.Delay(400); } Mark("fast switching");
            Open(Pages.Start, true, null); await Task.Delay(1200); lock (late) late.Clear(); await Hit(0x57, 0x49, 0x4B, 0x49, 0x50, 0x45, 0x44); await Task.Delay(1500); Mark("typing"); Close(Current); await Task.Delay(500); lock (late) late.Clear(); foreach (var w in new[] { 700, 900, 640, 1000 }) { Width = w; await Task.Delay(150); } Mark("resizing");
            // How long a key press takes to show, with a long history
            for (var i = 0; i < 5000; i++) Store.History.Add(new Store.Visit { url = "https://site" + i % 700 + ".example/page/" + i + "?q=wiki", title = "Some page number " + i + " about wikipedia and more", count = i % 9, time = 1 });
            Open(Pages.Start, true, null); await Task.Delay(1500); var keys = new System.Collections.Generic.List<string>(); var seen = new TaskCompletionSource<long>(); var press = new Stopwatch(); address.TextChanged += (s, e) => { if (typing) seen.TrySetResult(press.ElapsedMilliseconds); };
            foreach (var k in new byte[] { 0x57, 0x49, 0x4B, 0x49, 0x50, 0x45, 0x44, 0x49, 0x41, 0x20, 0x41 }) { seen = new TaskCompletionSource<long>(); press.Restart(); keybd_event(k, 0, 0, IntPtr.Zero); keybd_event(k, 0, 2, IntPtr.Zero); await Task.WhenAny(seen.Task, Task.Delay(1000)); var there = seen.Task.IsCompleted ? seen.Task.Result : -1; await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); keys.Add(there + "/" + press.ElapsedMilliseconds); await Task.Delay(120); }
            say("Z speed keys: arrives/drawn ms " + string.Join(" ", keys)); Store.History.RemoveAll(h => h.url.Contains(".example/")); Close(Current); await Task.Delay(800);
            { var ms = new System.Collections.Generic.List<string>(); Show(Tabs[1]); await Task.Delay(1500); await Current.Core.ExecuteScriptAsync("document.body.innerHTML='<input id=i autofocus>';i.focus();window.lag=[];addEventListener('keydown',e=>{const t=e.timeStamp;requestAnimationFrame(()=>requestAnimationFrame(()=>lag.push(Math.round(performance.now()-t))))})"); FocusPage(Current); await Task.Delay(1200); for (var i = 0; i < 12; i++) { keybd_event(0x41, 0, 0, IntPtr.Zero); keybd_event(0x41, 0, 2, IntPtr.Zero); await Task.Delay(110); } say("Z speed keys in a website, ms until on screen " + await Current.Core.ExecuteScriptAsync("lag.join(' ')+' typed '+i.value.length")); Current.Core.Reload(); await Task.Delay(3000); }
            foreach (var u in sites.Take(4))
            {
                Show(Tabs.First(t => t.Url.StartsWith(u.Substring(0, 22)))); await Task.Delay(2500); await Current.Core.ExecuteScriptAsync("window.gaps=[];(l=>requestAnimationFrame(function f(){const n=performance.now();gaps.push(n-l);l=n;requestAnimationFrame(f)}))(performance.now())");
                for (var i = 0; i < 4; i++) await Current.Core.CallDevToolsProtocolMethodAsync("Input.synthesizeScrollGesture", "{\"x\":300,\"y\":300,\"yDistance\":" + (i % 2 == 0 ? -1800 : 1500) + ",\"speed\":1800,\"gestureSourceType\":\"mouse\"}");
                say("Z speed scrolling " + u + " " + await Current.Core.ExecuteScriptAsync("(()=>{const g=gaps.slice(1).sort((a,b)=>a-b);return g.length+' frames, middle '+g[g.length>>1].toFixed(1)+'ms, 99% under '+g[Math.floor(g.length*.99)].toFixed(0)+'ms, slowest '+g[g.length-1].toFixed(0)+'ms, over 33ms '+g.filter(x=>x>33).length})()"));
            }
            lock (late) late.Clear(); foreach (var t in Tabs) t.Left = DateTime.UtcNow.AddMinutes(-1); await Task.Delay(16000); Mark("background upkeep"); say("Z load " + (Engine.Memory() >> 20) + " MB"); stop = true; say("Z ok   done");
        }

        async Task Gaming(Action<string> say)
        {
            async Task<string> Js(string c) => await Current.Core.ExecuteScriptAsync(c); var root = Environment.GetEnvironmentVariable("WISP_GAME"); Activate(); await Task.Delay(1500); Left = 0; Top = 0;
            Open("https://example.org/?quiet", true, null); await Task.Delay(3000); var quiet = Current; Open("https://example.net/?call", true, null); await Task.Delay(3000); var call = Current; call.Heard = DateTime.UtcNow.AddMinutes(-3); Open("https://example.com/", true, null); await Task.Delay(3000);
            await Js("(async()=>{document.body.innerHTML='';const c=document.createElement('canvas');c.width=1280;c.height=720;const g=c.getContext('2d');let n=0;const draw=setInterval(()=>{n++;for(let i=0;i<60;i++){g.fillStyle='hsl('+(n*3+i*6)+' 80% 50%)';g.fillRect((i*137+n*5)%1280,(i*71+n*3)%720,160,90)}},33);const a=new AudioContext(),o=a.createOscillator(),gain=a.createGain(),d=a.createMediaStreamDestination();gain.gain.value=.2;o.connect(gain).connect(d);o.start();const s=c.captureStream(30);s.addTrack(d.stream.getAudioTracks()[0]);const r=new MediaRecorder(s,{mimeType:'video/webm;codecs=vp8'});const b=[];r.ondataavailable=e=>b.push(e.data);r.onstop=()=>{clearInterval(draw);const v=document.createElement('video');v.muted=true;v.loop=true;v.autoplay=true;v.style.width='900px';document.body.append(v);v.src=URL.createObjectURL(new Blob(b));v.play()};r.start();setTimeout(()=>r.stop(),12000)})()"); await Task.Delay(15000);
            for (var i = 0; i < 30 && !(await Js("document.querySelector('video')&&document.querySelector('video').currentTime>1")).Contains("true"); i++) await Task.Delay(1000);
            await Js("(()=>{window.gaps=[];let l=performance.now();requestAnimationFrame(function f(t){const n=performance.now();gaps.push(n-l);l=n;requestAnimationFrame(f)});window.ticks=0;setInterval(()=>ticks++,100)})()");
            async Task Run(string n) { await Js("(()=>{const q=document.querySelector('video').getVideoPlaybackQuality();window.q0=[q.totalVideoFrames,q.droppedVideoFrames];gaps.length=0;ticks=0})()"); await Task.Delay(10000); say("Z video " + n + ": " + await Js("(()=>{const q=document.querySelector('video').getVideoPlaybackQuality(),g=[...gaps].sort((a,b)=>a-b);return 'frames '+(q.totalVideoFrames-q0[0])+' dropped '+(q.droppedVideoFrames-q0[1])+', screen updates '+g.length+' slowest '+Math.round(g[g.length-1]||0)+'ms 99% under '+Math.round(g[Math.floor(g.length*.99)]||0)+'ms, timers '+ticks+', '+document.visibilityState})()") + " boosted " + Play.Boosted + " game " + Play.Game()); }
            async Task<Process> Start(string how) { var p = Process.Start(new ProcessStartInfo(root, how) { UseShellExecute = false }); await Task.Delay(3500); return p; }
            await Run("alone, in front");
            foreach (var on in new[] { false, true, false, true }) { Store.Set("game", on); var g = await Start("side"); await Task.Delay(6000); await Run("next to a busy game, smooth=" + on); try { var o = System.IO.File.ReadAllText(root + ".txt"); say("Z load game speed smooth=" + on + " " + o); } catch { } g.Kill(); await Task.Delay(1500); Activate(); await Task.Delay(1500); }
            Store.Set("game", true); quiet.Left = call.Left = DateTime.UtcNow.AddMinutes(-1); { var g = await Start("full"); await Task.Delay(12000); await Run("fully covered by a game"); say((quiet.Asleep ? "Z ok   " : "Z FAIL ") + "silent hidden tab is paused"); say((!call.Asleep ? "Z ok   " : "Z FAIL ") + "tab with recent sound stays awake"); say((!Current.Asleep && !Current.Core.IsSuspended ? "Z ok   " : "Z FAIL ") + "watched tab stays awake"); g.Kill(); await Task.Delay(1500); Activate(); await Task.Delay(1500); }
            say((Play.Boosted == 0 ? "Z ok   " : "Z FAIL ") + "back to normal in front, boosted " + Play.Boosted); await Run("alone again"); say("Z ok   done");
        }

        async Task Perf(Action<string> say, string to)
        {
            Activate(); await Task.Delay(1500); var shot = 0;
            void Snap(string n) { var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var b = new System.Drawing.Bitmap(s.Width, s.Height)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.Location, System.Drawing.Point.Empty, s.Size); b.Save(Path.Combine(Path.GetDirectoryName(to), $"pic-{++shot:00}-{n}.png")); } }
            async Task Paint() { for (var i = 0; i < 400 && Current.Core == null; i++) await Task.Delay(5); await Current.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", "{\"expression\":\"new Promise(r=>requestAnimationFrame(()=>requestAnimationFrame(()=>r(1))))\",\"awaitPromise\":true}"); }
            async Task Back(string n) { var gone = new TaskCompletionSource<bool>(); await Current.Ready(); Navigate("https://en.wikipedia.org/wiki/Zandvoort"); await Task.Delay(4000); await Current.Core.ExecuteScriptAsync("addEventListener('pageshow',e=>window.kept=e.persisted)"); Navigate("https://en.wikipedia.org/wiki/Haarlem"); await Task.Delay(4000); Current.Core.GoBack(); await Task.Delay(1500); say("Z load " + n + " back keeps the page: " + await Current.Core.ExecuteScriptAsync("String(window.kept)")); }
            if (Environment.GetEnvironmentVariable("WISP_BF") is string bf) { await Back(bf); return; }
            // bookmarks
            say((markRow.Visibility == Visibility.Visible ? "Z ok   " : "Z FAIL ") + "bar shows on a new install"); Snap("bar-empty");
            foreach (var b in Import.Found) { try { var m = Import.Read(b); say("Z ok   " + b.name + ": " + string.Join(" | ", m.Select(x => (x.folder ?? "bar") + ">" + x.title + "=" + x.url))); try { Import.Icons(b, m); say("icons " + string.Join(",", m.Select(x => Pages.HasIcon(new Uri(x.url).Host)))); } catch (Exception e) { say("Z FAIL icons " + e); } say("added " + Store.AddMarks(m) + ", again " + Store.AddMarks(m)); } catch (Exception e) { say("Z FAIL " + b.name + " " + e); } }
            var h = Import.Html("<!DOCTYPE NETSCAPE-Bookmark-file-1><H1>Bookmarks</H1><DL><p><DT><H3 ADD_DATE=\"1\" PERSONAL_TOOLBAR_FOLDER=\"true\">Bar</H3><DL><p><DT><A HREF=\"https://a.test/?x=1&amp;y=2\">A &amp; B</A><DT><H3>In</H3><DL><p><DT><A HREF=\"https://b.test/\">B</A></DL><p></DL><p><DT><A HREF=\"https://c.test/\">C</A></DL>"); var got = string.Join("|", h.Select(x => x.folder + ">" + x.title + "=" + x.url)); say((got == ">A & B=https://a.test/?x=1&y=2|In>B=https://b.test/|Other bookmarks>C=https://c.test/" ? "Z ok   " : "Z FAIL ") + "html file " + got);
            for (var i = 0; i < 14; i++) Store.AddMarks(new[] { new Store.Mark { title = "Extra site " + i, url = "https://extra" + i + ".test/" } });
            await Task.Delay(600); Snap("bar"); say("bar shows " + barItems.Count(x => x.Visibility == Visibility.Visible) + " of " + barItems.Count); barMore.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(500); Snap("more"); CloseCards(); shutFor = null;
            var fi = barWhat.FindIndex(x => x is string); if (fi >= 0) { ((System.Windows.Controls.Button)barItems[fi]).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent)); await Task.Delay(500); Snap("folder"); CloseCards(); shutFor = null; MarkMenu(barItems[0], barWhat[0]); await Task.Delay(400); Snap("menu"); CloseCards(); }
            OpenOwn("bookmarks"); await Task.Delay(2500); Snap("bookmarks"); OpenOwn("settings"); await Task.Delay(2500); await Current.Core.ExecuteScriptAsync("[...document.querySelectorAll('nav button')].find(b=>b.textContent==='Bookmarks').click()"); await Task.Delay(500); Snap("settings"); Store.Set("theme", "Dark"); Store.Set("markIcons", true); await Task.Delay(600); Snap("icons"); Store.Set("markIcons", false); Store.Set("marks", false); say((markRow.Visibility != Visibility.Visible ? "Z ok   " : "Z FAIL ") + "bar hides"); Store.Set("marks", true); foreach (var t in Tabs.ToList()) if (t != Tabs[0]) Close(t);
            // tabs
            Store.Set("limit", "No limit"); var all = new System.Collections.Generic.List<long>(); for (var i = 0; i < 10; i++) { var w = Stopwatch.StartNew(); Open(Pages.Start, true, null); await Dispatcher.InvokeAsync(() => { }, System.Windows.Threading.DispatcherPriority.Loaded); all.Add(w.ElapsedMilliseconds); await Task.Delay(700); } say("Z speed new empty tab " + string.Join(" ", all) + " ms"); foreach (var t in Tabs.ToList()) if (t != Tabs[0]) Close(t);
            var sites = new[] { "https://en.wikipedia.org/wiki/Max_Verstappen", "https://github.com/dotnet/wpf", "https://www.youtube.com/", "https://www.reddit.com/", "https://news.ycombinator.com/", "https://developer.mozilla.org/en-US/docs/Web/HTML", "https://www.bbc.com/", "https://www.twitch.tv/" };
            foreach (var round in new[] { "first", "again" }) foreach (var u in sites) { var w = Stopwatch.StartNew(); var drawn1 = new TaskCompletionSource<bool>(); var t = Open(u, true, null); await t.Ready(); var made = w.ElapsedMilliseconds; EventHandler<CoreWebView2DOMContentLoadedEventArgs> f = (s, e) => drawn1.TrySetResult(true); t.Core.DOMContentLoaded += f; await Task.WhenAny(drawn1.Task, Task.Delay(9000)); say("Z speed open " + round + " " + u + " engine " + made + "ms content " + w.ElapsedMilliseconds + "ms"); await Task.Delay(round == "first" ? 5000 : 2500); if (round == "first") Close(t); }
            say("Z load with " + Tabs.Count + " tabs awake: " + (Engine.Memory() >> 20) + " MB, PC memory used " + Native.RamUsed() + "%"); foreach (var t in Tabs) t.Left = DateTime.UtcNow.AddMinutes(-2); Show(Tabs[0]); foreach (var t in Tabs) t.Left = DateTime.UtcNow.AddMinutes(-2); await Task.Delay(1000); Store.Set("limit", "200 MB"); foreach (var t in Tabs) t.Left = DateTime.UtcNow.AddMinutes(-2); await SleepOld(); await Task.Delay(9000);
            say("Z load asleep " + Tabs.Count(t => t.Asleep) + ", let go of " + Tabs.Count(t => t.Asleep && t.View == null) + ", memory " + (Engine.Memory() >> 20) + " MB =" + string.Concat(Engine.Env.GetProcessInfos().Select(p => " " + (Native.InRam(p.ProcessId) >> 20) + p.Kind.ToString().Substring(0, 1)))); await Task.Delay(20000); say("Z load 20s later " + (Engine.Memory() >> 20) + " MB =" + string.Concat(Engine.Env.GetProcessInfos().Select(p => " " + (Native.InRam(p.ProcessId) >> 20) + p.Kind.ToString().Substring(0, 1))));
            foreach (var t in Tabs.Skip(1).ToList()) { var w = Stopwatch.StartNew(); Show(t); await Paint(); say("Z speed back to " + t.Url + " " + w.ElapsedMilliseconds + "ms loaded=" + !t.Loading); await Task.Delay(1500); } Snap("woke"); say("Z load after waking all " + (Engine.Memory() >> 20) + " MB"); say("Z ok   done");
        }

        // How long things feel: from pressing Enter or clicking to a page on the screen
        async Task Speed(Action<string> say, string to)
        {
            const byte Enter = 0x0D; var shot = 0; Activate(); Store.Set("limit", "No limit"); await Task.Delay(1500);
            void Snap(string n) { var s = System.Windows.Forms.Screen.PrimaryScreen.Bounds; using (var b = new System.Drawing.Bitmap(s.Width, s.Height)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen(s.Location, System.Drawing.Point.Empty, s.Size); b.Save(Path.Combine(Path.GetDirectoryName(to), $"pic-{++shot:00}-{n}.png")); } }
            async Task<string> Js(string c) => Current.Core == null ? "no page yet" : await Current.Core.ExecuteScriptAsync(c);
            // The page area counts as shown once it stops being one flat colour
            bool Seen() { try { var p = Views.PointToScreen(new Point(0, 0)); var q = Views.PointToScreen(new Point(Views.ActualWidth, Views.ActualHeight)); using (var b = new System.Drawing.Bitmap(300, 300)) { using (var g = System.Drawing.Graphics.FromImage(b)) g.CopyFromScreen((int)(p.X + q.X) / 2 - 150, (int)p.Y + 30, 0, 0, b.Size); var set = new System.Collections.Generic.HashSet<int>(); for (var x = 0; x < 300; x += 5) for (var y = 0; y < 300; y += 3) set.Add(b.GetPixel(x, y).ToArgb()); return set.Count > 12; } } catch { return false; } }
            async Task<long> Wait(Stopwatch w) { while (w.ElapsedMilliseconds < 20000) { if (Current.View != null && !Current.Fresh && Seen()) break; await Task.Delay(8); } return w.ElapsedMilliseconds; }
            if (Environment.GetEnvironmentVariable("WISP_SHORT") != null)
            {
                Store.History.Insert(0, new Store.Visit { url = "https://www.wikipedia.org/", title = "Wikipedia", count = 5 }); Store.Set("theme", "Dark");
                string Sizes() { GetWindowRect(Current.View.Handle, out var b); return "area " + Views.ActualWidth + "x" + Views.ActualHeight + " view " + Current.View.ActualWidth + "x" + Current.View.ActualHeight + " handle " + (b.R - b.L) + "x" + (b.B - b.T) + " at " + b.L + "," + b.T; }
                foreach (var big in new[] { false, true, true })
                {
                    WindowState = big ? WindowState.Maximized : WindowState.Normal; await Task.Delay(1500); Open(Pages.Start, true, null); await Task.Delay(1500); await Hit(0x57, 0x49, 0x4B, 0x49, 0x50); say("Z load known " + Store.Known("wikip")?.url + " of " + Store.History.Count + " text [" + address.Text + "] caret " + address.CaretIndex + " typing " + typing + " was [" + was + "]"); for (var i = 0; i < 12; i++) { say("Z load t" + i * 200 + " " + await Js("innerWidth+'x'+innerHeight+' '+document.visibilityState+' '+location.host+' '+(window.sizes||(addEventListener('resize',()=>sizes.push(innerWidth)),window.sizes=[innerWidth]))")); await Task.Delay(200); }
                    say("Z load big=" + big + " waiting: " + Sizes() + " page " + await Js("innerWidth+'x'+innerHeight+' '+document.visibilityState+' '+location.href")); Current.View.UpdateWindowPos(); await Task.Delay(200); say("Z load after update: " + await Js("innerWidth+'x'+innerHeight"));
                    await Hit(Enter); for (var i = 0; i < 4; i++) { Snap("site" + big + i); say("Z load shown " + await Js("innerWidth+'x'+innerHeight")); await Task.Delay(20); } await Task.Delay(1500); say("Z load settled: " + Sizes() + " page " + await Js("innerWidth+'x'+innerHeight")); Close(Current);
                }
                foreach (var words in new[] { "WHAT IS UP", "WIKIP AND MORE" })
                {
                    Open(Pages.Start, true, null); await Task.Delay(1500); foreach (var ch in words) { await Hit((byte)ch); await Task.Delay(ch == ' ' ? 30 : 60); } if (words[0] == 'W' && words[1] == 'I') await Task.Delay(1500); var at = Current.Core.Source; await Hit(Enter); for (var i = 0; i < 14; i++) { Snap("search"); await Task.Delay(25); }
                    await Task.Delay(1500); say((Current.Url.Contains("/search?") && !Current.Core.CanGoBack ? "Z ok   " : "Z FAIL ") + "search opened " + Current.Url + " waiting on " + at); Snap("results"); Close(Current); await Task.Delay(500);
                }
                say("Z ok   done"); return;
            }
            var sites = new[] { new[] { "wikipe", "https://www.wikipedia.org/" }, new[] { "develo", "https://developer.mozilla.org/en-US/" }, new[] { "news.y", "https://news.ycombinator.com/" }, new[] { "github", "https://github.com/" }, new[] { "zandvoort", "https://example.com/" } };
            foreach (var s in sites) { Warm(); Navigate(s[1]); await Task.Delay(3000); for (var i = 0; i < 40 && (Current.Loading || Current.Title == "New tab" || Store.History.All(h => h.url != Current.Url)); i++) await Task.Delay(500); say("visited " + Current.Url + " " + Current.Title); }
            foreach (var s in sites) foreach (var h in Store.History.ToArray()) if (h.url.StartsWith("https://")) h.count = 5;
            say("history " + string.Join(" ", Store.History.Select(h => h.url))); var keep = Current;
            foreach (var early in new[] { false, true, false, true })
            {
                Store.Set("early", early); foreach (var t in Tabs.ToList()) if (t != keep) Close(t);
                foreach (var s in sites)
                {
                    if (!early && !Store.History.Any()) continue; Open(Pages.Start, true, null); await Task.Delay(1800);
                    await Hit(System.Text.Encoding.ASCII.GetBytes(s[0].ToUpper().Replace(".", ((char)0xBE).ToString()).Select(c => c).ToArray()).Select((x, i) => s[0][i] == '.' ? (byte)0xBE : x).ToArray()); await Task.Delay(500); if (shot < 1) Snap("typing"); var said = address.Text;
                    var w = Stopwatch.StartNew(); await Hit(Enter); var ms = await Wait(w); if (early && shot < 3) Snap("opened"); await Task.Delay(1500); say("Z speed enter early=" + early + " " + said + " " + ms + "ms at " + Current.Url + " back=" + Current.Core.CanGoBack + " title=" + Current.Title + " loading=" + Current.Loading + " muted=" + Current.Core.IsMuted); Close(Current); await Task.Delay(400);
                }
            }
            // no engine at all, like right after starting Wisp
            foreach (var early in new[] { false, true }) { Store.Set("early", early); Open(Pages.Start, true, null); foreach (var t in Tabs.ToList()) if (t != Current) Close(t); await Task.Delay(3000); var w = Stopwatch.StartNew(); Navigate("https://www.wikipedia.org/"); await Task.Delay(60); say("Z speed only tab early=" + early + " " + await Wait(w) + "ms"); await Task.Delay(2000); }
            // a guess that turns out wrong
            Store.Set("early", true); Open(Pages.Start, true, null); await Task.Delay(1500); await Hit(0x57, 0x49, 0x4B, 0x49, 0x50); await Task.Delay(1500); Navigate("https://example.com/"); await Task.Delay(4000);
            say((!Current.Core.CanGoBack && Current.Url == "https://example.com/" ? "Z ok   " : "Z FAIL ") + "wrong guess: " + Current.Url + " back=" + Current.Core.CanGoBack + " " + Current.Title); Navigate("https://example.org/"); await Task.Delay(3000); say((Current.Core.CanGoBack ? "Z ok   " : "Z FAIL ") + "back works after that");
            Open(Pages.Start, true, null); await Task.Delay(100); await Hit(0x57, 0x49, 0x4B, 0x49, 0x50); await Task.Delay(300); await Hit(0x08); await Task.Delay(1200); say((address.Text == "wikip" ? "Z ok   " : "Z FAIL ") + "typing right after ctrl+t, then backspace: [" + address.Text + "]"); var u = Current.Url; say((u == Pages.Start && startPage.IsVisible ? "Z ok   " : "Z FAIL ") + "start page still there"); Snap("backspace"); Close(Current);
            Open(Pages.Start, true, null); await Task.Delay(900); await Hit(0x47, 0x49, 0x54, 0x48); await Task.Delay(4000); await Hit(0x55, 0x42); await Task.Delay(300); say((address.Text == "github.com" && startPage.IsVisible ? "Z ok   " : "Z FAIL ") + "typing goes on while the guess is ready: [" + address.Text + "] selected [" + address.SelectedText + "]"); Snap("guessing"); await Hit(0xBE, 0x43, 0x4F, 0x4D, 0xBF, 0x44, 0x4F, 0x54, 0x4E, 0x45, 0x54); await Task.Delay(400); say("text now [" + address.Text + "]"); await Hit(0x0D); await Task.Delay(4000); say((Current.Url == "https://github.com/dotnet" && !Current.Core.CanGoBack ? "Z ok   " : "Z FAIL ") + "longer address wins: " + Current.Url); Close(Current);
            // links under the mouse
            foreach (var early in new[] { false, true })
            {
                Store.Set("early", early); Open("https://en.wikipedia.org/wiki/Circuit_Zandvoort", true, null); await Task.Delay(5000);
                foreach (var n in new[] { 3, 9, 15, 21 })
                {
                    var spot = Store.Json.Deserialize<string>(await Js("(()=>{const a=[...document.querySelectorAll('#mw-content-text p a[href]')].filter(a=>a.origin===location.origin&&a.pathname!==location.pathname&&!a.search)["+n+"];if(!a)return'';a.scrollIntoView({block:'center',behavior:'instant'});const r=a.getClientRects()[0];return Math.round(r.x+r.width/2)+','+Math.round(r.y+r.height/2)})()")); if (spot == "") { say("no link"); continue; } var xy = spot.Split(',');
                    async Task Mouse(string type, string more) => await Current.Core.CallDevToolsProtocolMethodAsync("Input.dispatchMouseEvent", "{\"type\":\"" + type + "\",\"x\":" + xy[0] + ",\"y\":" + xy[1] + more + "}");
                    await Mouse("mouseMoved", ""); await Task.Delay(400); var done = new TaskCompletionSource<bool>(); EventHandler<CoreWebView2DOMContentLoadedEventArgs> f = (s, e) => done.TrySetResult(true); Current.Core.DOMContentLoaded += f; var w = Stopwatch.StartNew();
                    await Mouse("mousePressed", ",\"button\":\"left\",\"clickCount\":1"); await Mouse("mouseReleased", ",\"button\":\"left\",\"clickCount\":1"); await Task.WhenAny(done.Task, Task.Delay(9000)); Current.Core.DOMContentLoaded -= f; var ms = w.ElapsedMilliseconds; await Task.Delay(800);
                    say("Z speed link early=" + early + " " + ms + "ms " + Current.Url + " " + await Js("(e=>Math.round(e.responseStart-e.startTime)+' first byte, '+e.transferSize+' sent, fcp '+Math.round((performance.getEntriesByName('first-contentful-paint')[0]||{}).startTime))(performance.getEntriesByType('navigation')[0])")); Current.Core.GoBack(); await Task.Delay(2500); if (n == 3) say("Z load back/forward cache " + await Js("performance.getEntriesByType('navigation')[0].type+' '+performance.getEntriesByType('navigation')[0].notRestoredReasons"));
                }
                Close(Current);
            }
            // a tab that was let go of
            Store.Set("limit", "200 MB"); foreach (var site in new[] { "https://en.wikipedia.org/wiki/Max_Verstappen", "https://github.com/dotnet/wpf" })
            {
                Open(site, true, null); await Task.Delay(6000); await Js("scrollTo(0,1500)"); await Task.Delay(1500); var z = Current; var cost = Stopwatch.StartNew(); Show(Tabs[0]); var hid = cost.ElapsedMilliseconds; await Task.Delay(30); if (Seen() && Tabs[0].Url == z.Url) say("Z FAIL old page still up"); await Task.Delay(1500); await z.Sleep(); say((z.View == null ? "Z ok   " : "Z FAIL ") + "let go; switching away took " + hid + "ms"); await Task.Delay(1000);
                var w = Stopwatch.StartNew(); Show(z); while (!Seen() && w.ElapsedMilliseconds < 9000) await Task.Delay(5); var first = w.ElapsedMilliseconds; Snap("cover"); while ((z.View == null || z.View.Margin.Left != 0 || !z.View.IsVisible) && w.ElapsedMilliseconds < 9000) await Task.Delay(5); var real = w.ElapsedMilliseconds; var flat = 0; for (var i = 0; i < 20; i++) { if (!Seen()) flat++; await Task.Delay(8); } Snap("real"); await Task.Delay(1500); say("Z speed woke: picture " + first + "ms, page " + real + "ms, blank frames " + flat + ", scroll " + await Js("Math.round(scrollY)")); Snap("after");
            }
            say("Z load memory " + (Engine.Memory() >> 20)); say("Z ok   done");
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
