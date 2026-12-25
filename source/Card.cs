// Starlit Observatory - what each app keeps on the graphics card, now and over time.
using System;
using System.Collections.Generic;
using System.Linq;

namespace Observatory
{
    public class CardUse { public double Real, Listed; }        // Real: on the card now. Listed: what Task Manager's per-app column shows, which can be far too high

    public class CardApp
    {
        public string App; public DateTime Seen, Since; public double First = double.NaN, Now, Highest, Listed; public readonly List<double> Past = new List<double>(); public int Missed, Front; public bool Told, Dismissed;        // Front: how often it was the app in front
       
        public double Change { get { return Now - First; } }
        // Slow growth, not a jump: an app that opens something big takes most of it at once, a leak does not.
        public bool Climbing
        {
            get
            {
                int warm = CardLog.PerMinute * 2, n = Past.Count - warm; if (n < CardLog.PerMinute * 30) return false; double early = 0, late = double.MaxValue, step = 0; int five = CardLog.PerMinute * 5;
                for (int i = warm; i < warm + five; i++) early = Math.Max(early, Past[i]); for (int i = Past.Count - five; i < Past.Count; i++) late = Math.Min(late, Past[i]); for (int i = warm + CardLog.PerMinute; i < Past.Count; i++) step = Math.Max(step, Past[i] - Past[i - CardLog.PerMinute]);
                double grown = late - early; return grown >= 500 * 1048576.0 && late >= 2 * early && step <= grown / 2;
            }
        }
    }

    public class CardLog
    {
        public const int PerMinute = 6, Most = 12 * 60 * PerMinute; public readonly Dictionary<string, CardApp> Apps = new Dictionary<string, CardApp>(StringComparer.OrdinalIgnoreCase); public readonly List<double> Total = new List<double>(); DateTime kept = DateTime.MinValue; public bool Kept;
        // Called with every reading; keeps one in ten seconds.
        public void Take(Dictionary<string, CardUse> now, double total, DateTime at, Func<string> front)
        {
            string ahead = null; bool keep = Kept = (at - kept).TotalSeconds >= 60.0 / PerMinute - 1 || at < kept; if (keep) { kept = at; Add(Total, total); ahead = front == null ? "" : front(); }
            foreach (KeyValuePair<string, CardUse> u in now) { CardApp a; if (!Apps.TryGetValue(u.Key, out a)) { if (u.Value.Real < 1048576) continue; Apps[u.Key] = a = new CardApp { App = u.Key, Seen = at }; } a.Now = u.Value.Real; a.Listed = u.Value.Listed; a.Highest = Math.Max(a.Highest, a.Now); if (double.IsNaN(a.First) && (at - a.Seen).TotalMinutes >= 2) { a.First = a.Now; a.Since = at; } }
            foreach (CardApp a in Apps.Values.ToList()) { bool here = now.ContainsKey(a.App); if (!here) a.Now = a.Listed = 0; if (!keep) continue; Add(a.Past, a.Now); if (a.App.Equals(ahead, StringComparison.OrdinalIgnoreCase)) a.Front++; a.Missed = here ? 0 : a.Missed + 1; if (a.Missed >= PerMinute) Apps.Remove(a.App); }        // gone for a minute: closed, and it starts over if it comes back
        }
        static void Add(List<double> l, double v) { l.Add(v); if (l.Count > Most) l.RemoveAt(0); }
    }
}
