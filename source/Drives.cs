// Starlit Observatory - the Drives page.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Observatory
{
    public partial class Hub
    {
        List<Drive> drives; bool drivesBusy; DateTime drivesAsked; string drivesDrawn;
        void DrivesPage()        // the drives that answer everybody are asked again every ten seconds, but only while this page is open
        {
            if (!drivesBusy && DateTime.UtcNow - drivesAsked > TimeSpan.FromSeconds(10))
            {
                drivesBusy = true; drivesAsked = DateTime.UtcNow;
                ThreadPool.QueueUserWorkItem(delegate { List<Drive> d = null; string wrong = null; try { d = HealthNow(); } catch (Exception e) { wrong = e.Message; } Window.Dispatcher.BeginInvoke(new Action(delegate { drivesBusy = false; if (wrong != null) App.Log("drives: " + wrong); drives = d == null ? drives ?? new List<Drive>() : Health.Merge(drives, d); DrawDrives(); })); });
            }
            DrawDrives();
        }
#if DEMO
        static List<Drive> HealthNow() { return DemoDrives().Select(d => new Drive { Name = d.Name, Letters = d.Letters, Kind = d.Kind, Size = d.Size, Note = d.Kind == "USB drive" ? d.Note : "ADMIN" }).ToList(); }
        public static List<Drive> DemoDrives() { return new List<Drive> { new Drive { Name = "Samsung SSD 990 PRO 2TB", Letters = "C: D:", Kind = "NVMe SSD", Size = 2000398934016, Wear = 3, Written = 48.1e12, Hours = 8123, Heat = 41, Spare = 100, Answered = true }, new Drive { Name = "CT1000MX500SSD1", Letters = "E:", Kind = "SSD", Size = 1000204886016, Wear = 87, Written = 311e12, Hours = 31044, Heat = 34, Answered = true }, new Drive { Name = "ST4000DM004-2CV104", Letters = "F:", Kind = "Hard drive", Size = 4000787030016, Hours = 26310, Heat = 38, Trouble = "8 damaged spots have been replaced", Answered = true }, new Drive { Name = "SanDisk Extreme", Letters = "G:", Kind = "USB drive", Size = 500107862016, Note = "USB drives don't pass their health record on." } }; }
#else
        static List<Drive> HealthNow() { return Health.All(); }
#endif
        void TookDrives(List<string> lines)
        {
            List<Drive> d = lines.Select(Drive.Read).Where(x => x != null).ToList(); if (d.Count == 0) return; drives = Health.Merge(drives, d); if (Get<StackPanel>("PageDrives").IsVisible) DrawDrives();
            foreach (Drive x in d.Where(x => x.Trouble.Length > 0)) { string key = x.Name + ": " + x.Trouble, had = Settings.Get("drive.told", ""); if (had.Split('|').Contains(key)) continue; Settings.Set("drive.told", had.Length == 0 ? key : had + "|" + key); tray.Tell("A drive needs attention", (x.Letters.Length > 0 ? x.Letters + " " : "") + x.Name + ". " + x.Trouble + ".", delegate { Get<RadioButton>("GoDrives").IsChecked = true; Open(); }); }
        }
        static TextBlock Words(string s, string style, string color) { TextBlock t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap }; if (style != null) t.SetResourceReference(FrameworkElement.StyleProperty, style); if (color != null) t.SetResourceReference(TextBlock.ForegroundProperty, color); return t; }
        static string Big(double b) { return b >= 1e15 ? (b / 1e15).ToString("0.0") + " PB" : b >= 1e12 ? (b / 1e12).ToString("0.0") + " TB" : (b / 1e9).ToString("0") + " GB"; }
        void DrawDrives()
        {
            string now0 = (session == null) + "|" + switching + "|" + back + "|" + (drives == null ? "" : string.Join("\n", drives.Select(d => d.Line()).ToArray())); if (now0 == drivesDrawn) return; drivesDrawn = now0; StackPanel p = Get<StackPanel>("DriveCards"); p.Children.Clear(); bool ask = drives != null && drives.Any(d => d.Note == "ADMIN"); Get<Border>("DrivesAsk").Visibility = Show(ask && !back); Get<Button>("DrivesTrack").IsEnabled = session == null && !switching; if (drives == null) { p.Children.Add(Words("Asking your drives…", "Dim", null)); return; } if (drives.Count == 0) { p.Children.Add(Words("Windows did not list any drives.", "Dim", null)); return; }
            foreach (Drive d in drives)
            {
                StackPanel s = new StackPanel(); DockPanel top = new DockPanel(); bool worn = d.Wear >= 80; TextBlock state = Words(d.Trouble.Length > 0 ? "Needs attention" : !d.Answered ? "" : d.Wear >= 100 ? "Past its rating" : worn ? "Nearly worn" : "Good", null, d.Trouble.Length > 0 ? "Bad" : worn ? "Note" : "Heading"); state.FontWeight = FontWeights.SemiBold; state.FontSize = 15; DockPanel.SetDock(state, Dock.Right); top.Children.Add(state); top.Children.Add(Words(d.Name, "Title", null)); s.Children.Add(top);
                s.Children.Add(Words((d.Letters.Length > 0 ? d.Letters.Replace(" ", ", ") + "  ·  " : "") + d.Kind + (double.IsNaN(d.Size) ? "" : "  ·  " + Big(d.Size)), "Dim", null)); if (d.Trouble.Length > 0) { TextBlock t = Words(d.Trouble + ". Copy anything you would miss to another drive.", null, "Bad"); t.Margin = new Thickness(0, 8, 0, 0); s.Children.Add(t); }
                if (!d.Answered) { TextBlock t = Words(d.Note == "ADMIN" ? "Its health record is only shown to administrators." : d.Note, null, null); t.Margin = new Thickness(0, 8, 0, 0); s.Children.Add(t); }
                else
                {
                    if (!double.IsNaN(d.Wear))
                    {
                        Grid g = new Grid { Height = 6, Margin = new Thickness(0, 12, 0, 4) }; double w = Math.Max(0, Math.Min(100, d.Wear)); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Math.Max(w, 0.4), GridUnitType.Star) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(100 - w, GridUnitType.Star) });
                        Border back0 = new Border { CornerRadius = new CornerRadius(3) }, fill = new Border { CornerRadius = new CornerRadius(3) }; back0.SetResourceReference(Border.BackgroundProperty, "Edge"); fill.SetResourceReference(Border.BackgroundProperty, worn ? "Note" : "BarFill"); Grid.SetColumnSpan(back0, 2); g.Children.Add(back0); g.Children.Add(fill); s.Children.Add(g);
                        s.Children.Add(Words(d.Wear >= 100 ? "It has written more than it is rated for" : d.Wear.ToString("0") + "% of its rated life used", null, null));
                    }
                    WrapPanel facts = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) }; Func<string, string, StackPanel> fact = delegate(string name, string value) { StackPanel f = new StackPanel { Width = 170 }; f.Children.Add(Words(name, "Dim", null)); TextBlock v = Words(value, null, null); v.FontSize = 17; v.FontWeight = FontWeights.SemiBold; f.Children.Add(v); facts.Children.Add(f); return f; };
                    if (!double.IsNaN(d.Written)) fact("Written in total", Big(d.Written)); if (!double.IsNaN(d.Hours)) fact("Switched on for", d.Hours < 48 ? d.Hours.ToString("0") + " hours" : d.Hours < 24 * 730 ? (d.Hours / 24).ToString("0") + " days" : (d.Hours / 8766).ToString("0.0") + " years"); if (!double.IsNaN(d.Heat)) fact("Temperature", d.Heat.ToString("0") + " °C"); if (!double.IsNaN(d.Spare)) { StackPanel f = fact("Reserve left", d.Spare.ToString("0") + "%"); f.Background = Brushes.Transparent; f.ToolTip = "Hidden memory the drive keeps to replace parts that wear out. This is not free space."; } if (facts.Children.Count > 0) s.Children.Add(facts);
                    if (double.IsNaN(d.Wear) && d.Kind != "Hard drive") { TextBlock t = Words("This model doesn't report its wear in a way the app knows.", "Dim", null); t.Margin = new Thickness(0, 6, 0, 0); s.Children.Add(t); }
                }
                Border card = new Border { Child = s, Margin = new Thickness(0, 0, 0, 10) }; card.SetResourceReference(FrameworkElement.StyleProperty, "Card"); p.Children.Add(card);
            }
        }
    }
}
