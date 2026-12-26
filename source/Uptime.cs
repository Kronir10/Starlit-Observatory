// Starlit Observatory - how much of the time your servers were up. Only time in which the app really asked them is counted,
// so not while the PC was asleep, off or without a network, or while the app was closed.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace Observatory
{
    public class Uptime
    {
        class Past { public readonly SortedDictionary<DateTime, double[]> Days = new SortedDictionary<DateTime, double[]>(); public DateTime Went, Back, Last; public double Waiting; }        // Days: seconds watched and seconds down. Went: when it last went down, Back: when it returned, both local; MinValue when not known
        const double Longest = 75; const int Keep = 35; readonly Dictionary<string, Past> all = new Dictionary<string, Past>(); readonly string file; bool changed; DateTime saved = DateTime.UtcNow;        // Longest: more seconds than this between two answers is a gap, not watching

        public Uptime(string file)
        {
            this.file = file; try { if (file != null && File.Exists(file)) Read(File.ReadAllLines(file)); } catch (Exception e) { App.Log("reading the history of the servers: " + e.Message); }
        }
        // The same address and ports are the same server, whatever its name. The file holds a fingerprint of them, not the address.
        public static string Key(Server s) { using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s.Address.ToLowerInvariant() + " " + string.Join(" ", s.Doors.Select(d => d.Number).OrderBy(n => n).Select(n => n.ToString(CultureInfo.InvariantCulture)).ToArray())))).Replace("-", "").Substring(0, 16); }
        Past Of(string key) { Past p; if (!all.TryGetValue(key, out p)) all[key] = p = new Past(); return p; }

        // One round of answers. One missed answer can still turn out either way, so that time waits for the next round.
        public void Took(string key, bool down, bool doubtful, DateTime utc)
        {
            Past p = Of(key); double gap = p.Last == DateTime.MinValue ? 0 : (utc - p.Last).TotalSeconds; p.Last = utc; if (gap <= 0 || gap > Longest) { gap = 0; p.Waiting = 0; } if (doubtful && !down) { p.Waiting += gap; return; } gap += p.Waiting; p.Waiting = 0; if (gap <= 0) return;
            DateTime day = utc.ToLocalTime().Date; double[] d; if (!p.Days.TryGetValue(day, out d)) p.Days[day] = d = new double[2]; d[0] += gap; if (down) d[1] += gap; changed = true;
        }
        public void Skip(string key) { Past p; if (all.TryGetValue(key, out p)) { p.Last = DateTime.MinValue; p.Waiting = 0; } }        // not watching right now
        public void Went(string key, DateTime when) { Past p = Of(key); p.Went = when; p.Back = DateTime.MinValue; changed = true; }
        public void Back(string key, DateTime when) { Past p = Of(key); if (p.Went == DateTime.MinValue) return; p.Back = when; changed = true; }

        // Such as "Up 99.8% this week. Last went down Tuesday at 3:12 PM, for 4 minutes."
        public string Say(string key, bool down, DateTime now)
        {
            Past p; if (!all.TryGetValue(key, out p)) return ""; double watched = 0, gone = 0; foreach (KeyValuePair<DateTime, double[]> d in p.Days) if (d.Key > now.Date.AddDays(-7) && d.Key <= now.Date) { watched += d.Value[0]; gone += d.Value[1]; }
            string s = watched < 3600 ? "" : "Up " + Percent(watched, gone) + " this week"; if (p.Went == DateTime.MinValue || (now - p.Went).TotalDays > Keep) return s; if (s.Length > 0) s += ". ";
            if (down && p.Back == DateTime.MinValue) return s + "Down since " + When(p.Went, now); return s + "Last went down " + When(p.Went, now) + (p.Back > p.Went ? ", for " + Hub.For(p.Back - p.Went) : "");
        }
        public static string Percent(double watched, double gone) { if (gone <= 0) return "100%"; double up = Math.Floor((1 - gone / watched) * 1000) / 10; return Math.Max(0, Math.Min(99.9, up)).ToString("0.0") + "%"; }        // never "100%" when it was down for a moment
        static string When(DateTime t, DateTime now) { double days = (now.Date - t.Date).TotalDays; return (days < 1 ? "today" : days < 2 ? "yesterday" : days < 7 ? t.ToString("dddd") : t.ToString("M", CultureInfo.CurrentCulture)) + " at " + t.ToString("t"); }

        // ---- keeping it
        const string DayForm = "yyyy-MM-dd", TimeForm = "yyyy-MM-dd HH:mm:ss";
        public string[] Lines(DateTime today)
        {
            List<string> o = new List<string>(); CultureInfo c = CultureInfo.InvariantCulture; foreach (KeyValuePair<string, Past> x in all)
            {
                foreach (KeyValuePair<DateTime, double[]> d in x.Value.Days) if (d.Key > today.AddDays(-Keep)) o.Add("D\t" + x.Key + "\t" + d.Key.ToString(DayForm, c) + "\t" + d.Value[0].ToString("0", c) + "\t" + d.Value[1].ToString("0.#", c));
                if (x.Value.Went > today.AddDays(-Keep)) o.Add("L\t" + x.Key + "\t" + x.Value.Went.ToString(TimeForm, c) + "\t" + (x.Value.Back == DateTime.MinValue ? "" : x.Value.Back.ToString(TimeForm, c)));
            }
            return o.ToArray();
        }
        public void Read(string[] lines)
        {
            CultureInfo c = CultureInfo.InvariantCulture; foreach (string l in lines)
            {
                string[] p = l.Split('\t'); DateTime t, b; double w, g; if (p.Length == 5 && p[0] == "D" && DateTime.TryParseExact(p[2], DayForm, c, DateTimeStyles.None, out t) && double.TryParse(p[3], NumberStyles.Float, c, out w) && double.TryParse(p[4], NumberStyles.Float, c, out g) && w > 0) Of(p[1]).Days[t] = new double[] { w, Math.Max(0, Math.Min(w, g)) };
                else if (p.Length == 4 && p[0] == "L" && DateTime.TryParseExact(p[2], TimeForm, c, DateTimeStyles.None, out t)) { Past x = Of(p[1]); x.Went = t; x.Back = DateTime.TryParseExact(p[3], TimeForm, c, DateTimeStyles.None, out b) ? b : DateTime.MinValue; }
            }
        }
        public void Save(bool now)        // every ten minutes, and when the app closes
        {
            if (file == null || !changed || !now && DateTime.UtcNow - saved < TimeSpan.FromMinutes(10)) return; saved = DateTime.UtcNow; changed = false;
            try { string n = file + ".new"; Directory.CreateDirectory(Path.GetDirectoryName(file)); File.WriteAllLines(n, Lines(DateTime.Today)); if (File.Exists(file)) File.Replace(n, file, null); else File.Move(n, file); } catch (Exception e) { App.Log("saving the history of the servers: " + e.Message); }
        }
    }
}
