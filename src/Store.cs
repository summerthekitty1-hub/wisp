using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Threading;

namespace Wisp
{
    // Everything Frostfox remembers: settings, bookmarks, history and open tabs.
    static class Store
    {
        public static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue, RecursionLimit = 100 };
        public static readonly string AppDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        public static readonly string Version = Assembly.GetExecutingAssembly().GetName().Version.ToString(3);
        public static bool Private;
        // Frostfox used to be called Wisp, then Diglett. Anyone who had it then keeps their folder, so nothing gets lost or signed out.
        static string Home() { var at = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData); foreach (var n in new[] { "Wisp", "Diglett" }) { var old = Path.Combine(at, n); if (File.Exists(Path.Combine(old, "settings.json")) || Directory.Exists(Path.Combine(old, "Profile"))) return old; } return Path.Combine(at, "Frostfox"); }
        public static string Main = Home();
        public static string Data = Main;

        static readonly Dictionary<string, object> Defaults = new Dictionary<string, object>
        {
            ["theme"] = "Match Windows", ["accent"] = "Violet", ["layout"] = "Two rows", ["size"] = "Normal", ["marks"] = true, ["markIcons"] = false, ["homeBtn"] = false, ["darkSites"] = true, ["zoom"] = "100%", ["motion"] = true,
            ["open"] = "Start page", ["pins"] = true, ["clock"] = false, ["clock24"] = false, ["finder"] = false, ["logo"] = true, ["wallpaper"] = "Stars",
            ["engine"] = "Google", ["suggest"] = false, ["fromHistory"] = true,
            ["sleep"] = true, ["sleepAfter"] = "15 minutes", ["sound"] = true, ["nextTo"] = false, ["switchTo"] = false, ["warn"] = true,
            ["popups"] = true,
            ["tracking"] = "Balanced", ["clear"] = false, ["clearCookies"] = false, ["passwords"] = false, ["fill"] = true, ["autofill"] = false, ["camera"] = "Ask", ["location"] = "Block", ["notify"] = "Block",
            ["early"] = true, ["game"] = true, ["limit"] = "200 MB", ["lean"] = false, ["gpu"] = true, ["showMemory"] = false,
            ["folder"] = "", ["askSave"] = false, ["showDone"] = true,
        };
        static Dictionary<string, object> values = new Dictionary<string, object>();
        public static event Action<string> Changed;

        public class Mark { public string title { get; set; } public string url { get; set; } public string folder { get; set; } }
        public class Visit
        {
            string name, low, site; public string title { get => name; set { name = value; low = null; } } public string url { get; set; } public long time { get; set; } public int count { get; set; }
            // Worked out once, so searching a long history takes no time while typing
            static string Bare(string u) { var i = u.IndexOf("://", StringComparison.Ordinal); i = i < 0 ? 0 : i + 3; return string.CompareOrdinal(u, i, "www.", 0, 4) == 0 ? u.Substring(i + 4) : u.Substring(i); }
            public bool Has(string text) { if (low == null) low = (name + "\n" + Bare(url ?? "")).ToLowerInvariant(); return low.IndexOf(text, StringComparison.Ordinal) >= 0; }
            // The site's name if this is its front page, otherwise nothing
            public string Front() { if (site == null) site = url != null && url.StartsWith("https://", StringComparison.Ordinal) && Store.Front.IsMatch(url) ? Bare(url).Split('/')[0] : ""; return site; }
        }
        public class OpenTab { public string title { get; set; } public string url { get; set; } public bool active { get; set; } }
        public class Spot { public double x { get; set; } public double y { get; set; } public double w { get; set; } public double h { get; set; } public bool max { get; set; } }

        // The shortcuts on the new tab page
        public class Shortcut { public string title { get; set; } public string url { get; set; } }
        public static List<Shortcut> Shortcuts = new List<Shortcut>();
        public static void SaveShortcuts() => Write("shortcuts.json", Shortcuts);
        static void LoadShortcuts()
        {
            var had = Read<List<Shortcut>>("shortcuts.json", Main); if (had != null) { Shortcuts = had; return; } if (Private) return;
            // The first time, start with the sites opened most often
            Shortcuts = History.Where(v => v.count > 2 && v.Front() != "").OrderByDescending(v => v.count).GroupBy(v => v.Front()).Select(g => g.First()).Take(8).Select(v => new Shortcut { title = Short(v.title, v.Front()), url = v.url }).ToList(); if (Shortcuts.Count > 0) SaveShortcuts();
        }
        static string Short(string title, string site) { var t = System.Text.RegularExpressions.Regex.Split(title ?? "", @"\s[\u00b7|\u2013\u2014:-]\s")[0].Trim(); return t == "" || t.Length > 24 || t.StartsWith("http") ? site : t; }
        public static List<Mark> Marks = new List<Mark>();
        public static List<Visit> History = new List<Visit>();
        static readonly HashSet<string> dirty = new HashSet<string>();
        static DispatcherTimer saver;

        public static void Load()
        {
            Directory.CreateDirectory(Data);
            values = Read<Dictionary<string, object>>("settings.json", Main) ?? values;
            Marks = Read<List<Mark>>("bookmarks.json", Main) ?? Marks;
            if (!Private) History = Read<List<Visit>>("history.json", Main) ?? History;
            LoadShortcuts(); Passwords.Load();
            saver = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            saver.Tick += (s, e) => Flush(true);
        }

        public static T Read<T>(string name, string dir = null) where T : class
        {
            var p = Path.Combine(dir ?? Data, name);
            try { return File.Exists(p) ? Json.Deserialize<T>(File.ReadAllText(p)) : null; }
            catch { try { File.Copy(p, p + ".broken", true); } catch { } return null; }
        }

        static volatile int version;
        public static void Write(string name, object value, JavaScriptSerializer with = null)
        {
            if (Private) return;
            var p = Path.Combine(Data, name);
            try
            {
                File.WriteAllText(p + ".new", (with ?? Json).Serialize(value));
                if (File.Exists(p)) File.Replace(p + ".new", p, null); else File.Move(p + ".new", p);
            }
            catch { }
        }

        // The history is one large file, so it isn't written again for every single page
        static void Later(string what)
        {
            var slow = what == "history" && dirty.All(d => d == "history"); dirty.Add(what); if (slow && saver.IsEnabled) return;
            saver.Stop(); saver.Interval = TimeSpan.FromSeconds(slow ? 30 : 2); saver.Start();
        }
        static readonly object disk = new object();
        public static void Flush(bool later = false)
        {
            saver.Stop();
            if (dirty.Remove("settings")) Write("settings.json", values);
            if (dirty.Remove("marks")) Write("bookmarks.json", Marks);
            if (dirty.Remove("history"))
            {
                // A long history takes a moment to write, so do it away from the window
                var copy = History.Select(v => new Visit { title = v.title, url = v.url, time = v.time, count = v.count }).ToList(); var mine = ++version;
                void Save() { lock (disk) if (mine == version) Write("history.json", copy, new JavaScriptSerializer { MaxJsonLength = int.MaxValue }); }
                if (later) System.Threading.Tasks.Task.Run((Action)Save); else Save();
            }
        }

        public static object Get(string key) => values.TryGetValue(key, out var v) && v != null && Defaults.TryGetValue(key, out var d) && v.GetType() == d.GetType() ? v : Defaults[key];
        public static bool On(string key) => (bool)Get(key);
        public static string Str(string key) => (string)Get(key);
        public static Dictionary<string, object> All() => Defaults.Keys.ToDictionary(k => k, Get);

        public static void Set(string key, object value)
        {
            if (!Defaults.TryGetValue(key, out var d) || value == null || value.GetType() != d.GetType()) return;
            values[key] = value; Later("settings"); Changed?.Invoke(key);
        }
        public static void Reset() { values.Clear(); Later("settings"); Changed?.Invoke("*"); }

        public static bool IsMarked(string url) => Marks.Any(m => m.url == url);
        public static void ToggleMark(string title, string url)
        {
            if (Marks.RemoveAll(m => m.url == url) == 0) Marks.Add(new Mark { title = title, url = url });
            Later("marks"); Changed?.Invoke("bookmarks");
        }
        public static int AddMarks(IEnumerable<Mark> more)
        {
            var have = new HashSet<string>(Marks.Select(m => m.url)); var n = Marks.Count;
            foreach (var m in more) if (have.Add(m.url)) Marks.Add(m);
            Later("marks"); Changed?.Invoke("bookmarks"); return Marks.Count - n;
        }
        public static void Rename(Mark m, string title) { if (string.IsNullOrWhiteSpace(title)) return; m.title = title.Trim(); Later("marks"); Changed?.Invoke("bookmarks"); }
        public static void RemoveFolder(string f) { Marks.RemoveAll(m => m.folder == f || m.folder?.StartsWith(f + "/", StringComparison.Ordinal) == true); Later("marks"); Changed?.Invoke("bookmarks"); }
        public static void RemoveMark(string url) { Marks.RemoveAll(m => m.url == url); Later("marks"); Changed?.Invoke("bookmarks"); }

        public static void Visited(string title, string url)
        {
            if (Private) return;
            var old = History.FindIndex(v => v.url == url);
            var count = 1;
            if (old >= 0) { count += History[old].count; History.RemoveAt(old); }
            History.Insert(0, new Visit { title = string.IsNullOrWhiteSpace(title) ? url : title, url = url, time = DateTimeOffset.Now.ToUnixTimeMilliseconds(), count = count });
            if (History.Count > 5000) History.RemoveRange(5000, History.Count - 5000);
            Later("history");
        }
        static readonly System.Text.RegularExpressions.Regex Front = new System.Text.RegularExpressions.Regex("^https://[^/]+/([a-z]{2}(-[a-z]{2})?/)?$", System.Text.RegularExpressions.RegexOptions.IgnoreCase | System.Text.RegularExpressions.RegexOptions.Compiled);
        public class Site { public string name, url; public int count; }
        // The front page of a site you've been to before, found by the start of its name
        public static Site Known(string start, bool whole = false)
        {
            Site best = null; if (start.Length == 0 || start.IndexOf(' ') >= 0) return null;
            foreach (var v in History)
            {
                var name = v.Front(); if (name.Length == 0) continue;
                if ((whole ? name == start : name.StartsWith(start, StringComparison.Ordinal)) && (best == null || v.count > best.count)) best = new Site { name = name, url = v.url, count = v.count };
            }
            return best;
        }
        public static void Retitle(string title, string url) { var v = History.FirstOrDefault(h => h.url == url); if (v != null && !string.IsNullOrWhiteSpace(title)) v.title = title; }
        public static void Forget(string url) { if (url == null) History.Clear(); else History.RemoveAll(v => v.url == url); Later("history"); }
    }
}
