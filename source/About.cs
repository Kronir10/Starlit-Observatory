// Starlit Observatory - the About page, the look for a newer version, and the file with the history for a spreadsheet.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;

namespace Observatory
{
    public static class Release
    {
        public const string Page = "https://github.com/Kronir10/Starlit-Observatory", Asked = "https://api.github.com/repos/Kronir10/Starlit-Observatory/releases/latest";
        public static Version Mine { get { return Short(Assembly.GetExecutingAssembly().GetName().Version); } }
        static Version Short(Version v) { return v.Build > 0 ? new Version(v.Major, v.Minor, v.Build) : new Version(v.Major, v.Minor); }
        public static Version Read(string json)        // the version in GitHub's answer; null when it has none
        {
            Match m = Regex.Match(json ?? "", "\"tag_name\"\\s*:\\s*\"[vV]?([0-9]+(?:\\.[0-9]+){1,3})\""); Version v; return m.Success && Version.TryParse(m.Groups[1].Value, out v) ? Short(v) : null;
        }
        public static Version Newest()        // null when nothing has been published yet
        {
            try { return Read(Weather.Fetch(Asked)); } catch (WebException e) { HttpWebResponse r = e.Response as HttpWebResponse; if (r != null && r.StatusCode == HttpStatusCode.NotFound) return null; throw; }
        }
    }

