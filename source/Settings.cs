// Starlit Observatory - the choices the app remembers, as name=value lines in one small text file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace Observatory
{
    public static class Settings
    {
        static SortedDictionary<string, string> all; public static string Folder;        // Folder is only set by tests
        static string FileName() { return Path.Combine(Folder ?? App.DataFolder(), "settings.txt"); }
        static void Load()
        {
            all = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try { if (File.Exists(FileName())) foreach (string l in File.ReadAllLines(FileName())) { int i = l.IndexOf('='); if (i > 0) all[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); } } catch (Exception e) { App.Log("reading the settings: " + e.Message); }
        }
        public static void Forget() { all = null; }
        public static SortedDictionary<string, string> All() { if (all == null) Load(); return new SortedDictionary<string, string>(all, StringComparer.OrdinalIgnoreCase); }
        static bool done;        // after Replace nothing is saved anymore, because the app is about to start again
        public static string Replace(IDictionary<string, string> with)        // gives back what went wrong, or null. The old settings stay beside the new ones
        {
            try { string f = FileName(), n = f + ".new"; Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllLines(n, with.Select(x => x.Key + "=" + x.Value).ToArray(), new UTF8Encoding(false)); if (File.Exists(f)) File.Replace(n, f, Path.Combine(Path.GetDirectoryName(f), "settings before restoring.txt")); else File.Move(n, f); done = true; return null; } catch (Exception e) { App.Log("restoring the settings: " + e.Message); return e.Message; }
        }
        public static string Get(string name, string otherwise) { if (all == null) Load(); string v; return all.TryGetValue(name, out v) ? v : otherwise; }
        public static int Number(string name, int otherwise, int least, int most) { int n; return int.TryParse(Get(name, ""), out n) ? Math.Max(least, Math.Min(most, n)) : otherwise; }
        public static bool Yes(string name, bool otherwise) { string v = Get(name, ""); return v.Length == 0 ? otherwise : v == "yes"; }
        public static void Set(string name, bool value) { Set(name, value ? "yes" : "no"); }
        public static void Set(string name, string value)
        {
            if (done || Get(name, null) == value) return; all[name] = value.Replace('\r', ' ').Replace('\n', ' ');
            try { string f = FileName(), n = f + ".new"; Directory.CreateDirectory(Path.GetDirectoryName(f)); File.WriteAllLines(n, all.Select(x => x.Key + "=" + x.Value).ToArray(), new UTF8Encoding(false)); if (File.Exists(f)) File.Replace(n, f, null); else File.Move(n, f); } catch (Exception e) { App.Log("saving the settings: " + e.Message); }
        }
    }

    // What Stargazer shows, in which order and how.
    public class StarOptions
    {
        public static readonly string[] Keys = { "clock", "weather", "system", "network", "servers", "drives", "top", "writes" };
        public static string NameOf(string key) { return key == "clock" ? "Clock and date" : key == "weather" ? "Weather" : key == "system" ? "Processor, memory and graphics" : key == "network" ? "Network" : key == "servers" ? "Servers" : key == "drives" ? "Drives" : key == "top" ? "Top processes" : "Write Trails"; }
        public bool Shown, Locked, Moving, Hover, Top, Through; public int Solid, Frost, Size;        // Through: clicks go to what is behind it, only while it is on top. Size: of the text and everything with it, in percent
        public static readonly int[] Sizes = { 85, 100, 115, 130, 150 }; public static readonly string[] SizeNames = { "Small", "Normal", "Large", "Larger", "Largest" }; public bool Ghost { get { return Top && Through; } }
        public List<string> Order; public HashSet<string> On, Folded;
        public StarOptions()
        {
            Shown = Settings.Yes("stargazer", false); Locked = Settings.Yes("stargazer.locked", false); Moving = Settings.Yes("stargazer.animated-wallpaper", false); Hover = Settings.Yes("stargazer.hover", false); Solid = Settings.Number("stargazer.opacity", 100, 0, 100); Frost = Settings.Number("stargazer.glass", 55, 0, 100); Top = Settings.Yes("stargazer.top", false); Through = Settings.Yes("stargazer.through", false); Size = Settings.Number("stargazer.size", 100, 85, 150);
            Order = Settings.Get("stargazer.order", "").Split(',').Where(k => Keys.Contains(k)).Distinct().ToList(); foreach (string k in Keys) if (!Order.Contains(k)) Order.Add(k);          // sections added in a later version go last
            On = new HashSet<string>(Keys.Where(k => Settings.Yes("stargazer.show." + k, k != "weather" && k != "servers"))); Folded = new HashSet<string>(Settings.Get("stargazer.folded", "").Split(',').Where(CanFold));
        }
        public void Save()
        {
            Settings.Set("stargazer", Shown); Settings.Set("stargazer.locked", Locked); Settings.Set("stargazer.animated-wallpaper", Moving); Settings.Set("stargazer.hover", Hover); Settings.Set("stargazer.top", Top); Settings.Set("stargazer.through", Through); Settings.Set("stargazer.size", Size.ToString()); Settings.Set("stargazer.opacity", Solid.ToString()); Settings.Set("stargazer.glass", Frost.ToString()); Settings.Set("stargazer.order", string.Join(",", Order.ToArray())); Settings.Set("stargazer.folded", string.Join(",", Keys.Where(Folded.Contains).ToArray())); foreach (string k in Keys) Settings.Set("stargazer.show." + k, On.Contains(k));
        }
        public static bool CanFold(string key) { return key != "clock" && Keys.Contains(key); }        // the clock has no heading to click
        public bool Open(string key) { return On.Contains(key) && !Folded.Contains(key); }
        public bool Move(string key, int to) { int i = Order.IndexOf(key); to = Math.Max(0, Math.Min(Order.Count - 1, to)); if (i < 0 || i == to) return false; Order.RemoveAt(i); Order.Insert(to, key); return true; }
    }
}
