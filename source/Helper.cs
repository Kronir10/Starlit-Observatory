// Starlit Observatory - the part that runs with admin rights. It sends totals to the window and does nothing else.
// It ends by itself as soon as the window closes or tracking is switched off.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace Observatory
{
    // What is read now and then: the health of the drives every hour, and Windows' own write history when it is worth it. Each has its own time, so trouble with one does not hold up the other.
    public class Rounds
    {
        DateTime drives = DateTime.MinValue, past = DateTime.MinValue; int failed;
        public void Go(Action<List<string>> send)
        {
            bool did = false;
            if (DateTime.UtcNow >= drives) { send(Health.Lines()); drives = DateTime.UtcNow.AddHours(1); did = true; }
            if (DateTime.UtcNow >= past) { int minutes; send(Helper.Past(ref failed, out minutes)); past = DateTime.UtcNow.AddMinutes(minutes); did = true; }
            if (did) GC.Collect();
        }
    }

    public static class Helper
    {
        public static string Clean(string s) { return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        public static string N(double v) { return Math.Round(v).ToString("0", CultureInfo.InvariantCulture); }

        public static int Run(string pipeName, int windowId)
        {
            NamedPipeClientStream pipe = new NamedPipeClientStream(".", pipeName, PipeDirection.InOut, PipeOptions.None, TokenImpersonationLevel.Anonymous);
            try { pipe.Connect(10000); } catch (TimeoutException) { return 1; } catch (IOException) { return 1; }
            Process window; try { window = Process.GetProcessById(windowId); } catch (ArgumentException) { return 1; }
            object gate = new object(); bool ended = false; StreamWriter to = new StreamWriter(pipe, new UTF8Encoding(false), 65536);
            Action<List<string>> send = delegate(List<string> lines) { lock (gate) { if (ended) return; try { foreach (string l in lines) to.WriteLine(l); to.Flush(); } catch (IOException) { ended = true; } catch (ObjectDisposedException) { ended = true; } } };
            WriteTracker tracker = null;
            try
            {
#if DEMO
                Demo.Run(send, window, delegate { return ended; }); return 0;
#endif
                tracker = new WriteTracker(); if (!tracker.Start()) { send(new List<string> { "PROBLEM\t" + Clean(tracker.Problem) }); return 2; }
                send(new List<string> { "STARTED" });
                Thread past = new Thread(delegate() { Rounds rounds = new Rounds(); while (!ended) { rounds.Go(send); Thread.Sleep(1000); } }); past.IsBackground = true; past.Priority = ThreadPriority.BelowNormal; past.Start();
                Process me = Process.GetCurrentProcess(); TimeSpan cpu = me.TotalProcessorTime; Stopwatch clock = Stopwatch.StartNew();
                while (!ended && !window.HasExited)
                {
                    Thread.Sleep(2000); tracker.FindNames(); if (!tracker.Running) { send(new List<string> { "PROBLEM\t" + Clean(tracker.Problem ?? "tracking stopped") }); return 3; }
                    List<Total> apps; List<FileTotal> files; tracker.Snapshot(out apps, out files, 60); List<string> o = new List<string>();
                    foreach (Total t in apps) o.Add("A\t" + Clean(t.App) + "\t" + t.Drive + "\t" + N(t.Asked) + "\t" + N(t.OnDisk));
                    foreach (FileTotal f in files) o.Add("F\t" + Clean(f.Path) + "\t" + Clean(f.App ?? "") + "\t" + N(f.Asked) + "\t" + N(f.OnDisk));
                    me.Refresh(); TimeSpan now = me.TotalProcessorTime; o.Add("USE\t" + ((now - cpu).TotalSeconds / clock.Elapsed.TotalSeconds / Environment.ProcessorCount * 100).ToString("0.000", CultureInfo.InvariantCulture) + "\t" + N(me.WorkingSet64)); cpu = now; clock.Restart();
                    if (tracker.Lost > 0) o.Add("LOST\t" + tracker.Lost); o.Add("END"); send(o);
                }
                return 0;
            }
            finally { ended = true; if (tracker != null) try { tracker.Stop(); } catch { } try { pipe.Dispose(); } catch { } }
        }

        // Windows often has its history file locked, so there are three ways to read it. Only daily totals per app leave this method.
        public static List<string> Past(ref int failed, out int minutes)        // minutes until it is worth reading again; failed counts how often in a row it did not work
        {
            string path = Path.Combine(Environment.SystemDirectory, @"sru\SRUDB.dat"); List<string> refused = new List<string>(); string[] way = { "a normal read", "a read straight from the drive", "Windows' own copy tool" };
            for (int i = 0; i < way.Length; i++)
                try
                {
                    List<HistoryRow> rows; int skipped; Stopwatch t = Stopwatch.StartNew(); using (HistoryFile h = new HistoryFile(new MemoryStream(i == 0 ? Reach.Normally(path) : i == 1 ? Reach.FromDrive(path) : Reach.WithTool(path), false))) { rows = h.Rows(); skipped = h.BadPages; }
                    if (rows.Count == 0) throw new InvalidDataException("no records in it"); int twice = DropTwins(rows); List<string> o = new List<string>();
                    foreach (IGrouping<string, HistoryRow> g in rows.GroupBy(r => r.Utc.AddMinutes(-1).ToLocalTime().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\t" + Clean(AppName(r.App)))) { long w = g.Sum(r => r.Written); if (w > 0) o.Add("H\t" + g.Key + "\t" + w.ToString(CultureInfo.InvariantCulture)); }
                    o.Add("NOTE\t" + way[i] + " gave " + rows.Count + " records in " + t.Elapsed.TotalSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s, " + skipped + " pages skipped" + (twice > 0 ? ", " + twice + " counted twice by Windows" : "") + (refused.Count > 0 ? ". Before that: " + Clean(string.Join("; ", refused.ToArray())) : "")); o.Add("HEND\t"); minutes = i == 2 ? 720 : 60; failed = 0; return o;
                }
                catch (Exception e) { refused.Add(way[i] + ": " + e.Message); }
            string msg = string.Join("; ", refused.ToArray());
            failed++; minutes = msg.Contains("too big") || msg.Contains("compressed or encrypted") ? 720 : failed == 1 ? 10 : failed == 2 ? 30 : 60;        // what passes is soon over, and what lasts is not worth much work
            return new List<string> { "HEND\t" + Clean(msg) };
        }
        // Work done through a right-click menu is charged both to the app that did it and to another app in the same menu, with nearly the same figures. Only one is kept.
        public static int DropTwins(List<HistoryRow> rows)
        {
            HashSet<HistoryRow> drop = new HashSet<HistoryRow>();
            foreach (IGrouping<DateTime, HistoryRow> g in rows.Where(r => r.Written > 1e9 && r.Writes > 1000).GroupBy(r => r.Utc))
            {
                List<HistoryRow> l = g.OrderByDescending(r => r.Written).ToList();
                for (int i = 1; i < l.Count; i++) for (int j = 0; j < i; j++) if (!drop.Contains(l[j]) && l[i].App != l[j].App && Near(l[i].Written, l[j].Written) && Near(l[i].Writes, l[j].Writes) && Near(l[i].Read, l[j].Read)) { drop.Add(l[i]); break; }
            }
            rows.RemoveAll(r => drop.Contains(r)); return drop.Count;
        }
        static bool Near(long a, long b) { return Math.Abs(a - b) <= Math.Max(a, b) * 0.002; }

        public static string AppName(string app)
        {
            if (app == "System") return "Windows"; if (app.StartsWith("!!")) { string[] p = app.Split('!'); if (p.Length > 2 && p[2].Length > 0) return p[2]; }
            int i = app.LastIndexOf('\\'); return i >= 0 && i < app.Length - 1 ? app.Substring(i + 1) : app;
        }
    }
}
