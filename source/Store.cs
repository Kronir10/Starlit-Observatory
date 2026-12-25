// Starlit Observatory - daily totals: kept in small text files, plus the days Windows remembers.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace Observatory
{
    public class Unusual { public bool Today; public string App; public List<DateTime> Days; public DateTime Biggest; public double Written, Usual; }        // one app, and the days on which it alone was far above its usual

    public class DayLog        // what Write Trails itself has counted, day by day
    {
        readonly string folder; readonly Dictionary<string, Total> last = new Dictionary<string, Total>(); public DateTime Day; double minutes, lastClock = -1; Dictionary<string, Total> own = new Dictionary<string, Total>(), other, both; double otherMinutes;
        public Dictionary<string, Total> Today { get { return other == null ? own : both ?? (both = Together(own, other)); } }        // what was counted here, and what the background tracker counted
        public double Minutes { get { return minutes + otherMinutes; } } public double LastClock { get { return Math.Max(0, lastClock); } }
        public static Dictionary<string, Total> Together(Dictionary<string, Total> a, Dictionary<string, Total> b)
        {
            Dictionary<string, Total> o = new Dictionary<string, Total>(); foreach (Dictionary<string, Total> d in new Dictionary<string, Total>[] { a, b }) foreach (KeyValuePair<string, Total> t in d) { Total had; if (!o.TryGetValue(t.Key, out had)) o[t.Key] = had = new Total { App = t.Value.App, Drive = t.Value.Drive }; had.Asked += t.Value.Asked; had.OnDisk += t.Value.OnDisk; } return o;
        }
        public KeyValuePair<double, Dictionary<string, Total>>? Other { get { return other == null ? (KeyValuePair<double, Dictionary<string, Total>>?)null : new KeyValuePair<double, Dictionary<string, Total>>(otherMinutes, other); } }
        public void SetOther(List<Total> now, double itsMinutes, DateTime day)        // null when there is no background tracker
        {
            both = null; if (now == null) { other = null; otherMinutes = 0; return; } if (day.Date != Day) { Save(); Open(day); } other = now.ToDictionary(t => t.App + "\t" + t.Drive); otherMinutes = itsMinutes;
        }
        // Moves another folder's days into this one, before that folder is removed. Read first, add later.
        public static Dictionary<DateTime, KeyValuePair<double, Dictionary<string, Total>>> ReadAll(string folder) { return ReadAll(folder, DateTime.MinValue); }
        public static Dictionary<DateTime, KeyValuePair<double, Dictionary<string, Total>>> ReadAll(string folder, DateTime since)
        {
            Dictionary<DateTime, KeyValuePair<double, Dictionary<string, Total>>> o = new Dictionary<DateTime, KeyValuePair<double, Dictionary<string, Total>>>(); if (!Directory.Exists(folder)) return o; foreach (string f in Directory.GetFiles(folder, "*.txt")) { DateTime d; double m; if (DateTime.TryParseExact(Path.GetFileNameWithoutExtension(f), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d >= since) try { Dictionary<string, Total> t = Load(f, out m); o[d] = new KeyValuePair<double, Dictionary<string, Total>>(m, t); } catch (IOException) { } } return o;
        }
        public void AddAll(Dictionary<DateTime, KeyValuePair<double, Dictionary<string, Total>>> days)
        {
            Save(); foreach (KeyValuePair<DateTime, KeyValuePair<double, Dictionary<string, Total>>> d in days) { DayLog l = new DayLog(folder, d.Key); l.own = Together(l.own, d.Value.Value); l.minutes += d.Value.Key; l.Save(); } both = null; Open(Day);
        }
        public DayLog(string where, DateTime day) { folder = where; Open(day); }
        string FileOf(DateTime d) { return Path.Combine(folder, d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt"); }
        void Open(DateTime day) { Day = day.Date; double m; own = Load(FileOf(Day), out m); minutes = m; both = null; }
        static Dictionary<string, Total> Load(string file, out double minutes)
        {
            Dictionary<string, Total> d = new Dictionary<string, Total>(); minutes = 0; if (!File.Exists(file)) return d;
            foreach (string l in File.ReadAllLines(file)) { string[] p = l.Split('\t'); double a, b; if (p.Length == 2 && p[0] == "minutes") double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out minutes); else if (p.Length == 4 && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out a) && double.TryParse(p[3], NumberStyles.Float, CultureInfo.InvariantCulture, out b)) d[p[0] + "\t" + p[1]] = new Total { App = p[0], Drive = p[1], Asked = a, OnDisk = b }; }
            return d;
        }
        public void Turn(DateTime now) { if (now.Date == Day || other != null) return; Save(); Open(now); NewSession(); }        // a new day while nothing is being counted
        public void NewSession() { last.Clear(); lastClock = -1; }
        public void Take(List<Total> now, DateTime when, double clockMinutes)       // running totals since tracking began; only the difference is added
        {
            if (when.Date != Day) { Save(); Open(when); }
            both = null; if (lastClock >= 0) minutes += Math.Min(1, Math.Max(0, clockMinutes - lastClock));        // a bigger step means the PC was asleep
            lastClock = clockMinutes;
            foreach (Total t in now)
            {
                string k = t.App + "\t" + t.Drive; Total was, sum; double a = t.Asked, b = t.OnDisk; if (last.TryGetValue(k, out was)) { a -= was.Asked; b -= was.OnDisk; }
                last[k] = t; if (!own.TryGetValue(k, out sum)) own[k] = sum = new Total { App = t.App, Drive = t.Drive }; sum.Asked = Math.Max(0, sum.Asked + a); sum.OnDisk = Math.Max(0, sum.OnDisk + b);
            }
        }
        public void Save()
        {
            if (own.Count == 0) return; Directory.CreateDirectory(folder); StringBuilder s = new StringBuilder("minutes\t" + minutes.ToString("0.0", CultureInfo.InvariantCulture) + "\r\n");
            foreach (Total t in own.Values.Where(t => t.Asked >= 1 || t.OnDisk >= 1).OrderByDescending(t => t.OnDisk)) s.Append(t.App).Append('\t').Append(t.Drive).Append('\t').Append(t.Asked.ToString("0", CultureInfo.InvariantCulture)).Append('\t').Append(t.OnDisk.ToString("0", CultureInfo.InvariantCulture)).Append("\r\n");
            string f = FileOf(Day), n = f + ".new"; File.WriteAllText(n, s.ToString(), new UTF8Encoding(false)); if (File.Exists(f)) File.Replace(n, f, null); else File.Move(n, f);
        }
    }

    public class Past        // the days Windows remembers, by app
    {
        public readonly SortedDictionary<DateTime, Dictionary<string, double>> Days = new SortedDictionary<DateTime, Dictionary<string, double>>();
        // Downloading and updating is what these do, so a busy day is no surprise.
        public static readonly HashSet<string> Expected = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "steam.exe", "EpicGamesLauncher.exe", "Battle.net.exe", "Agent.exe", "GalaxyClient.exe", "EADesktop.exe", "EABackgroundService.exe", "upc.exe", "UbisoftConnect.exe", "XboxPcApp.exe", "gamingservices.exe", "TiWorker.exe", "TrustedInstaller.exe", "MoUsoCoreWorker.exe", "ModOrganizer.exe", "Vortex.exe", "qbittorrent.exe" };
        public void Add(DateTime day, string app, double written) { Dictionary<string, double> d; if (!Days.TryGetValue(day, out d)) Days[day] = d = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); double had; d.TryGetValue(app, out had); d[app] = had + written; }
        public double Of(DateTime day, string app) { Dictionary<string, double> d; double v; if (!Days.TryGetValue(day, out d)) return 0; return app == null ? d.Values.Sum() : d.TryGetValue(app, out v) ? v : 0; }
        public bool AfterGap(DateTime day) { return Days.Count > 0 && day > Days.Keys.First() && Days.ContainsKey(day) && !Days.ContainsKey(day.AddDays(-1)); }
        static double Middle(List<double> v) { if (v.Count == 0) return 0; v.Sort(); return v.Count % 2 == 1 ? v[v.Count / 2] : (v[v.Count / 2 - 1] + v[v.Count / 2]) / 2; }
        public double Usual(string app, DateTime except) { return Middle(Days.Where(d => d.Key != except && !AfterGap(d.Key)).Select(d => app == null ? d.Value.Values.Sum() : d.Value.ContainsKey(app) ? d.Value[app] : 0).Where(v => app == null || v > 0).ToList()); }
        // At least 20 GB in a day, and at least ten times that app's usual day. When several apps jump on the same day, the apps are not the story:
        // something big was being written, and Windows credits part of that to whatever else is running. Those days go to Crowded and no app is blamed,
        // unless the app also stood out by itself on at least two other days. Then its crowded days within a week of those count as well.
        public readonly HashSet<DateTime> Crowded = new HashSet<DateTime>();
        public List<Unusual> FindUnusual()
        {
            Dictionary<string, Dictionary<DateTime, double>> usual = new Dictionary<string, Dictionary<DateTime, double>>(StringComparer.OrdinalIgnoreCase); Dictionary<DateTime, int> jumps = new Dictionary<DateTime, int>(); Crowded.Clear();
            foreach (string app in Days.Values.SelectMany(d => d.Keys).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
            {
                if (Days.Count(d => d.Value.ContainsKey(app) && !AfterGap(d.Key)) < 4) continue; Dictionary<DateTime, double> high = new Dictionary<DateTime, double>();
                foreach (KeyValuePair<DateTime, Dictionary<string, double>> d in Days) { double v; if (AfterGap(d.Key) || !d.Value.TryGetValue(app, out v) || v < 2e9) continue; double u = Usual(app, d.Key); if (v < 10 * u) continue; high[d.Key] = u; int n; jumps.TryGetValue(d.Key, out n); jumps[d.Key] = n + 1; }
                if (high.Count > 0) usual[app] = high;
            }
            foreach (KeyValuePair<DateTime, int> j in jumps) if (j.Value >= 4) Crowded.Add(j.Key); List<Unusual> o = new List<Unusual>();
            foreach (KeyValuePair<string, Dictionary<DateTime, double>> a in usual)
            {
                if (Expected.Contains(a.Key)) continue; List<DateTime> high = a.Value.Keys.Where(d => Days[d][a.Key] >= 20e9).OrderBy(d => d).ToList(), clean = high.Where(d => !Crowded.Contains(d)).ToList(); if (clean.Count == 0) continue; List<DateTime> days = clean.Count < 2 ? clean : high.Where(d => !Crowded.Contains(d) || clean.Any(c => Math.Abs((c - d).TotalDays) <= 7)).ToList();
                DateTime big = days.OrderByDescending(d => Days[d][a.Key]).First(); o.Add(new Unusual { App = a.Key, Days = days, Biggest = big, Written = days.Sum(d => Days[d][a.Key]), Usual = a.Value[big] });
            }
            return o.OrderByDescending(u => u.Written).ToList();
        }
    }
    public static class Say
    {
        public static string Size(double b) { return b >= 999.5e9 ? (b / 1e12).ToString("0.0") + " TB" : b >= 99.95e9 ? (b / 1e9).ToString("0") + " GB" : b >= 999.5e6 ? (b / 1e9).ToString("0.0") + " GB" : b >= 999.5e3 ? (b / 1e6).ToString("0") + " MB" : b >= 500 ? (b / 1e3).ToString("0") + " kB" : "0"; }
        public static string Rate(double b) { return b >= 999.5e6 ? (b / 1e9).ToString("0.0") + " GB/s" : b >= 99.95e3 ? (b / 1e6).ToString("0.0") + " MB/s" : (b / 1e3).ToString("0") + " kB/s"; }
    }
}
