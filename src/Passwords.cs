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
        public class Login { public string id { get; set; } public string site { get; set; } public string user { get; set; } public string secret { get; set; } }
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
        static void Names(List<Login> all) => List = all.Select(l => new Login { id = l.id, site = l.site, user = l.user }).ToList();
        public static void Load() { try { Names(Open()); } catch (Exception e) { App.Log(e); } }

        // "https://www.example.com/login" becomes "https://example.com"
        static string Site(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != "https" && u.Scheme != "http" || u.Host == "") return null;
            var host = u.Host.ToLowerInvariant(); if (host.StartsWith("www.")) host = host.Substring(4);
            return u.Scheme + "://" + host + (u.IsDefaultPort ? "" : ":" + u.Port);
        }
        public static List<Login> For(string url) { var s = Site(url); return s == null ? new List<Login>() : List.Where(l => l.site == s).ToList(); }

        public static int Import(string file, out int skipped)
        {
            var rows = Csv(File.ReadAllText(file)); skipped = 0;
            var head = rows.Count == 0 ? new List<string>() : rows[0].Select(h => h.Trim().Trim('\uFEFF').ToLowerInvariant()).ToList();
            int url = head.FindIndex(h => h == "url" || h == "login_uri" || h == "website"), user = head.FindIndex(h => h == "username" || h == "login_username"), pass = head.FindIndex(h => h == "password" || h == "login_password");
            if (url < 0 || user < 0 || pass < 0) throw new Exception("That file isn't a password export. It should be the .csv file that Chrome, Edge or Firefox makes when you export your passwords.");
            var all = Open(); var added = 0;
            foreach (var r in rows.Skip(1))
            {
                if (r.Count <= Math.Max(url, Math.Max(user, pass))) { if (r.Any(c => c != "")) skipped++; continue; }
                var site = Site(r[url]); if (site == null || r[pass] == "") { skipped++; continue; }
                var old = all.FirstOrDefault(l => l.site == site && l.user == r[user]);
                if (old != null) old.secret = r[pass]; else all.Add(new Login { id = Guid.NewGuid().ToString("N"), site = site, user = r[user], secret = r[pass] });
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

        // Fills the login boxes, only when the user picked the login and only on the site it belongs to
        public static async Task<bool> Fill(Tab t, string id)
        {
            var l = Open().FirstOrDefault(x => x.id == id); if (l == null || t?.Core == null || Site(t.Core.Source) != l.site) return false;
            var at = new Uri(t.Core.Source).GetLeftPart(UriPartial.Authority);
            var js = "((at,user,pass)=>{if(location.origin!==at)return false;const seen=e=>!e.disabled&&!e.readOnly&&e.getClientRects().length>0;const all=[...document.querySelectorAll('input')].filter(seen);"
                + "const put=(e,v)=>{e.focus();Object.getOwnPropertyDescriptor(HTMLInputElement.prototype,'value').set.call(e,v);e.dispatchEvent(new Event('input',{bubbles:true}));e.dispatchEvent(new Event('change',{bubbles:true}))};"
                + "const p=all.find(e=>e.type==='password'),name=e=>/^(text|email|tel|)$/.test(e.type);let u=p?all.slice(0,all.indexOf(p)).filter(name).pop():all.find(e=>name(e)&&/user|email|login|identifier/i.test([e.type,e.name,e.id,e.autocomplete].join()));"
                + "if(u&&user)put(u,user);if(p)put(p,pass);return !!(u||p)})(" + string.Join(",", new[] { at, l.user, l.secret }.Select(s => Store.Json.Serialize(s))) + ")";
            return await t.Core.ExecuteScriptAsync(js) == "true";
        }
    }
}
