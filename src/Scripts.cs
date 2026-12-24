using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;

namespace Wisp
{
    // One user script. The facts come from the ==UserScript== block at its top.
    class Script
    {
        public string id { get; set; } public bool on { get; set; } = true; public string from { get; set; } public List<string> allowed { get; set; } = new List<string>(); public long asked { get; set; }
        [System.Web.Script.Serialization.ScriptIgnore] public string Code = "", Name = "Script", Version = "", About = "", When = "document-idle"; 
        [System.Web.Script.Serialization.ScriptIgnore] public List<string> Yes = new List<string>(), No = new List<string>(), Shown = new List<string>(), Libs = new List<string>(), Connect = new List<string>(), Grants = new List<string>();
        [System.Web.Script.Serialization.ScriptIgnore] public Dictionary<string, string> Files = new Dictionary<string, string>();
        [System.Web.Script.Serialization.ScriptIgnore] public bool NoFrames; [System.Web.Script.Serialization.ScriptIgnore] public string Update;
        [System.Web.Script.Serialization.ScriptIgnore] public Dictionary<string, object> Values = new Dictionary<string, object>();
        [System.Web.Script.Serialization.ScriptIgnore] public readonly string Token = Scripts.Random(), Reply = Scripts.Random(), Door = "_" + Scripts.Random();

        public void Read(string code)
        {
            var block = Regex.Match(code, @"//\s*==UserScript==(.*?)//\s*==/UserScript==", RegexOptions.Singleline); if (!block.Success) throw new Exception("This isn't a user script. It needs a ==UserScript== block at the top.");
            Code = code; Yes.Clear(); No.Clear(); Shown.Clear(); Libs.Clear(); Connect.Clear(); Grants.Clear(); Files.Clear(); NoFrames = false; When = "document-idle"; Update = null; Name = "Script"; Version = About = "";
            foreach (Match m in Regex.Matches(block.Groups[1].Value, @"^\s*//\s*@([\w:-]+)[ \t]*([^\r\n]*?)\s*$", RegexOptions.Multiline))
            {
                var v = m.Groups[2].Value;
                switch (m.Groups[1].Value)
                {
                    case "name": Name = v; break; case "version": Version = v; break; case "description": About = v; break; case "run-at": When = v; break; case "noframes": NoFrames = true; break;
                    case "match": Yes.Add(Match(v)); Shown.Add(v); break; case "include": Yes.Add(Glob(v)); Shown.Add(v); break; case "exclude": No.Add(Glob(v)); break; case "exclude-match": No.Add(Match(v)); break;
                    case "require": if (Web(v)) Libs.Add(v); break; case "connect": Connect.Add(v.ToLowerInvariant()); break; case "grant": Grants.Add(v); break;
                    case "resource": { var i = v.IndexOfAny(new[] { ' ', '\t' }); if (i > 0 && Web(v.Substring(i).Trim())) Files[v.Substring(0, i)] = v.Substring(i).Trim(); break; }
                    case "updateURL": if (Update == null && Web(v)) Update = v; break; case "downloadURL": if (Web(v)) Update = v; break;
                }
            }
            if (Yes.Count == 0) { Yes.Add("^https?://.*$"); Shown.Add("*"); }
        }
        static bool Web(string u) => Regex.IsMatch(u, "^https?://", RegexOptions.IgnoreCase);
        static string Stars(string s) => Regex.Escape(s).Replace("/", "\\/").Replace("\\*", ".*").Replace("\\ ", " ").Replace("\\#", "#");
        public static string Match(string p)
        {
            if (p == "<all_urls>" || p == "*") return "^(https?|file):.*$";
            var m = Regex.Match(p, @"^(\*|https?|file)://(\*|(?:\*\.)?[^/*]+|)(/.*)?$"); if (!m.Success) return Glob(p);
            var host = m.Groups[2].Value; host = host == "*" ? "[^/]*" : host.StartsWith("*.") ? "(?:[^/]+\\.)?" + Stars(host.Substring(2)) : Stars(host);
            return "^" + (m.Groups[1].Value == "*" ? "https?" : m.Groups[1].Value) + ":\\/\\/" + host + (host.Contains("\\:") || host == "[^/]*" ? "" : "(?::\\d+)?") + (m.Groups[3].Success ? Stars(m.Groups[3].Value) : "\\/.*") + "$";
        }
        public static string Glob(string p)
        {
            if (p.Length > 2 && p[0] == '/' && p.EndsWith("/")) return p.Substring(1, p.Length - 2);
            return "^" + Stars(p).Replace("\\.tld", "\\.[a-z.]{2,12}") + "$";
        }
        public bool Everywhere => Shown.Any(s => s == "*" || s == "<all_urls>" || Regex.IsMatch(s, @"^(\*|https?\*?|http\*):?//\*(/\*)?$"));
        public string Where => Everywhere ? "every website" : string.Join(", ", Shown.Select(s => Regex.Replace(Regex.Match(s, @"://([^/]*)").Groups[1].Value, @"^\*\.|^www\.|^\*", "")).Select(s => s == "" ? "some websites" : s).Distinct().Take(5));
        // A script may contact its own site and the ones it lists
        public bool MayReach(string host, string page) { host = host.ToLowerInvariant(); return Connect.Concat(allowed).Any(c => c == "*" || c == "self" && host == page || host == c || host.EndsWith("." + c)) || host == page; }
    }

