using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Wisp
{
    // Logins imported from another browser. Windows encrypts the file so only this Windows user can open it.
    // Passwords are only read back at the moment one is filled in.
    static class Passwords
    {
        public class Login { public string id { get; set; } public string site { get; set; } public string user { get; set; } public string secret { get; set; } public long used { get; set; } }
        static readonly byte[] salt = Encoding.UTF8.GetBytes("Wisp logins");
        static string FilePath => Path.Combine(Store.Main, "logins.dat");
        public static List<Login> List = new List<Login>(); // names only, never the passwords

        static List<Login> Open()
        {
            if (!File.Exists(FilePath)) return new List<Login>();
            return Store.Json.Deserialize<List<Login>>(Encoding.UTF8.GetString(ProtectedData.Unprotect(File.ReadAllBytes(FilePath), salt, DataProtectionScope.CurrentUser)));
        }
        static void Save(List<Login> all)
        {
            var tmp = FilePath + ".new"; File.WriteAllBytes(tmp, ProtectedData.Protect(Encoding.UTF8.GetBytes(Store.Json.Serialize(all)), salt, DataProtectionScope.CurrentUser));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, null); else File.Move(tmp, FilePath);
            Names(all);
        }
        static void Names(List<Login> all) => List = all.Select(l => new Login { id = l.id, site = l.site, user = l.user, used = l.used }).ToList();
        public static void Load() { try { Names(Open()); } catch (Exception e) { App.Log(e); } }

        // "https://www.example.com/login" becomes "https://example.com"
        static string Site(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https" && u.Scheme != "http" || u.Host == "") return null;
            var host = u.Host.ToLowerInvariant(); if (host.StartsWith("www.")) host = host.Substring(4);
            return u.Scheme + "://" + host + (u.IsDefaultPort ? "" : ":" + u.Port);
        }
        // A login belongs to the site it was saved on and to that site's other addresses, such as login.example.com for example.com. The exact address comes first.
        public static List<Login> For(string url) { var s = Site(url); return s == null || List.Count == 0 ? new List<Login>() : List.Where(l => Fits(l.site, s)).OrderByDescending(l => Same(l.site, s)).ThenByDescending(l => l.used).ToList(); }
        static string Name(string site) => site.Substring(site.IndexOf('/') + 2);
        // A login saved on a plain http page may be used on the secure version, never the other way around
        static bool Same(string saved, string page) => saved == page || saved.StartsWith("http:") && page.StartsWith("https:") && Name(saved) == Name(page);
        static bool Fits(string saved, string page)
        {
            if (Same(saved, page)) return true; if (!page.StartsWith("https:")) return false;
            string a = Name(saved), b = Name(page); if (a.Contains(":") || b.Contains(":")) return false;
            string End(string h) { var p = h.Split('.'); return p.Length < 2 || p.Last().All(char.IsDigit) ? null : p[p.Length - 2] + "." + p[p.Length - 1]; }
            if (End(a) == null || End(a) != End(b)) return false; var x = Owner(a); return x != null && x == Owner(b);
        }
        // The part of an address one owner has: example.co.uk for shop.example.co.uk, and me.github.io for me.github.io
        static readonly Dictionary<string, string> owners = new Dictionary<string, string>();
        internal static string Owner(string host)
        {
            if (owners.TryGetValue(host, out var known)) return known; var p = host.Split('.'); var best = 1;
            using (var z = new System.IO.Compression.GZipStream(System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("suffixes.gz"), System.IO.Compression.CompressionMode.Decompress)) using (var r = new StreamReader(z))
                for (var line = r.ReadLine(); line != null; line = r.ReadLine())
                {
                    var not = line.StartsWith("!"); var q = (not ? line.Substring(1) : line).Split('.'); if (q.Length > p.Length || q[q.Length - 1] != p[p.Length - 1] && q[q.Length - 1] != "*") continue;
                    var hit = true; for (var i = 1; i <= q.Length && hit; i++) hit = q[q.Length - i] == "*" || q[q.Length - i] == p[p.Length - i]; if (!hit) continue;
                    if (not) { best = q.Length - 1; break; } best = Math.Max(best, q.Length);
                }
            return owners[host] = p.Length > best ? string.Join(".", p.Skip(p.Length - best - 1)) : null;
        }

        public static int Import(string file, out int skipped)
        {
            var rows = Csv(File.ReadAllText(file)); skipped = 0;
            var head = rows.Count == 0 ? new List<string>() : rows[0].Select(h => h.Trim().Trim('\uFEFF').ToLowerInvariant()).ToList();
            int url = head.FindIndex(h => h == "url" || h == "login_uri" || h == "website"), user = head.FindIndex(h => h == "username" || h == "login_username"), pass = head.FindIndex(h => h == "password" || h == "login_password"), when = head.FindIndex(h => h == "timelastused");
            if (url < 0 || user < 0 || pass < 0) throw new Exception("That file isn't a password export. It should be the .csv file that Chrome, Edge or Firefox makes when you export your passwords.");
            var all = Open(); var added = 0;
            foreach (var r in rows.Skip(1))
            {
                if (r.Count <= Math.Max(url, Math.Max(user, pass))) { if (r.Any(c => c != "")) skipped++; continue; }
                var site = Site(r[url]); if (site == null || r[pass] == "") { skipped++; continue; }
                var old = all.FirstOrDefault(l => l.site == site && l.user == r[user]);
                long.TryParse(when >= 0 && when < r.Count ? r[when] : "", out var used);
                if (old != null) { old.secret = r[pass]; if (used > 0) old.used = used; } else all.Add(new Login { id = Guid.NewGuid().ToString("N"), site = site, user = r[user], secret = r[pass], used = used });
                added++;
            }
            Save(all); return added;
        }
        public static void Remove(string id) { var all = Open(); all.RemoveAll(l => l.id == id); Save(all); }
        public static void Clear() { try { File.Delete(FilePath); } catch { } List.Clear(); }

        static List<List<string>> Csv(string t)
        {
            var rows = new List<List<string>>(); var row = new List<string>(); var cell = new StringBuilder(); var quoted = false;
            for (var i = 0; i < t.Length; i++)
            {
                var c = t[i];
                if (quoted) { if (c != '"') cell.Append(c); else if (i + 1 < t.Length && t[i + 1] == '"') { cell.Append('"'); i++; } else quoted = false; }
                else if (c == '"') quoted = true;
                else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
                else if (c == '\n') { row.Add(cell.ToString()); cell.Clear(); rows.Add(row); row = new List<string>(); }
                else if (c != '\r') cell.Append(c);
            }
            if (cell.Length > 0 || row.Count > 0) { row.Add(cell.ToString()); rows.Add(row); }
            return rows;
        }

        // Finds the boxes of a sign-in form. On its own it leaves sign-up forms, half-filled forms and newsletter boxes alone.
        const string Boxes = @"const deep=(r,o=[])=>{for(const e of r.querySelectorAll('*')){if(e.tagName==='INPUT')o.push(e);if(e.shadowRoot)deep(e.shadowRoot,o)}return o};
const find=auto=>{const all=deep(document).filter(e=>!e.disabled&&!e.readOnly&&e.getClientRects().length>0&&getComputedStyle(e).visibility!=='hidden'),name=e=>/^(text|email|tel|)$/.test(e.type),words=e=>[e.name,e.id,e.autocomplete,e.placeholder,e.getAttribute('aria-label')].join(),ps=all.filter(e=>e.type==='password');let p=ps[0],u;
if(auto&&p&&(ps.length>1||/new-password/.test(p.autocomplete)))return{};
if(p){const near=all.filter(e=>name(e)&&(!p.form||e.form===p.form)),before=near.filter(e=>p.compareDocumentPosition(e)&2);u=before.find(e=>/username|email/.test(e.autocomplete))||before.pop()}
else u=all.find(e=>name(e)&&/\busername\b/.test(e.autocomplete))||all.find(e=>name(e)&&(/user|login|identifier/i.test(words(e))||(e.type==='email'||/e-?mail/i.test(words(e)))&&(!auto||/log-?_?in|sign-?_?in|auth|account|sso/i.test(location.href)&&!/sign-?_?up|register|join/i.test(location.href)))&&!/search|newsletter/i.test(words(e)));return{u,p}};
const key=Symbol.for('frostfox'),done=window[key]||Object.defineProperty(window,key,{value:new WeakSet})[key];";

        // Waits for a sign-in form to show up, now or later, and fills it in. Only sites with a saved login get this.
        public static async void Watch(Tab t, Func<bool> here)
        {
            try
            {
                if (Store.Private || !Store.On("fill") || t.Core == null || For(t.Core.Source).Count == 0) return;
                var wait = "new Promise(ok=>{" + Boxes + "let timer,mo;const look=()=>{timer=0;const{u,p}=find(true),e=p||u;if(e&&!done.has(e)){mo.disconnect();for(const n of['focusin','click'])removeEventListener(n,soon,true);ok(true)}},soon=()=>{timer=timer||setTimeout(look,400)};mo=new MutationObserver(soon);mo.observe(document.documentElement,{childList:true,subtree:true});for(const n of['focusin','click'])addEventListener(n,soon,true);look()})";
                for (var i = 0; i < 12; i++)
                {
                    var r = await t.Core.CallDevToolsProtocolMethodAsync("Runtime.evaluate", Store.Json.Serialize(new { expression = wait, awaitPromise = true, returnByValue = true }));
                    if (!r.Contains("true") || r.Contains("exceptionDetails") || t.Core == null || !here()) return;
                    var page = Site(t.Core.Source); var l = page == null ? null : For(t.Core.Source).FirstOrDefault(x => Same(x.site, page) || Usual(x.site) && Usual(page)); if (l == null) return;
                    if (!await Fill(t, l.id, true)) return; await Task.Delay(300);
                }
            }
            catch { } // the page went away
        }
        // On a site's other addresses this only happens by itself where people sign in; anywhere else the key does it
        static bool Usual(string site) { var h = Name(site); var o = Owner(h); return h == o || o != null && System.Text.RegularExpressions.Regex.IsMatch(h.Substring(0, h.Length - o.Length), @"^(login|log-in|signin|sign-in|accounts?|auth|id|idp|sso|secure|my|m|app|web|passport|identity|member|members)\.$"); }

        // Fills the login boxes, only on the site the login belongs to
        public static async Task<bool> Fill(Tab t, string id, bool auto = false)
        {
            var l = Open().FirstOrDefault(x => x.id == id); var page = t?.Core == null ? null : Site(t.Core.Source); if (l == null || page == null || !Fits(l.site, page)) return false;
            var at = new Uri(t.Core.Source).GetLeftPart(UriPartial.Authority);
            var js = "((at,user,pass,auto)=>{if(location.origin!==at)return false;" + Boxes
                + "const put=(e,v)=>{done.add(e);if(auto&&e.value&&e.value!==v)return false;if(!auto)e.focus();const set=()=>{Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(e,v);for(const n of['input','change'])e.dispatchEvent(new Event(n,{bubbles:true,composed:true}))};set();if(auto){let typed=false;e.addEventListener('keydown',()=>typed=true,{once:true});for(const t of[400,1200,2500,5000])setTimeout(()=>{if(!typed&&!e.value&&e.isConnected)set()},t)}return true};"
                + "const{u,p}=find(auto);let ok=true;if(u&&user)ok=put(u,user);if(p){if(ok)put(p,pass);else done.add(p)}return !!(u||p)})(" + string.Join(",", new object[] { at, l.user, l.secret, auto }.Select(s => Store.Json.Serialize(s))) + ")";
            return await t.Core.ExecuteScriptAsync(js) == "true";
        }
    }
}