    public static class Sheet
    {
        static string Cell(string s, string mark) { if (s.Length > 0 && "=+-@".IndexOf(s[0]) >= 0) s = "'" + s; return s.Contains(mark) || s.Contains("\"") ? "\"" + s.Replace("\"", "\"\"") + "\"" : s; }        // so that a name can't act as a formula
        // One row per day and app from Windows' records, and one per day, app and drive from our own count. The two overlap, so they are told apart by the last column.
        public static string Build(Past history, SortedDictionary<DateTime, Dictionary<string, Total>> own, CultureInfo here)
        {
            string mark = here.TextInfo.ListSeparator; StringBuilder b = new StringBuilder(); Action<string[]> add = delegate(string[] c) { b.Append(string.Join(mark, c.Select(x => Cell(x, mark)).ToArray())).Append("\r\n"); }; Func<double, string> n = v => Math.Round(v).ToString("0", here), g = v => (v / 1e9).ToString("0.###", here);
            add(new string[] { "Date", "App", "Drive", "Asked to write (bytes)", "Reached the drive (bytes)", "Asked to write (GB)", "Reached the drive (GB)", "Source" });
            foreach (DateTime d in history.Days.Keys.Concat(own.Keys).Distinct().OrderBy(d => d))
            {
                string day = d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); Dictionary<string, double> w; Dictionary<string, Total> o;
                if (history.Days.TryGetValue(d, out w)) foreach (KeyValuePair<string, double> x in w.OrderByDescending(x => x.Value)) add(new string[] { day, x.Key, "", n(x.Value), "", g(x.Value), "", "Windows" });
                if (own.TryGetValue(d, out o)) foreach (Total t in o.Values.OrderByDescending(t => t.OnDisk)) add(new string[] { day, t.App, t.Drive, n(t.Asked), n(t.OnDisk), g(t.Asked), g(t.OnDisk), "Starlit Observatory" });
            }
            return b.ToString();
        }
    }

    public partial class Hub
    {
        Version newest; string newestProblem; bool askingNewest, askedNewest, wantNewest = Settings.Yes("update.check", true); DateTime newestNext = DateTime.UtcNow.AddMinutes(1);
        static void Go(string to) { try { Process.Start(new ProcessStartInfo(to) { UseShellExecute = true }).Dispose(); } catch (NullReferenceException) { } catch (Exception e) { App.Log("opening " + to + ": " + e.Message); } }
        void AboutSetUp()
        {
            Text("AboutVersion").Text = "Version " + Release.Mine; Action<string, string> link = delegate(string n, string to) { Get<Button>(n).Click += delegate { Go(to); }; }; link("LinkHome", "https://theultraplace.com/"); link("LinkDiscord", "https://discord.gg/UltraPlace"); link("LinkGive", "https://ko-fi.com/kronir"); link("LinkCode", Release.Page); link("UpdateGet", Release.Page + "/releases/latest");
            Get<Button>("OpenLog").Click += delegate { string f = Path.Combine(App.DataFolder(), "log.txt"); if (!File.Exists(f)) App.Log("the log was opened"); try { using (Process.Start("explorer.exe", "/select,\"" + f + "\"")) { } } catch (Exception e) { App.Log("opening the log: " + e.Message); } };
            CheckBox c = Get<CheckBox>("UpdateDaily"); c.IsChecked = wantNewest; RoutedEventHandler h = delegate { wantNewest = c.IsChecked == true; Settings.Set("update.check", wantNewest); }; c.Checked += h; c.Unchecked += h; Get<Button>("UpdateNow").Click += delegate { AskNewest(true); }; Get<Button>("Export").Click += delegate { Export(); }; AboutPage();
        }
        void AboutPage()
        {
            bool there = newest != null && newest > Release.Mine; Get<Button>("UpdateGet").Visibility = Show(there); Get<Button>("UpdateNow").IsEnabled = !askingNewest;
            Text("UpdateText").Text = askingNewest ? "Asking GitHub…" : there ? "Version " + newest + " is available." : newestProblem != null ? newestProblem : askedNewest ? newest == null ? "Nothing has been published yet." : "You have the newest version." : "Not checked yet.";
        }
        void UpdateTime()        // once a day at most, also across restarts
        {
            if (!wantNewest || askingNewest || DateTime.UtcNow < newestNext) return; newestNext = DateTime.UtcNow.AddHours(1); string today = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); if (Settings.Get("update.asked", "") != today) AskNewest(false);
        }
        void AskNewest(bool byHand)
        {
            if (askingNewest) return; askingNewest = true; AboutPage();
            ThreadPool.QueueUserWorkItem(delegate
            {
                Version v = null; string wrong = null; try { v = Release.Newest(); } catch (Exception e) { wrong = e.Message; }
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    askingNewest = false; askedNewest = wrong == null; newestProblem = wrong == null ? null : "GitHub could not be reached. Try again later."; if (wrong != null) App.Log("looking for a newer version: " + wrong); else { newest = v; Settings.Set("update.asked", DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)); } AboutPage();
                    if (!byHand && v != null && v > Release.Mine && Settings.Get("update.told", "") != v.ToString()) { Settings.Set("update.told", v.ToString()); tray.Tell("Version " + v + " is available", "Click here to see what's new.", delegate { Go(Release.Page + "/releases/latest"); }); }
                }));
            });
        }
        void Export()
        {
            Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog { FileName = "Write Trails " + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".csv", DefaultExt = ".csv", Filter = "Spreadsheet (CSV)|*.csv", OverwritePrompt = true }; if (d.ShowDialog(Window) != true) return;
            try
            {
                SortedDictionary<DateTime, Dictionary<string, Total>> own = new SortedDictionary<DateTime, Dictionary<string, Total>>(); foreach (string f in new string[] { Path.Combine(App.DataFolder(), "Days"), Background.Days }) foreach (KeyValuePair<DateTime, KeyValuePair<double, Dictionary<string, Total>>> x in DayLog.ReadAll(f)) { if (x.Key >= DateTime.Today) continue; Dictionary<string, Total> had; own[x.Key] = own.TryGetValue(x.Key, out had) ? DayLog.Together(had, x.Value.Value) : x.Value.Value; }
                if (log.Today.Count > 0) own[DateTime.Today] = log.Today; File.WriteAllText(d.FileName, Sheet.Build(history, own, CultureInfo.CurrentCulture), new UTF8Encoding(true)); Text("ExportNote").Text = "Saved as " + Path.GetFileName(d.FileName);
            }
            catch (Exception e) { App.Log("exporting: " + e.Message); Text("ExportNote").Text = "That didn't work: " + e.Message; } Text("ExportNote").Visibility = Visibility.Visible;
        }
    }
}