    // Runs user scripts, like Tampermonkey does in Chrome
    static class Scripts
    {
        public static List<Script> All = new List<Script>();
        static string Dir => Path.Combine(Store.Main, "Scripts");
        static readonly HttpClient web = new HttpClient(new HttpClientHandler { UseCookies = false, AllowAutoRedirect = false, AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate }) { Timeout = TimeSpan.FromMinutes(5) };
        class Tied { public readonly Dictionary<string, string> code = new Dictionary<string, string>(), values = new Dictionary<string, string>(); }
        static readonly ConditionalWeakTable<CoreWebView2, Tied> tied = new ConditionalWeakTable<CoreWebView2, Tied>();
        public class Command { public string Id, Name; public Script By; public Action Run; }
        public static readonly ConditionalWeakTable<Tab, List<Command>> Commands = new ConditionalWeakTable<Tab, List<Command>>();
        static readonly Dictionary<string, CancellationTokenSource> going = new Dictionary<string, CancellationTokenSource>();

        public static string Random() { var b = new byte[16]; using (var r = RandomNumberGenerator.Create()) r.GetBytes(b); return string.Concat(b.Select(x => x.ToString("x2"))); }
        static string FileOf(Script s, string end) => Path.Combine(Dir, s.id + end);
        static string Lib(string url) { using (var h = SHA256.Create()) return Path.Combine(Dir, "lib-" + string.Concat(h.ComputeHash(Encoding.UTF8.GetBytes(url)).Take(12).Select(x => x.ToString("x2")))); }

        public static void Load()
        {
            if (Store.Private) return;
            foreach (var s in Store.Read<List<Script>>("scripts.json", Store.Main) ?? new List<Script>())
                try { s.Read(File.ReadAllText(FileOf(s, ".user.js"))); if (File.Exists(FileOf(s, ".json"))) s.Values = Store.Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(FileOf(s, ".json"))) ?? s.Values; All.Add(s); } catch (Exception e) { App.Log(e); }
        }
        static void Save() => Store.Write("scripts.json", All);

        // ---------- adding and changing ----------
        public static bool IsLink(string url) => !Store.Private && url != null && Regex.IsMatch(url, @"^https?://[^?#]+\.user\.js(?:[?#].*)?$", RegexOptions.IgnoreCase) && !Regex.IsMatch(url, @"^https?://(www\.)?github\.com/[^/]+/[^/]+/blob/");
        static bool asking;
        public static async void Install(string url)
        {
            if (asking) return; asking = true; var win = MainWindow.Me;
            try
            {
                var code = await Get(url); var s = new Script(); s.Read(code); var old = All.FirstOrDefault(x => x.from == url || x.Name == s.Name);
                if (Look.Ask(win, (old != null ? "Update " : "Add ") + s.Name + "?", "This script can read and change " + (s.Everywhere ? "every website" : "pages on " + s.Where) + ", including things you type there. Only add it if you trust it.", old != null ? "Update script" : "Add script"))
                { await Put(old?.id, code, url); win.OpenOwn("scripts"); }
            }
            catch (Exception e) { App.Log(e); Look.Ask(win, "Couldn't add the script", e.Message, "OK", null); }
            finally { asking = false; }
        }
        public static async Task<Script> Put(string id, string code, string from)
        {
            var s = All.FirstOrDefault(x => x.id == id) ?? new Script { id = Random().Substring(0, 12) }; var test = new Script(); test.Read(code); Directory.CreateDirectory(Dir);
            foreach (var u in test.Libs.Concat(test.Files.Values)) if (!File.Exists(Lib(u))) try { var b = await Bytes(u); File.WriteAllBytes(Lib(u), b); } catch (Exception e) { throw new Exception("A file this script needs couldn't be downloaded: " + u + ". " + e.Message); }
            s.Read(code); if (from != null) s.from = from; File.WriteAllText(FileOf(s, ".user.js"), code); if (!All.Contains(s)) All.Add(s); Save(); await Everywhere(); Pages.Refresh(); return s;
        }
        public static async Task Turn(Script s, bool on) { s.on = on; Save(); await Everywhere(); Pages.Refresh(); }
        public static async Task Remove(Script s) { All.Remove(s); Save(); foreach (var end in new[] { ".user.js", ".json" }) try { File.Delete(FileOf(s, end)); } catch { } await Everywhere(); Pages.Refresh(); }

