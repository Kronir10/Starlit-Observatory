// Starlit Observatory - what the app points out by itself: apps that write far more than usual, graphics memory that keeps growing, drives in trouble.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;

namespace Observatory
{
    public static class Judge        // the rules, without a window, so they can be tested
    {
        // Downloading, updating, copying and unpacking are things you asked for.
        static readonly HashSet<string> Asked = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { "explorer.exe", "robocopy.exe", "xcopy.exe", "TeraCopy.exe", "7zFM.exe", "7zG.exe", "WinRAR.exe" };
        public static bool Left(string app) { return app == "Windows" || app.StartsWith("Windows: ") || app == Tally.Unknown || Past.Expected.Contains(app) || Asked.Contains(app); }
        public static double Usual(Past p, string app) { DateTime now = DateTime.Today; if (p.Days.Count < 4) return double.NaN; return app == "svchost.exe" ? p.Days.Values.SelectMany(d => d.Keys).Where(k => k.StartsWith("svchost.exe")).Distinct(StringComparer.OrdinalIgnoreCase).Sum(k => p.Usual(k, now)) : p.Usual(app, now); }
        // At least the chosen amount today, and ten times that app's usual day.
        public static List<Unusual> Today(IEnumerable<KeyValuePair<string, double>> written, double least, Func<string, double> usual)
        {
            List<Unusual> o = new List<Unusual>(); foreach (KeyValuePair<string, double> w in written) { if (w.Value < least || Left(w.Key)) continue; double u = usual(w.Key); if (!(w.Value < 10 * u)) o.Add(new Unusual { App = w.Key, Today = true, Days = new List<DateTime> { DateTime.Today }, Biggest = DateTime.Today, Written = w.Value, Usual = u }); } return o.OrderByDescending(u => u.Written).ToList();
        }
        // A dismissed warning comes back only for days after the last one it was about.
        public static List<Unusual> Open(List<Unusual> all, Dictionary<string, DateTime> dismissed, Func<DateTime, string, double> of)
        {
            List<Unusual> o = new List<Unusual>(); foreach (Unusual u in all) { DateTime to; if (!dismissed.TryGetValue(u.App, out to)) { o.Add(u); continue; } List<DateTime> days = u.Days.Where(d => d > to).ToList(); if (days.Count > 0) o.Add(new Unusual { App = u.App, Today = u.Today, Days = days, Biggest = days.OrderByDescending(d => of(d, u.App)).First(), Written = u.Today ? u.Written : days.Sum(d => of(d, u.App)), Usual = u.Usual }); } return o;
        }
        public static Dictionary<string, DateTime> Read(string s) { Dictionary<string, DateTime> o = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase); foreach (string x in s.Split('|')) { int i = x.LastIndexOf('*'); DateTime d; if (i > 0 && DateTime.TryParseExact(x.Substring(i + 1), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d > DateTime.Today.AddDays(-70)) o[x.Substring(0, i)] = d; } return o; }        // * and | can't be part of a file name
        public static string Write(Dictionary<string, DateTime> d) { return string.Join("|", d.Select(x => x.Key + "*" + x.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray()); }
    }

    public partial class Hub
    {
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int process);
        List<Unusual> past0 = new List<Unusual>(), odd = new List<Unusual>(); int oddAt; Dictionary<string, DateTime> dismissed, told; readonly Dictionary<string, double> usualNow = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); bool tellWrites = Settings.Yes("alert.writes", true), tellCard = Settings.Yes("alert.vram", true); int tellFrom = Settings.Number("alert.from", 20, 1, 100000);

