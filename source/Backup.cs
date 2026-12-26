// Starlit Observatory - the settings in one file, to keep or to take to another PC. Saved passwords are never in it: Windows encrypts them for one account on one PC.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Observatory
{
    public static class Backup
    {
        const string First = "Starlit Observatory settings"; static readonly string[] Stay = { "drive.told", "update.asked", "update.told", "tray.told", "restored" };        // what this PC was told already is no setting

        static bool Asks(Launch l) { return l.Arguments.IndexOf("{password}", StringComparison.OrdinalIgnoreCase) >= 0; }
        public static string[] Build(IDictionary<string, string> all)
        {
            List<string> o = new List<string> { First }; foreach (KeyValuePair<string, string> x in all) { if (Stay.Contains(x.Key, StringComparer.OrdinalIgnoreCase)) continue; string v = x.Value; if (x.Key.Equals("servers", StringComparison.OrdinalIgnoreCase)) { List<Server> s = Servers.Read(v); foreach (Launch l in s.SelectMany(y => y.Launches)) l.Secret = ""; v = Servers.Write(s); } o.Add(x.Key + "=" + v); } return o.ToArray();
        }
        // Gives back the settings to use from now on, or null when the file is something else. Passwords this PC already has for the same button are kept. missing: how many have to be typed again.
        public static SortedDictionary<string, string> Read(string[] lines, IDictionary<string, string> now, out int missing)
        {
            missing = 0; if (lines.Length == 0 || lines[0].Trim() != First) return null; SortedDictionary<string, string> o = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase); foreach (string l in lines.Skip(1)) { int i = l.IndexOf('='); if (i > 0 && !Stay.Contains(l.Substring(0, i).Trim(), StringComparer.OrdinalIgnoreCase)) o[l.Substring(0, i).Trim()] = l.Substring(i + 1).Trim(); }
            foreach (string k in Stay) { string v; if (now.TryGetValue(k, out v)) o[k] = v; } string mine, had; if (!o.TryGetValue("servers", out mine)) return o; List<Server> want = Servers.Read(mine), have = now.TryGetValue("servers", out had) ? Servers.Read(had) : new List<Server>();
            foreach (Server s in want) foreach (Launch l in s.Launches) { l.Secret = ""; if (!Asks(l)) continue; Launch same = have.Where(h => h.Address.Equals(s.Address, StringComparison.OrdinalIgnoreCase)).SelectMany(h => h.Launches).FirstOrDefault(h => h.Secret.Length > 0 && h.Name == l.Name && h.Program.Equals(l.Program, StringComparison.OrdinalIgnoreCase) && h.Arguments == l.Arguments); if (same != null) l.Secret = same.Secret; else missing++; }
            o["servers"] = Servers.Write(want); return o;
        }
    }

    public partial class Hub
    {
        SortedDictionary<string, string> restoring; int restoreMissing;
        void BackupSetUp()
        {
            Get<Button>("SaveSettings").Click += delegate
            {
                Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog { FileName = "Starlit Observatory settings " + DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".txt", DefaultExt = ".txt", Filter = "Settings|*.txt", OverwritePrompt = true }; if (d.ShowDialog(Window) != true) return; Restore(null);
                try { KeepPlace(); star.Save(); File.WriteAllLines(d.FileName, Backup.Build(Settings.All()), new UTF8Encoding(false)); Text("SettingsNote").Text = "Saved as " + Path.GetFileName(d.FileName) + ". Keep it to yourself: it holds your servers and buttons, but no saved passwords."; } catch (Exception e) { App.Log("saving a copy of the settings: " + e.Message); Text("SettingsNote").Text = "That didn't work: " + e.Message; }
            };
            Get<Button>("LoadSettings").Click += delegate
            {
                Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog { Filter = "Settings|*.txt|All files|*.*", CheckFileExists = true }; if (d.ShowDialog(Window) != true) return; Restore(null);
                try { if (new FileInfo(d.FileName).Length > 1000000) { Text("SettingsNote").Text = "This isn't a settings file of Starlit Observatory."; return; } Restore(Backup.Read(File.ReadAllLines(d.FileName), Settings.All(), out restoreMissing)); if (restoring == null) Text("SettingsNote").Text = "This isn't a settings file of Starlit Observatory."; }
                catch (Exception e) { App.Log("reading a copy of the settings: " + e.Message); Text("SettingsNote").Text = "That didn't work: " + e.Message; }
            };
            Get<Button>("LoadNo").Click += delegate { Restore(null); }; Get<Button>("LoadYes").Click += delegate { Restart(); }; Restore(null); string note = Settings.Get("restored", ""); if (note.Length > 0) { Settings.Set("restored", ""); tray.Tell("Your settings are back", note == "0" ? "Everything is as it was in the file." : (note == "1" ? "One password has" : note + " passwords have") + " to be typed again. Edit the server on the Stargazer page.", delegate { OpenAt(note == "0" ? "" : "servers"); }); }
        }
        void Restore(SortedDictionary<string, string> found)
        {
            restoring = found; Get<StackPanel>("LoadSure").Visibility = Show(found != null);
            Text("SettingsNote").Text = found == null ? "Saved passwords can't move to another PC, so they are left out and have to be typed again there." : "This replaces all your settings here, and the app starts again." + (session != null && !back ? " Tracking stops, so start it again afterwards." : "") + (restoreMissing == 0 ? "" : restoreMissing == 1 ? " One password has to be typed again." : " " + restoreMissing + " passwords have to be typed again.");
        }
        void Restart()
        {
            if (restoring == null) return; SortedDictionary<string, string> to = restoring; to["restored"] = restoreMissing.ToString(CultureInfo.InvariantCulture); string wrong = Settings.Replace(to); if (wrong != null) { Restore(null); Text("SettingsNote").Text = "That didn't work: " + wrong; return; }
            try { using (Process.Start(new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--again " + Process.GetCurrentProcess().Id) { UseShellExecute = false })) { } } catch (Exception e) { App.Log("starting again: " + e.Message); } Quit();
        }
    }
}