        static async Task<byte[]> Bytes(string url)
        {
            for (var i = 0; i < 8; i++)
                using (var r = await web.GetAsync(url))
                {
                    if ((int)r.StatusCode >= 300 && (int)r.StatusCode < 400 && r.Headers.Location != null) { url = new Uri(new Uri(url), r.Headers.Location).AbsoluteUri; continue; }
                    if (!r.IsSuccessStatusCode) throw new Exception("The website answered with error " + (int)r.StatusCode + "."); return await r.Content.ReadAsByteArrayAsync();
                }
            throw new Exception("The website kept redirecting.");
        }
        static async Task<string> Get(string url) => Encoding.UTF8.GetString(await Bytes(url)).TrimStart('\uFEFF');

        // Scripts update by themselves once a day, unless a new version wants to run on more websites
        public static async Task CheckUpdates()
        {
            foreach (var s in All.Where(x => (x.Update ?? x.from) != null && DateTimeOffset.UtcNow.ToUnixTimeSeconds() - x.asked > 86400).ToList())
                try
                {
                    s.asked = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); Save(); var url = s.Update ?? s.from; if (url.EndsWith(".meta.js")) url = s.from ?? Regex.Replace(url, @"\.meta\.js$", ".user.js");
                    var code = await Get(url); var n = new Script(); n.Read(code); if (n.Name != s.Name || !Newer(n.Version, s.Version) || n.Shown.Except(s.Shown).Any() || n.Connect.Except(s.Connect).Any()) continue; await Put(s.id, code, null);
                }
                catch (Exception e) { App.Log(e); }
        }
        public static bool Newer(string a, string b)
        {
            var x = Regex.Matches(a, @"\d+").Cast<Match>().Select(m => long.TryParse(m.Value, out var n) ? n : 0).ToList(); var y = Regex.Matches(b, @"\d+").Cast<Match>().Select(m => long.TryParse(m.Value, out var n) ? n : 0).ToList();
            for (var i = 0; i < Math.Max(x.Count, y.Count); i++) { var p = i < x.Count ? x[i] : 0; var q = i < y.Count ? y[i] : 0; if (p != q) return p > q; } return false;
        }

        // ---------- putting scripts into pages ----------
        static async Task Everywhere() { foreach (var t in MainWindow.Me.Tabs.ToList()) if (t.Core != null) try { await Attach(t.Core); } catch (Exception e) { App.Log(e); } }
        public static async Task Attach(CoreWebView2 c)
        {
            if (Store.Private) return; var mine = tied.GetOrCreateValue(c);
            foreach (var id in mine.code.Values.Concat(mine.values.Values).ToList()) c.RemoveScriptToExecuteOnDocumentCreated(id); mine.code.Clear(); mine.values.Clear();
            foreach (var s in All.Where(x => x.on).ToList()) { mine.code[s.id] = await c.AddScriptToExecuteOnDocumentCreatedAsync(Body(s)); mine.values[s.id] = await c.AddScriptToExecuteOnDocumentCreatedAsync(Opening(s)); }
        }
        // Saved values go in separately, right after the script, so changing one doesn't mean sending the whole script again
        static string Opening(Script s) => "window[" + J(s.Door) + "]&&window[" + J(s.Door) + "](" + J(s.Values) + ")";
        static readonly HashSet<Script> stale = new HashSet<Script>(); static bool waiting;
        static async void Freshen(Script s)
        {
            stale.Add(s); if (waiting) return; waiting = true; await Task.Delay(60); waiting = false; var list = stale.ToList(); stale.Clear();
            foreach (var t in MainWindow.Me.Tabs.ToList())
                foreach (var x in list) try { if (t.Core == null || !tied.TryGetValue(t.Core, out var mine) || !mine.values.TryGetValue(x.id, out var old)) continue; t.Core.RemoveScriptToExecuteOnDocumentCreated(old); mine.values[x.id] = await t.Core.AddScriptToExecuteOnDocumentCreatedAsync(Opening(x)); } catch (Exception e) { App.Log(e); }
        }
        static string J(object o) => Store.Json.Serialize(o).Replace("\u2028", "\\u2028").Replace("\u2029", "\\u2029");
        static string Mime(string url) => Regex.Match(url.Split('?', '#')[0], @"\.(\w+)$").Groups[1].Value.ToLowerInvariant() is var x && x == "css" ? "text/css" : x == "png" ? "image/png" : x == "svg" ? "image/svg+xml" : x == "jpg" || x == "jpeg" ? "image/jpeg" : x == "json" ? "application/json" : "text/plain";
        static string Body(Script s)
        {
            var files = new Dictionary<string, object>(); foreach (var f in s.Files) try { files[f.Key] = new { mime = Mime(f.Value), data = Convert.ToBase64String(File.ReadAllBytes(Lib(f.Value))) }; } catch { }
            var libs = new StringBuilder(); foreach (var u in s.Libs) try { libs.Append(File.ReadAllText(Lib(u)).TrimStart('\uFEFF')).Append("\n;\n"); } catch { }
            var facts = J(new { door = s.Door, token = s.Token, reply = s.Reply, yes = s.Yes, no = s.No, noframes = s.NoFrames, when = s.When, files, info = new { scriptHandler = "Diglett", version = Store.Version, scriptMetaStr = Regex.Match(s.Code, @"==UserScript==.*?==/UserScript==", RegexOptions.Singleline).Value, script = new { name = s.Name, version = s.Version, description = s.About, matches = s.Shown, grant = s.Grants, @namespace = "", resources = new object[0] } } });
            return Frame.Replace("/*FACTS*/", facts) + "(function(" + Names + "){" + libs + s.Code + "\n})";
        }
        const string Names = "GM_info,unsafeWindow,GM,GM_getValue,GM_setValue,GM_deleteValue,GM_listValues,GM_getValues,GM_setValues,GM_deleteValues,GM_addValueChangeListener,GM_removeValueChangeListener,GM_addStyle,GM_addElement,GM_xmlhttpRequest,GM_openInTab,GM_setClipboard,GM_notification,GM_registerMenuCommand,GM_unregisterMenuCommand,GM_getResourceText,GM_getResourceURL,GM_download,GM_log";

        // The part around each script. It runs before anything on the page and keeps its own copies of what it needs, so the page can't listen in on a script or borrow its abilities.
        const string Frame = @"(run=>{'use strict';const F=/*FACTS*/;const url=location.href.split('#')[0];if(!/^(https?|file):/.test(url)||F.noframes&&top!==self)return;