        void AlertsSetUp()
        {
            dismissed = Judge.Read(Settings.Get("alert.dismissed", "")); told = Judge.Read(Settings.Get("alert.told", ""));
            Action<string, bool, Action<bool>> check = delegate(string n, bool now, Action<bool> set) { CheckBox c = Get<CheckBox>(n); c.IsChecked = now; RoutedEventHandler h = delegate { set(c.IsChecked == true); }; c.Checked += h; c.Unchecked += h; };
            check("TellWrites", tellWrites, v => { tellWrites = v; Settings.Set("alert.writes", v); Get<StackPanel>("TellFrom").IsEnabled = v; if (v) Warnings(); }); check("TellCard", tellCard, v => { tellCard = v; Settings.Set("alert.vram", v); }); Get<StackPanel>("TellFrom").IsEnabled = tellWrites;
            foreach (int by in new int[] { 10, 20, 50, 100 }) { int mine = by; RadioButton b = new RadioButton { Content = by + " GB", GroupName = "TellFrom", IsChecked = by == tellFrom }; b.SetResourceReference(FrameworkElement.StyleProperty, "Segment"); b.Checked += delegate { tellFrom = mine; Settings.Set("alert.from", mine.ToString()); Warnings(); }; Get<StackPanel>("TellFrom").Children.Add(b); }
            Get<Button>("AlertDismiss").Click += delegate { if (odd.Count == 0) return; Unusual u = odd[oddAt]; dismissed[u.App] = u.Days.Max(); Settings.Set("alert.dismissed", Judge.Write(dismissed)); Warnings(); };
            Get<Button>("AlertsBack").Click += delegate { dismissed.Clear(); Settings.Set("alert.dismissed", ""); Warnings(); };
            Get<Button>("CardDismiss").Click += delegate { foreach (CardApp a in cards.Apps.Values) if (a.Climbing) a.Dismissed = true; CardPage(); };
        }
        void Warnings()        // today's from our own count, the days before from Windows' records
        {
            List<Unusual> now = new List<Unusual>(); if (historyRead && log.Today.Count > 0) { Dictionary<string, double> today = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); Count(today, log.Today.Values); now = Judge.Today(today, tellFrom * 1e9, delegate(string a) { double u; if (!usualNow.TryGetValue(a, out u)) usualNow[a] = u = Judge.Usual(history, a); return u; }); }
            string shown = odd.Count > 0 && oddAt < odd.Count ? odd[oddAt].App : null; odd = Judge.Open(now.Concat(past0.Where(u => !(u.Days.Count == 1 && u.Days[0] == DateTime.Today && now.Any(n => n.App.Equals(u.App, StringComparison.OrdinalIgnoreCase))))).ToList(), dismissed, (d, a) => history.Of(d, a)); oddAt = Math.Max(0, odd.FindIndex(u => u.App == shown)); Alert();
            if (!tellWrites) return; foreach (Unusual u in odd.Where(u => u.Today)) { DateTime when; if (told.TryGetValue(u.App, out when) && when == DateTime.Today) continue; told[u.App] = DateTime.Today; Settings.Set("alert.told", Judge.Write(told)); string who = u.App; tray.Tell(who + " is writing a lot", Said(u), delegate { Get<TextBox>("FindWrites").Clear(); app = who; appDrive = ""; day = null; Get<RadioButton>("GoWrites").IsChecked = true; Writes(); Open(); }); return; }        // one at a time; the next one follows two seconds later
        }
        static string Said(Unusual u) { return "It has written " + Say.Size(u.Written) + " today. " + Normally(u); }
        static string Normally(Unusual u) { return double.IsNaN(u.Usual) ? "There is no history yet to compare it with." : u.Usual >= 500 ? "Its usual day is about " + Say.Size(u.Usual) + "." : "It normally writes next to nothing."; }
        void Alert()
        {
            Get<Border>("Alert").Visibility = Show(odd.Count > 0); Get<Button>("AlertsBack").Visibility = Show(dismissed.Count > 0); if (odd.Count == 0) return; Unusual u = odd[oddAt];
            Text("AlertTitle").Text = u.App + (u.Today ? " has written " + Say.Size(u.Written) + " today" : " wrote " + Say.Size(u.Written) + (u.Days.Count == 1 ? " on " + u.Biggest.ToString("MMMM d") : " on " + u.Days.Count + " days, " + u.Days[0].ToString("MMM d") + " to " + u.Days[u.Days.Count - 1].ToString("MMM d")));
            Text("AlertText").Text = Normally(u) + (u.Today ? "" : " These are Windows' own figures.") + (odd.Count > 1 ? " App " + (oddAt + 1) + " of " + odd.Count + "." : ""); Get<Button>("AlertNext").Visibility = Show(odd.Count > 1); Get<Button>("AlertShow").Content = u.Today ? "Show its files" : u.Days.Count == 1 ? "Show that day" : "Show the biggest day";
        }

        // ---- graphics memory that keeps growing. An app you mostly have in front of you is one you are using, such as a game, so it only gets the note on the VRAM page.
        static string Front() { try { int id; GetWindowThreadProcessId(GetForegroundWindow(), out id); using (Process p = Process.GetProcessById(id)) return p.ProcessName; } catch { return ""; } }
        void CardWatch()
        {
            if (!cards.Kept || !tellCard) return; foreach (CardApp a in cards.Apps.Values) { if (a.Told || a.Dismissed || a.Front * 2 > a.Past.Count || !a.Climbing) continue; a.Told = true; string who = a.App; tray.Tell(who + " keeps taking graphics memory", "It had " + Mb(a.First) + " at " + a.Since.ToString("t") + " and has " + Mb(a.Now) + " now.", delegate { Get<TextBox>("FindCard").Clear(); cardApp = who; Get<RadioButton>("GoCard").IsChecked = true; CardPage(); Open(); }); return; }
        }
    }
}
