using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Wisp
{
    // Copies bookmarks and their icons straight out of the other browsers on this PC. It only ever reads their files.
    static class Import
    {
        public class Source { public string id, name, dir; public bool fox; }
        static List<Source> found;
        public static List<Source> Found => found ?? (found = Look());

        static List<Source> Look()
        {
            var list = new List<Source>(); if (Store.Private) return list;
            string local = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), roam = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
#if SELFTEST
            if (Environment.GetEnvironmentVariable("WISP_BROWSERS") is string fake) local = roam = fake;
#endif
            void Add(string name, string dir, bool fox) => list.Add(new Source { id = list.Count.ToString(), name = name, dir = dir, fox = fox });
            foreach (var b in new[] { ("Chrome", local, @"Google\Chrome\User Data"), ("Edge", local, @"Microsoft\Edge\User Data"), ("Brave", local, @"BraveSoftware\Brave-Browser\User Data"), ("Vivaldi", local, @"Vivaldi\User Data"), ("Opera", roam, @"Opera Software\Opera Stable"), ("Opera GX", roam, @"Opera Software\Opera GX Stable") })
                try
                {
                    var root = Path.Combine(b.Item2, b.Item3); if (!Directory.Exists(root)) continue;
                    var dirs = new[] { root }.Concat(Directory.GetDirectories(root)).Where(d => File.Exists(Path.Combine(d, "Bookmarks"))).ToList(); if (dirs.Count == 0) continue;
                    Dictionary<string, object> names = null; try { names = Map(Map(Store.Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(root, "Local State"))), "profile"), "info_cache"); } catch { }
                    foreach (var d in dirs) Add(b.Item1 + (dirs.Count > 1 ? " (" + ((names != null && Map(names, Path.GetFileName(d)) is Dictionary<string, object> n ? Str(n, "name") : null) ?? Path.GetFileName(d)) + ")" : ""), d, false);
                }
                catch (Exception e) { App.Log(e); }
            foreach (var b in new[] { ("Firefox", Path.Combine(roam, @"Mozilla\Firefox\Profiles")), ("Firefox", Path.Combine(local, @"Packages\Mozilla.Firefox_n80bbvh6b1yt2\LocalCache\Roaming\Mozilla\Firefox\Profiles")), ("LibreWolf", Path.Combine(roam, @"librewolf\Profiles")), ("Zen", Path.Combine(roam, @"zen\Profiles")) })
                try
                {
                    if (!Directory.Exists(b.Item2)) continue;
                    // Firefox often leaves empty profiles behind. The one in use has the newest file.
                    var dirs = Directory.GetDirectories(b.Item2).Where(d => File.Exists(Path.Combine(d, "places.sqlite"))).OrderByDescending(d => new[] { "places.sqlite", "places.sqlite-wal" }.Max(f => File.GetLastWriteTimeUtc(Path.Combine(d, f)))).ToList();
                    if (dirs.Count > 0) Add(b.Item1, dirs[0], true);
                }
                catch (Exception e) { App.Log(e); }
            return list;
        }

        public static List<Store.Mark> Read(Source s) => s.fox ? Firefox(s.dir) : Chromium(s.dir);

        static Dictionary<string, object> Map(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as Dictionary<string, object> : null;
        static string Str(Dictionary<string, object> d, string k) => d != null && d.TryGetValue(k, out var v) ? v as string : null;
        static string Join(string a, string b) { b = (b ?? "").Trim().Replace('/', '\u2215'); if (b == "") b = "Folder"; return a == null ? b : a + "/" + b; }
        static void Keep(List<Store.Mark> list, string url, string title, string folder) { if (url != null && Regex.IsMatch(url, "^https?://", RegexOptions.IgnoreCase)) list.Add(new Store.Mark { url = url, title = string.IsNullOrWhiteSpace(title) ? Regex.Replace(url, "^https?://(www\\.)?|/$", "") : title.Trim(), folder = folder }); }

        static List<Store.Mark> Chromium(string dir)
        {
            var list = new List<Store.Mark>(); var roots = Map(Store.Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(Path.Combine(dir, "Bookmarks"), Encoding.UTF8)), "roots");
            void Walk(Dictionary<string, object> n, string folder)
            {
                if (!(n != null && n.TryGetValue("children", out var c) && c is System.Collections.ArrayList kids)) return;
                foreach (var k in kids.OfType<Dictionary<string, object>>()) if (Str(k, "type") == "folder") Walk(k, Join(folder, Str(k, "name"))); else Keep(list, Str(k, "url"), Str(k, "name"), folder);
            }
            Walk(Map(roots, "bookmark_bar"), null); Walk(Map(roots, "other"), "Other bookmarks"); Walk(Map(roots, "synced"), "Mobile bookmarks"); return list;
        }

        static List<Store.Mark> Firefox(string dir)
        {
            var list = new List<Store.Mark>();
            using (var db = new Db(Path.Combine(dir, "places.sqlite")))
            {
                var all = db.Rows("SELECT b.id, b.type, b.parent, b.title, b.guid, p.url FROM moz_bookmarks b LEFT JOIN moz_places p ON p.id = b.fk ORDER BY b.parent, b.position").ToLookup(r => (string)r[2]);
                void Walk(string id, string folder) { foreach (var r in all[id]) if ((string)r[1] == "2") Walk((string)r[0], Join(folder, (string)r[3])); else if ((string)r[1] == "1") Keep(list, (string)r[5], (string)r[3], folder); }
                foreach (var root in new[] { ("toolbar_____", (string)null), ("menu________", "Bookmarks menu"), ("unfiled_____", "Other bookmarks"), ("mobile______", "Mobile bookmarks") })
                    if (all.SelectMany(g => g).FirstOrDefault(r => (string)r[4] == root.Item1) is object[] top) Walk((string)top[0], root.Item2);
            }
            return list;
        }

        // The icons come along too, so the bar looks right before any site has been opened
        public static void Icons(Source s, List<Store.Mark> marks)
        {
            var want = new HashSet<string>(marks.Select(m => Host(m.url)).Where(h => h != null && !Pages.HasIcon(h)));
            if (want.Count == 0) return;
            using (var db = new Db(Path.Combine(s.dir, s.fox ? "favicons.sqlite" : "Favicons")))
                foreach (var r in db.Rows(s.fox ? "SELECT p.page_url, i.data FROM moz_pages_w_icons p JOIN moz_icons_to_pages t ON t.page_id = p.id JOIN moz_icons i ON i.id = t.icon_id ORDER BY abs(i.width - 32)" : "SELECT m.page_url, b.image_data FROM icon_mapping m JOIN favicon_bitmaps b ON b.icon_id = m.icon_id ORDER BY abs(b.width - 32)"))
                    if (r[1] is byte[] png && png.Length > 8 && png[0] == 0x89 && png[1] == 'P' && Host(r[0] as string) is string h && want.Remove(h)) { Pages.KeepIcon(h, new MemoryStream(png)); if (want.Count == 0) return; }
        }
        static string Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.Host : null;

        // The .html file that every browser can export
        public static List<Store.Mark> Html(string text)
        {
            var list = new List<Store.Mark>(); var path = new Stack<string>(); string next = null; bool bar = false, named = false, split = text.IndexOf("PERSONAL_TOOLBAR_FOLDER", StringComparison.OrdinalIgnoreCase) >= 0;
            foreach (Match m in Regex.Matches(text, "<H3([^>]*)>(.*?)</H3>|<A[^>]*?HREF=\"([^\"]+)\"[^>]*>(.*?)</A>|(<DL)|(</DL)", RegexOptions.IgnoreCase | RegexOptions.Singleline))
            {
                string Plain(string s) => WebUtility.HtmlDecode(Regex.Replace(s, "<.*?>", ""));
                if (m.Groups[2].Success) { next = Plain(m.Groups[2].Value); bar = m.Groups[1].Value.IndexOf("PERSONAL_TOOLBAR_FOLDER", StringComparison.OrdinalIgnoreCase) >= 0; named = true; }
                else if (m.Groups[3].Success) Keep(list, WebUtility.HtmlDecode(m.Groups[3].Value), Plain(m.Groups[4].Value), path.Count > 0 ? path.Peek() : null);
                else if (m.Groups[5].Success) { path.Push(bar && named ? null : !named ? (split ? "Other bookmarks" : null) : Join(path.Count > 0 ? path.Peek() : null, next)); named = false; }
                else if (path.Count > 0) path.Pop();
            }
            return list;
        }

        // Reads a copy of a browser's database with the SQLite that comes with Windows, so the browser can stay open
        class Db : IDisposable
        {
            const string Dll = "winsqlite3.dll";
            [DllImport(Dll, EntryPoint = "sqlite3_open16", CharSet = CharSet.Unicode)] static extern int Open(string file, out IntPtr db);
            [DllImport(Dll, EntryPoint = "sqlite3_close")] static extern int Close(IntPtr db);
            [DllImport(Dll, EntryPoint = "sqlite3_prepare16_v2", CharSet = CharSet.Unicode)] static extern int Prepare(IntPtr db, string sql, int bytes, out IntPtr st, IntPtr tail);
            [DllImport(Dll, EntryPoint = "sqlite3_step")] static extern int Step(IntPtr st);
            [DllImport(Dll, EntryPoint = "sqlite3_finalize")] static extern int Finish(IntPtr st);
            [DllImport(Dll, EntryPoint = "sqlite3_column_count")] static extern int Count(IntPtr st);
            [DllImport(Dll, EntryPoint = "sqlite3_column_type")] static extern int Type(IntPtr st, int i);
            [DllImport(Dll, EntryPoint = "sqlite3_column_text16")] static extern IntPtr Text(IntPtr st, int i);
            [DllImport(Dll, EntryPoint = "sqlite3_column_blob")] static extern IntPtr Blob(IntPtr st, int i);
            [DllImport(Dll, EntryPoint = "sqlite3_column_bytes")] static extern int Bytes(IntPtr st, int i);
            readonly IntPtr db; readonly string dir = Path.Combine(Path.GetTempPath(), "wisp-import-" + Guid.NewGuid().ToString("N"));
            public Db(string file)
            {
                Directory.CreateDirectory(dir);
                try
                {
                    foreach (var end in new[] { "", "-wal" }) if (File.Exists(file + end)) using (var a = new FileStream(file + end, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete)) using (var b = File.Create(Path.Combine(dir, "db" + end))) a.CopyTo(b);
                    if (Open(Path.Combine(dir, "db"), out db) != 0) throw new IOException("Its bookmarks file couldn't be opened.");
                }
                catch { Dispose(); throw; }
            }
            public List<object[]> Rows(string sql)
            {
                var list = new List<object[]>(); if (Prepare(db, sql, -1, out var st, IntPtr.Zero) != 0) throw new IOException("Its bookmarks are saved in a way Frostfox can't read.");
                try { int step; while ((step = Step(st)) == 100) { var r = new object[Count(st)]; for (var i = 0; i < r.Length; i++) { var t = Type(st, i); if (t == 4) { var b = new byte[Bytes(st, i)]; if (b.Length > 0) Marshal.Copy(Blob(st, i), b, 0, b.Length); r[i] = b; } else if (t != 5) r[i] = Marshal.PtrToStringUni(Text(st, i)); } list.Add(r); } if (step != 101) throw new IOException("Its bookmarks file couldn't be read all the way."); }
                finally { Finish(st); }
                return list;
            }
            public void Dispose() { if (db != IntPtr.Zero) Close(db); try { Directory.Delete(dir, true); } catch { } }
        }
    }
}