const hit=l=>l.some(r=>{try{return new RegExp(r,'i').test(url)}catch{return false}});if(!hit(F.yes)||hit(F.no))return;
const W=window,V8=W.chrome&&chrome.webview;if(!V8)return;const post=V8.postMessage.bind(V8),str=JSON.stringify,copy=v=>v===undefined?v:JSON.parse(str(v)),apply=Reflect.apply,read=Object.getOwnPropertyDescriptor(MessageEvent.prototype,'data').get,halt=Event.prototype.stopImmediatePropagation,Resp=W.Response,Bl=W.Blob,later=setTimeout.bind(W);
const JP=JSON.parse,un64=atob.bind(W),en64=btoa.bind(W);
const send=o=>post('gm:'+F.token+str(o));
const b64=s=>{const b=un64(s),u=new Uint8Array(b.length);for(let i=0;i<b.length;i++)u[i]=b.charCodeAt(i);return u};
const to64=u=>{let s='';for(let i=0;i<u.length;i+=32768)s+=String.fromCharCode.apply(null,u.subarray(i,i+32768));return en64(s)};
Object.defineProperty(W,F.door,{configurable:true,value:start=>{delete W[F.door];
const vals=Object.assign(Object.create(null),start),watch=new Map(),asks=new Map(),menus=new Map();let n=0;
V8.addEventListener('message',e=>{const m=apply(read,e,[]);if(!m||m.gm!==F.reply)return;apply(halt,e,[]);
if(m.k==='val'){const old=vals[m.key];if(m.gone)delete vals[m.key];else vals[m.key]=m.value;tell(m.key,old,m.gone?undefined:m.value,true)}
else if(m.k==='menu'){const f=menus.get(m.id);f&&f(new MouseEvent('click'))}
else{const a=asks.get(m.id);a&&a(m)}});
const tell=(k,a,b,far)=>{for(const w of watch.values())if(w.k===k)try{w.f(k,a,b,far)}catch(e){console.error(e)}};
const GM_getValue=(k,d)=>k in vals?copy(vals[k]):d;
const GM_setValue=(k,v)=>{k=String(k);if(v===undefined)return GM_deleteValue(k);const old=vals[k];vals[k]=copy(v);send({k:'set',key:k,value:v});if(str(old)!==str(v))tell(k,old,v,false)};
const GM_deleteValue=k=>{k=String(k);if(!(k in vals))return;const old=vals[k];delete vals[k];send({k:'del',key:k});tell(k,old,undefined,false)};
const GM_listValues=()=>Object.keys(vals);
const GM_getValues=o=>{if(!o)return copy(Object.assign({},vals));const r={};if(Array.isArray(o)){for(const k of o)if(k in vals)r[k]=copy(vals[k])}else for(const k in o)r[k]=GM_getValue(k,o[k]);return r};
const GM_setValues=o=>{for(const k in o)GM_setValue(k,o[k])},GM_deleteValues=l=>{for(const k of l)GM_deleteValue(k)};
const GM_addValueChangeListener=(k,f)=>{watch.set(++n,{k,f});return n},GM_removeValueChangeListener=i=>{watch.delete(i)};
const spot=f=>{const p=document.head||document.documentElement;if(p)f(p);else{const o=new MutationObserver(()=>{const p=document.head||document.documentElement;if(p){o.disconnect();f(p)}});o.observe(document,{childList:true,subtree:true})}};
const GM_addStyle=css=>{const s=document.createElement('style');s.textContent=css;spot(p=>p.append(s));return s};
const GM_addElement=(a,b,c)=>{const inside=typeof a!=='string',tag=inside?b:a,at=(inside?c:b)||{},e=document.createElement(tag);for(const k in at)if(k==='textContent')e.textContent=at[k];else e.setAttribute(k,at[k]);if(inside)a.append(e);else spot(p=>p.append(e));return e};
const GM_xmlhttpRequest=d=>{const id=F.reply.slice(0,6)+(++n);let off=false,fin,fail;const done=new Promise((a,b)=>{fin=a;fail=b});done.catch(()=>{});
const call=(name,r)=>{const f=d[name];if(typeof f==='function')try{f.call(r,r)}catch(e){console.error(e)}};
const end=(name,r)=>{asks.delete(id);call(name,r);call('onloadend',r);name==='onload'?fin(r):fail(r)};
const base={readyState:4,status:0,statusText:'',finalUrl:String(d.url),responseHeaders:'',responseText:'',response:null,context:d.context};
asks.set(id,m=>{if(m.k==='error')return end(m.why==='timeout'?'ontimeout':m.why==='abort'?'onabort':'onerror',Object.assign({},base,{error:m.text}));
const u=b64(m.data),type=(/^content-type:\s*([^\r\n]*)/im.exec(m.headers)||[])[1]||'';let text;const set=(/charset=[\x22']?([\w-]+)/i.exec(d.overrideMimeType||type)||[])[1]||'utf-8';const T=()=>{if(text===undefined)try{text=new TextDecoder(set).decode(u)}catch{text=new TextDecoder().decode(u)}return text};
const r={readyState:4,status:m.status,statusText:m.statusText,finalUrl:m.url,responseHeaders:m.headers,context:d.context,get responseText(){return T()},get responseXML(){try{return new DOMParser().parseFromString(T(),/xml/.test(type)&&!/html/.test(type)?'text/xml':'text/html')}catch{return null}}};
let res;switch(d.responseType){case'json':try{res=JP(T())}catch{res=null}break;case'blob':res=new Bl([u],{type});break;case'arraybuffer':res=u.buffer;break;case'document':res=r.responseXML;break;case'stream':res=new Resp(u).body;break;default:res=T()}r.response=res;
call('onprogress',Object.assign({lengthComputable:true,loaded:u.length,total:u.length},r));call('onreadystatechange',r);end('onload',r)});
call('onloadstart',base);(async()=>{const h=Object.assign({},d.headers);let body=null;if(d.data!=null&&d.data!==''){if(typeof d.data==='string'&&!d.binary)body=to64(new TextEncoder().encode(d.data));else{const q=new Resp(d.data);body=to64(new Uint8Array(await q.arrayBuffer()));const t=q.headers.get('content-type');if(t&&!Object.keys(h).some(k=>/^content-type$/i.test(k)))h['Content-Type']=t}}
if(!off)send({k:'xhr',id,method:String(d.method||'GET').toUpperCase(),url:new URL(d.url,location.href).href,headers:h,body,anon:!!d.anonymous,wait:d.timeout||0,user:d.user,pass:d.password})})().catch(e=>end('onerror',Object.assign({},base,{error:String(e)})));
return{abort(){if(off)return;off=true;send({k:'abort',id});if(asks.has(id))end('onabort',base)},done}};
const GM_openInTab=(u,o)=>{const back=typeof o==='boolean'?o:!(o&&o.active);send({k:'tab',url:new URL(u,location.href).href,back});return{close(){},closed:false,onclose:null}};
const GM_setClipboard=t=>send({k:'clip',text:String(t)});
const GM_notification=(a,b)=>{const o=typeof a==='object'?a:{text:a,title:b};send({k:'note',title:o.title||F.info.script.name,text:String(o.text||'')});if(typeof o.ondone==='function')later(o.ondone,5000)};
const GM_registerMenuCommand=(name,f,o)=>{const id=String(o&&o.id||++n);menus.set(id,f);send({k:'menu',id,name:String(name)});return id},GM_unregisterMenuCommand=id=>{menus.delete(String(id));send({k:'unmenu',id:String(id)})};
const file=k=>F.files[k],GM_getResourceText=k=>file(k)?new TextDecoder().decode(b64(file(k).data)):null,GM_getResourceURL=k=>file(k)?'data:'+file(k).mime+';base64,'+file(k).data:null;
const GM_download=(a,b)=>{const o=typeof a==='object'?a:{url:a,name:b};return GM_xmlhttpRequest({url:o.url,headers:o.headers,responseType:'blob',onerror:o.onerror,onload(r){const l=document.createElement('a'),u=URL.createObjectURL(r.response);l.href=u;l.download=o.name||'';l.click();later(()=>URL.revokeObjectURL(u),30000);o.onload&&o.onload(r)}})};
const GM_log=(...a)=>console.log(...a),info=F.info;info.scriptWillUpdate=true;
const P=f=>async(...a)=>f(...a);const GM={info,getValue:P(GM_getValue),setValue:P(GM_setValue),deleteValue:P(GM_deleteValue),listValues:P(GM_listValues),getValues:P(GM_getValues),setValues:P(GM_setValues),deleteValues:P(GM_deleteValues),addValueChangeListener:P(GM_addValueChangeListener),removeValueChangeListener:P(GM_removeValueChangeListener),addStyle:P(GM_addStyle),addElement:P(GM_addElement),xmlHttpRequest:d=>{const r=GM_xmlhttpRequest(d);r.done.abort=r.abort;return r.done},openInTab:P(GM_openInTab),setClipboard:P(GM_setClipboard),notification:P(GM_notification),registerMenuCommand:P(GM_registerMenuCommand),unregisterMenuCommand:P(GM_unregisterMenuCommand),getResourceText:P(GM_getResourceText),getResourceUrl:P(GM_getResourceURL),download:P(GM_download),log:GM_log};
const go=()=>{try{run.call(W,info,W,GM,GM_getValue,GM_setValue,GM_deleteValue,GM_listValues,GM_getValues,GM_setValues,GM_deleteValues,GM_addValueChangeListener,GM_removeValueChangeListener,GM_addStyle,GM_addElement,GM_xmlhttpRequest,GM_openInTab,GM_setClipboard,GM_notification,GM_registerMenuCommand,GM_unregisterMenuCommand,GM_getResourceText,GM_getResourceURL,GM_download,GM_log)}catch(e){console.error('Script '+info.script.name+' stopped:',e)}};
const when=(ok,f)=>{if(ok())return f();const o=new MutationObserver(()=>{if(ok()){o.disconnect();f()}});o.observe(document,{childList:true,subtree:true})};
const ready=f=>document.readyState==='loading'?document.addEventListener('DOMContentLoaded',f,{once:true}):f();
switch(F.when){case'document-start':when(()=>document.documentElement,go);break;case'document-body':when(()=>document.body,go);break;case'document-end':ready(go);break;case'context-menu':GM_registerMenuCommand(info.script.name,go);break;default:ready(()=>later(go,0))}
}})})";

        // ---------- what scripts ask for ----------
        public static void Got(Tab t, string page, CoreWebView2WebMessageReceivedEventArgs e, Action<string> answer)
        {
            string raw; try { raw = e.TryGetWebMessageAsString(); } catch { return; }
            if (raw == null || raw.Length < 36 || !raw.StartsWith("gm:", StringComparison.Ordinal)) return; var s = All.FirstOrDefault(x => x.on && string.CompareOrdinal(x.Token, 0, raw, 3, 32) == 0); if (s == null) return;
            Do(t, s, page, Store.Json.Deserialize<Dictionary<string, object>>(raw.Substring(35)), o => { try { answer(J(o)); } catch { } });
        }
        static async void Do(Tab t, Script s, string page, Dictionary<string, object> m, Action<Dictionary<string, object>> answer)
        {
            string S(string k) => m.TryGetValue(k, out var v) ? v as string : null; Dictionary<string, object> Say(string k) => new Dictionary<string, object> { ["gm"] = s.Reply, ["k"] = k, ["id"] = S("id") };
            try
            {
                switch (S("k"))
                {
                    case "set": s.Values[S("key")] = m["value"]; Changed(t, s, S("key"), false); break;
                    case "del": s.Values.Remove(S("key")); Changed(t, s, S("key"), true); break;
                    case "tab": if (Regex.IsMatch(S("url"), "^https?://", RegexOptions.IgnoreCase)) MainWindow.Me.Open(S("url"), !(bool)m["back"], t); break;
                    case "clip": Clipboard.SetText(S("text") == "" ? " " : S("text")); break;
                    case "note": MainWindow.Me.Note(S("title"), S("text")); break;
                    case "menu": { var l = Commands.GetOrCreateValue(t); l.RemoveAll(c => c.By == s && c.Id == S("id")); if (l.Count < 60) l.Add(new Command { Id = S("id"), Name = S("name"), By = s, Run = () => answer(Say("menu")) }); break; }
                    case "unmenu": Commands.GetOrCreateValue(t).RemoveAll(c => c.By == s && c.Id == S("id")); break;
                    case "abort": if (going.TryGetValue(s.id + S("id"), out var stop)) stop.Cancel(); break;
                    case "xhr": await Fetch(t, s, page, m, S, answer, Say); break;
                }
            }
            catch (Exception e) { App.Log(e); }
        }
        static void Changed(Tab from, Script s, string key, bool gone)
        {
            var o = new Dictionary<string, object> { ["gm"] = s.Reply, ["k"] = "val", ["key"] = key, ["gone"] = gone, ["value"] = gone ? null : s.Values[key] }; var json = J(o);
            foreach (var t in MainWindow.Me.Tabs) if (t != from && t.Core != null && !t.Internal) try { t.Core.PostWebMessageAsJson(json); } catch { }
            Freshen(s); if (!later.TryGetValue(s, out var timer)) { later[s] = timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) }; timer.Tick += (a, b) => { timer.Stop(); Keep(s); }; } timer.Stop(); timer.Start();
        }
        static readonly Dictionary<Script, DispatcherTimer> later = new Dictionary<Script, DispatcherTimer>();
        static void Keep(Script s) { if (All.Contains(s)) try { File.WriteAllText(FileOf(s, ".json"), Store.Json.Serialize(s.Values)); } catch (Exception e) { App.Log(e); } }
        public static void Flush() { foreach (var p in later) if (p.Value.IsEnabled) { p.Value.Stop(); Keep(p.Key); } }

        static readonly SemaphoreSlim oneAsk = new SemaphoreSlim(1); static readonly HashSet<string> refused = new HashSet<string>();
        static async Task<bool> May(Script s, string host, string page)
        {
            if (s.MayReach(host, page)) return true; if (refused.Contains(s.id + host)) return false;
            await oneAsk.WaitAsync();
            try
            {
                if (s.MayReach(host, page)) return true; if (refused.Contains(s.id + host)) return false;
                if (Look.Ask(MainWindow.Me, "Let " + s.Name + " contact " + host + "?", "The script didn't say it needs this site. It could send it things from the page you're on, and read what the site answers.", "Allow", "Block")) { s.allowed.Add(host); Save(); return true; }
                refused.Add(s.id + host); return false;
            }
            finally { oneAsk.Release(); }
        }
        static async Task Fetch(Tab t, Script s, string page, Dictionary<string, object> m, Func<string, string> S, Action<Dictionary<string, object>> answer, Func<string, Dictionary<string, object>> Say)
        {
            var key = s.id + S("id"); var stop = new CancellationTokenSource(); going[key] = stop; var wait = m["wait"] is int w && w > 0; if (wait) stop.CancelAfter((int)m["wait"]);
            void Fail(string why, string text) { var o = Say("error"); o["why"] = why; o["text"] = text; answer(o); }
            try
            {
                var url = new Uri(S("url")); var method = S("method"); var body = S("body") == null ? null : Convert.FromBase64String(S("body")); var home = Uri.TryCreate(page, UriKind.Absolute, out var p) ? p.Host.ToLowerInvariant() : "";
                var head = (m["headers"] as Dictionary<string, object> ?? new Dictionary<string, object>()).ToDictionary(h => h.Key, h => Convert.ToString(h.Value), StringComparer.OrdinalIgnoreCase); var start = url.Host;
                for (var hop = 0; hop < 12; hop++)
                {
                    if (url.Scheme != "http" && url.Scheme != "https") { Fail("error", "Only web addresses work here."); return; }
                    if (!await May(s, url.Host, home)) { Fail("error", "Blocked: " + url.Host); return; }
                    using (var q = new HttpRequestMessage(new HttpMethod(method), url))
                    {
                        if (body != null && method != "GET" && method != "HEAD") q.Content = new ByteArrayContent(body);
                        foreach (var h in head) { if (Regex.IsMatch(h.Key, "^(host|content-length|connection|accept-encoding|transfer-encoding)$", RegexOptions.IgnoreCase) || url.Host != start && Regex.IsMatch(h.Key, "^(authorization|cookie)$", RegexOptions.IgnoreCase)) continue; if (!q.Headers.TryAddWithoutValidation(h.Key, h.Value)) { q.Content?.Headers.Remove(h.Key); q.Content?.Headers.TryAddWithoutValidation(h.Key, h.Value); } }
                        if (q.Content != null && q.Content.Headers.ContentType == null) q.Content.Headers.TryAddWithoutValidation("Content-Type", "text/plain;charset=UTF-8");
                        if (S("user") != null && url.Host == start) q.Headers.TryAddWithoutValidation("Authorization", "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes(S("user") + ":" + S("pass"))));
                        if (!head.ContainsKey("User-Agent") && t.Core != null) q.Headers.TryAddWithoutValidation("User-Agent", t.Core.Settings.UserAgent); if (!head.ContainsKey("Accept")) q.Headers.TryAddWithoutValidation("Accept", "*/*"); if (!head.ContainsKey("Accept-Language")) q.Headers.TryAddWithoutValidation("Accept-Language", System.Globalization.CultureInfo.CurrentUICulture.Name + ",en;q=0.8");
                        if (!(bool)m["anon"] && !head.ContainsKey("Cookie") && t.Core != null) { var jar = await t.Core.CookieManager.GetCookiesAsync(url.AbsoluteUri); if (jar.Count > 0) q.Headers.TryAddWithoutValidation("Cookie", string.Join("; ", jar.Select(c => c.Name + "=" + c.Value))); }
                        using (var r = await web.SendAsync(q, HttpCompletionOption.ResponseHeadersRead, stop.Token))
                        {
                            var code = (int)r.StatusCode; if ((code == 301 || code == 302 || code == 303 || code == 307 || code == 308) && r.Headers.Location != null) { url = new Uri(url, r.Headers.Location); if (code < 307 && method != "HEAD") { if (method != "GET") { method = "GET"; body = null; } } continue; }
                            if (r.Content.Headers.ContentLength > 60_000_000) { Fail("error", "That file is too big."); return; }
                            byte[] data; using (var from = await r.Content.ReadAsStreamAsync()) using (var to = new MemoryStream()) { var buf = new byte[81920]; int n; while ((n = await from.ReadAsync(buf, 0, buf.Length, stop.Token)) > 0) { to.Write(buf, 0, n); if (to.Length > 60_000_000) { Fail("error", "That file is too big."); return; } } data = to.ToArray(); }
                            var o = Say("done"); o["status"] = code; o["statusText"] = r.ReasonPhrase ?? ""; o["url"] = url.AbsoluteUri; o["headers"] = string.Concat(r.Headers.Concat(r.Content.Headers).Where(h => !h.Key.StartsWith("Set-Cookie", StringComparison.OrdinalIgnoreCase)).Select(h => h.Key.ToLowerInvariant() + ": " + string.Join(", ", h.Value) + "\r\n")); o["data"] = Convert.ToBase64String(data); answer(o); return;
                        }
                    }
                }
                Fail("error", "The website kept redirecting.");
            }
            catch (OperationCanceledException) { Fail(wait ? "timeout" : "abort", "Stopped."); }
            catch (Exception e) { Fail("error", e.GetBaseException().Message); }
            finally { going.Remove(key); stop.Dispose(); }
        }
    }
}
