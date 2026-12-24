using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.Web.WebView2.Core;
using Microsoft.Win32;

namespace Wisp
{
    class Download
    {
        public string Id = Guid.NewGuid().ToString("N"), Path;
        public CoreWebView2DownloadOperation Op;
        public Tab From;
        public string State => Op.State == CoreWebView2DownloadState.InProgress ? "going" : Op.State == CoreWebView2DownloadState.Completed ? "done" : "stopped";
        public object Info() => new { id = Id, name = System.IO.Path.GetFileName(Path), site = Uri.TryCreate(Op.Uri, UriKind.Absolute, out var u) ? u.Host : "", got = Op.BytesReceived, total = (long)(Op.TotalBytesToReceive ?? 0), state = State };
    }

    static class Downloads
    {
        public static readonly List<Download> List = new List<Download>();
        public static bool Busy => List.Any(d => d.State == "going");
        static DateTime shown;

        public static void Begin(Tab t, CoreWebView2DownloadStartingEventArgs e)
        {
            e.Handled = true;
            if (Store.On("askSave"))
            {
                var d = new SaveFileDialog { FileName = Path.GetFileName(e.ResultFilePath), InitialDirectory = Path.GetDirectoryName(e.ResultFilePath), Filter = "All files|*.*" };
                if (d.ShowDialog(MainWindow.Me) != true) { e.Cancel = true; return; }
                e.ResultFilePath = d.FileName;
            }
            var x = new Download { Path = e.ResultFilePath, Op = e.DownloadOperation, From = t }; List.Insert(0, x);
            if (t != null) t.Downloading = true;
            x.Op.BytesReceivedChanged += (s, a) => { if (DateTime.UtcNow - shown > TimeSpan.FromMilliseconds(300)) { shown = DateTime.UtcNow; Tell(); } };
            x.Op.StateChanged += (s, a) =>
            {
                if (t != null) t.Downloading = List.Any(d => d.From == t && d.State == "going");
                Tell(); if (x.State == "done" && Store.On("showDone")) MainWindow.Me.Finished(x);
            };
            Tell();
        }
        static void Tell() { foreach (var w in MainWindow.All) w.DownloadsChanged(); Pages.Refresh(); }

        public static void Act(string id, string what)
        {
            var d = List.FirstOrDefault(x => x.Id == id); if (d == null) return;
            if (what == "stop") d.Op.Cancel();
            else if (what == "forget") { if (d.State != "going") { List.Remove(d); Tell(); } }
            else if (!File.Exists(d.Path)) Look.Ask(MainWindow.Me, "File not found", "It was moved or deleted.", "OK", null);
            else if (what == "open") try { Process.Start(d.Path); } catch { Process.Start("explorer.exe", "/select,\"" + d.Path + "\""); }
            else if (what == "show") Process.Start("explorer.exe", "/select,\"" + d.Path + "\"");
        }
    }
}
