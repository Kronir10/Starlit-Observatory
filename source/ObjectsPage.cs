// Starlit Observatory - the Unidentified Objects page.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Observatory
{
    public partial class Hub
    {
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentThread();
        [DllImport("kernel32.dll")] static extern bool SetThreadPriority(IntPtr thread, int priority);
        List<Thing> things; Seen seen; volatile bool thingsBusy; DateTime thingsAt, thingsNext = DateTime.UtcNow.AddMinutes(2); bool thingsWrong, tellObjects = Settings.Yes("alert.objects", false); string thingsFar = "", findObjects = "", thingOpen, companyOpen; int thingTile = -1, thingKind; Thing thingShown;
        static readonly string[] Kinds = { null, Objects.Program, Objects.Service, Objects.Driver, Objects.Task };

        void ObjectsSetUp()
        {
            for (int i = 0; i < 4; i++) { int mine = i; RadioButton b = Get<RadioButton>("ObjTile" + i); b.Click += delegate { if (thingTile == mine) { thingTile = -1; b.IsChecked = false; } else thingTile = mine; DrawObjects(); }; }        // a second click shows everything again
            for (int i = 0; i < 5; i++) { int mine = i; Get<RadioButton>("ObjKind" + i).Checked += delegate { thingKind = mine; if (things != null) DrawObjects(); }; } Get<RadioButton>("ObjKind0").IsChecked = true;
            Find("FindObjects", delegate(string s) { findObjects = s; DrawObjects(); }); Get<Button>("ObjCheck").Click += delegate { LookAround(true, false); DrawObjects(); };
            Get<Button>("ObjDismiss").Click += delegate { if (thingShown != null) seen.Close(thingShown); DrawObjects(); }; Get<Button>("ObjShow").Click += delegate { if (thingShown != null) ShowThing(thingShown); };
            CheckBox c = Get<CheckBox>("TellObjects"); c.IsChecked = tellObjects; RoutedEventHandler h = delegate { tellObjects = c.IsChecked == true; Settings.Set("alert.objects", tellObjects); thingsNext = DateTime.UtcNow; }; c.Checked += h; c.Unchecked += h;
        }
        void ShowThing(Thing t) { Get<TextBox>("FindObjects").Clear(); Get<RadioButton>("ObjKind0").IsChecked = true; for (int i = 0; i < 4; i++) Get<RadioButton>("ObjTile" + i).IsChecked = false; thingTile = -1; thingOpen = t.Key; Get<RadioButton>("GoObjects").IsChecked = true; DrawObjects(); }
        void ObjectsPage() { if (things == null || DateTime.UtcNow - thingsAt > TimeSpan.FromMinutes(5)) LookAround(false, false); DrawObjects(); }
        void ObjectsTime()        // only for the messages; without them the app looks when you open the page
        {
            if (!tellObjects || thingsBusy || DateTime.UtcNow < thingsNext) return; if (quietFor != null || Sight.FullScreen()) { thingsNext = DateTime.UtcNow.AddMinutes(1); return; } LookAround(false, true);
        }

        // Looks at everything on a thread of its own. quietly: nobody is waiting for it, so everything else on the PC goes first, also at the drives.
        void LookAround(bool again, bool quietly)
        {
            if (thingsBusy) return; thingsBusy = true; thingsNext = DateTime.UtcNow.AddMinutes(5); thingsFar = "Looking around…";
            Thread t = new Thread(delegate()
            {
                List<Thing> found = null; bool wrong = false; if (quietly) SetThreadPriority(GetCurrentThread(), 0x10000);
                try
                {
                    if (seen == null) seen = new Seen(System.IO.Path.Combine(App.DataFolder(), "objects.txt")); found = Find0(); DateTime told = DateTime.MinValue;
                    Objects.Check(found, seen, again, delegate { return leaving; }, delegate(int done, int of) { if (quietly || (DateTime.UtcNow - told).TotalMilliseconds < 200) return; told = DateTime.UtcNow; Window.Dispatcher.BeginInvoke(new Action(delegate { if (!thingsBusy) return; thingsFar = "Checking " + done + " of " + of + "…"; Text("ObjWhen").Text = thingsFar; })); });
                    if (leaving) return; wrong = Objects.Doubtful(found); if (!wrong) { seen.Note(found, DateTime.Now); seen.Save(); }
                }
                catch (Exception e) { App.Log("looking around: " + e); }
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    thingsBusy = false; if (leaving) return; thingsAt = DateTime.UtcNow; if (found == null) { if (things == null) things = new List<Thing>(); } else { if (wrong && !thingsWrong) App.Log("signatures: Windows doesn't confirm its own files, such as " + string.Join(", ", found.Where(x => !x.Signed && !x.Inline).Take(3).Select(x => System.IO.Path.GetFileName(x.Path) + " " + x.Verdict.State + " 0x" + x.Verdict.Code.ToString("X8")).ToArray())); thingsWrong = wrong; things = found; }
                    if (!thingsWrong && tellObjects) TellThings(); if (Shown && Get<StackPanel>("PageObjects").IsVisible) DrawObjects();
                }));
            }) { IsBackground = true, Priority = ThreadPriority.BelowNormal }; t.Start();
        }
#if NOPDH
        static List<Thing> Find0() { return Bench.Things(); }
#else
        static List<Thing> Find0() { return Objects.Gather(); }
#endif
        bool Known(Thing t) { return t.Mine || seen.Knows(t); }
        void TellThings()        // once for each, and never for what was there at the first look, unless its signature is broken
        {
            List<Thing> tell = things.Where(t => (t.Broken || t.New(DateTime.Now)) && !Known(t) && !seen.Closed(t)).Where(t => seen.Tell(t)).ToList(); if (tell.Count == 0) return; seen.Save(); Thing first = tell.FirstOrDefault(t => t.Broken) ?? tell[0]; Action show = delegate { ShowThing(first); Open(); };
            if (tell.Count > 1) tray.Tell(tell.Count + " new unidentified objects", string.Join(", ", tell.Take(4).Select(t => t.Name).ToArray()) + (tell.Count > 4 ? " and " + (tell.Count - 4) + " more" : "") + ".", show); else tray.Tell(first.Broken ? BrokenTitle(first) : "New and unsigned: " + first.Name, first.Broken ? BrokenText(first) : first.Kind + ". " + (first.Inline ? Why(first) + "." : first.Path), show);
        }
        static string BrokenTitle(Thing t) { return t.Verdict.State == Trust.Distrusted ? "Windows no longer trusts who signed " + t.Name : t.Name + " has changed since it was signed"; }
        static string BrokenText(Thing t) { return t.Verdict.State == Trust.Distrusted ? "Windows has put its signer on the list of those not to trust. Find out what it is before you use it again." : "A damaged update can do this, and so can something that altered the file. Reinstalling it from its maker usually settles it."; }
        static string Why(Thing t)
        {
            if (t.Mine) return "That's this app. It isn't signed either"; string by = t.Verdict.Company.Length > 0 ? "Signed by " + t.Verdict.Company : "Signed"; if (t.Verdict.State == Trust.Broken) return "Changed after signing"; if (t.Verdict.State == Trust.Distrusted) return "Windows doesn't trust its signer";
            if (t.Verdict.State == Trust.Missing) return t.Path.IndexOf('\\') < 0 ? "The app couldn't find its file" : "Its file isn't there"; if (t.Verdict.State == Trust.Unreadable) return "Windows didn't let the app read it"; if (t.Temporary) return "Runs from a temporary folder"; if (t.Inline) return "A command that " + t.Host + " runs"; if (t.Verdict.State == Trust.Expired) return by + ", but that has expired"; if (t.Verdict.State == Trust.Unconfirmed) return by + ", but Windows can't confirm it"; return t.Host.Length > 0 ? "A script that " + t.Host + " runs" : "";
        }
        static string Day(DateTime t) { double days = (DateTime.Today - t.Date).TotalDays; return (days < 1 ? "Today" : days < 2 ? "Yesterday" : t.ToString(t.Year == DateTime.Today.Year ? "MMMM d" : "MMMM d, yyyy")) + " at " + t.ToString("t"); }

        void DrawObjects()
        {
            bool first = things == null; Text("ObjWhen").Text = thingsBusy ? thingsFar : first ? "" : "Checked at " + thingsAt.ToLocalTime().ToString("t"); Get<Button>("ObjCheck").IsEnabled = !thingsBusy; StackPanel p = Get<StackPanel>("ObjGroups"); Button had = Keyboard.FocusedElement as Button; string focus = had == null ? null : had.Tag as string; p.Children.Clear(); thingShown = null;
            if (first || thingsWrong || things.Count == 0) { Get<Border>("ObjAlert").Visibility = Visibility.Collapsed; for (int i = 0; i < 4; i++) { Text("ObjNow" + i).Text = "–"; Text("ObjSub" + i).Text = " "; } p.Children.Add(CardOf(Words(first ? "Asking Windows about everything that is running. The first time takes a little longer." : things.Count == 0 ? "The app couldn't find out what is running. The log file has the details; About shows where it is." : "Windows couldn't confirm its own files just now, so the answers wouldn't mean much. This can happen while Windows is updating. Try again later.", null, null))); return; }
            DateTime now = DateTime.Now; List<Thing> live = things.Where(t => !Known(t)).ToList(), broken = live.Where(t => t.Broken).ToList(), signed = things.Where(t => t.Signed).ToList(); int unsigned = live.Count(t => t.Unsigned), fresh = live.Count(t => t.New(now)), makers = signed.Select(Firm).Distinct(StringComparer.OrdinalIgnoreCase).Count();
            string[] counts = { broken.Count.ToString(), unsigned.ToString(), fresh.ToString(), signed.Count.ToString("N0") }, notes = { broken.Count == 0 ? "Nothing was changed" : "Look at these first", "Nobody vouches for them", "Unsigned, in the past day", "By " + makers + (makers == 1 ? " company" : " companies") };
            for (int i = 0; i < 4; i++) { Text("ObjNow" + i).Text = counts[i]; Text("ObjSub" + i).Text = notes[i]; } Text("ObjNow0").SetResourceReference(TextBlock.ForegroundProperty, broken.Count > 0 ? "Note" : "Text");
            thingShown = broken.FirstOrDefault(t => !seen.Closed(t)); Get<Border>("ObjAlert").Visibility = Show(thingShown != null); if (thingShown != null) { Text("ObjAlertTitle").Text = BrokenTitle(thingShown); Text("ObjAlertText").Text = BrokenText(thingShown); }

            string kind = Kinds[thingKind]; Func<Thing, bool> fits = t => (kind == null || t.Kind == kind) && Order.Has(t.Name + " " + t.Path + " " + t.Command + " " + Firm(t) + " " + Why(t), findObjects); int tile = thingTile; bool narrowed = kind != null || findObjects.Length > 0;
            if (tile == 0 || broken.Count > 0 && tile != 1 && tile != 3) Group(p, "Broken signature", "Note", "The file was changed after its maker signed it, or Windows no longer trusts who signed it.", broken.Where(t => tile != 2 || t.New(now)).Where(fits), "None. Every signed file is still as its maker left it.", tile == 0 && !narrowed);
            if (tile != 0 && tile != 3)
            {
                Group(p, tile == 2 ? "Unsigned and new" : "Unsigned", "Heading", "No signature that Windows can confirm, so nobody vouches for who made them. Many small tools and mods are like this.", live.Where(t => t.Unsigned && (tile != 2 || t.New(now))).Where(fits), findObjects.Length > 0 ? "Nothing here matches." : kind == Objects.Driver ? "No unsigned drivers. Windows refuses to load nearly all of them." : tile == 2 ? "Nothing new in the past day." : "Nothing. Everything here is signed.", true);
                if (tile != 2) { Group(p, "You know these", "Heading", "They stay here until their file changes.", things.Where(t => Known(t) && !t.Signed).Where(fits), null, false); Group(p, "Couldn't be checked", "Heading", "Often what is left of something you removed. The app can only judge files it can read.", live.Where(t => t.Unseen).Where(fits), null, false); }
            }
            if (tile == -1 || tile == 3) Makers(p, signed.Where(fits).ToList(), narrowed);
            if (focus != null) Window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { Button b = Tagged(p, focus); if (b != null) b.Focus(); }));
        }
        static Button Tagged(DependencyObject o, string tag) { Button b = o as Button; if (b != null && tag.Equals(b.Tag)) return b; for (int i = 0, n = VisualTreeHelper.GetChildrenCount(o); i < n; i++) { b = Tagged(VisualTreeHelper.GetChild(o, i), tag); if (b != null) return b; } return null; }
        static string Firm(Thing t) { return !t.Signed ? "" : t.Verdict.Company.Length > 0 ? t.Verdict.Company : "No name given"; }
        static Border CardOf(UIElement inside) { Border c = new Border { Child = inside, Margin = new Thickness(0, 0, 0, 10) }; c.SetResourceReference(FrameworkElement.StyleProperty, "Card"); return c; }
        static Button Press(string text, Action a) { Button b = new Button { Content = text, Margin = new Thickness(0, 0, 8, 0), Height = 28 }; b.SetResourceReference(FrameworkElement.StyleProperty, "Btn"); b.Click += delegate { a(); }; return b; }
        static System.Windows.Shapes.Path Arrow(bool open) { System.Windows.Shapes.Path a = new System.Windows.Shapes.Path { Data = Geometry.Parse(open ? "M0,0 L5,5 L10,0" : "M0,0 L5,5 L0,10"), Width = 10, Height = 10, StrokeThickness = 1.6, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right }; if (open) a.Height = 7; a.SetResourceReference(Shape.StrokeProperty, "TextDim"); return a; }

        void Group(StackPanel to, string name, string color, string about, IEnumerable<Thing> which, string empty, bool always)
        {
            List<Thing> rows = which.OrderByDescending(t => t.New(DateTime.Now)).ThenByDescending(t => t.Temporary).ThenBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList(); if (rows.Count == 0 && !always) return; StackPanel s = new StackPanel(); s.Children.Add(Words(name, "Title", color)); TextBlock a = Words(about, "Dim", null); a.Margin = new Thickness(0, 2, 0, 8); s.Children.Add(a);
            if (rows.Count == 0) s.Children.Add(Words(empty, null, null)); foreach (Thing t in rows) { Rectangle line = new Rectangle { Height = 1 }; line.SetResourceReference(Shape.FillProperty, "Edge"); s.Children.Add(line); s.Children.Add(OneThing(t)); } to.Children.Add(CardOf(s));
        }
        UIElement OneThing(Thing t)
        {
            bool open = thingOpen == t.Key; Grid g = new Grid(); foreach (double w in new double[] { 0, 230, 116, 20 }) g.ColumnDefinitions.Add(new ColumnDefinition { Width = w == 0 ? new GridLength(1, GridUnitType.Star) : new GridLength(w) }); Action<UIElement, int> put = delegate(UIElement e, int c) { Grid.SetColumn(e, c); g.Children.Add(e); };
            StackPanel left = new StackPanel(), top = new StackPanel { Orientation = Orientation.Horizontal }; TextBlock name = Words(t.Name + (t.Count > 1 ? "  ×" + t.Count : ""), null, null); name.TextWrapping = TextWrapping.NoWrap; top.Children.Add(name); bool fresh = t.New(DateTime.Now) && !Known(t);
            if (fresh) { System.Windows.Shapes.Path star0 = new System.Windows.Shapes.Path { Data = Geometry.Parse("M5,0 Q5.7,4.3 10,5 Q5.7,5.7 5,10 Q4.3,5.7 0,5 Q4.3,4.3 5,0 Z"), Width = 10, Height = 10, Margin = new Thickness(10, 1, 5, 0), VerticalAlignment = VerticalAlignment.Center }; star0.SetResourceReference(Shape.FillProperty, "Text"); top.Children.Add(star0); TextBlock n = Words("New", null, "Heading"); n.FontSize = 12; n.FontWeight = FontWeights.SemiBold; n.VerticalAlignment = VerticalAlignment.Center; top.Children.Add(n); }
            left.Children.Add(top); TextBlock where = Words(t.Inline ? t.Command : t.Path, "Dim", null); where.TextWrapping = TextWrapping.NoWrap; where.TextTrimming = TextTrimming.CharacterEllipsis; left.Children.Add(where); put(left, 0);
            string why = Why(t); TextBlock y = Words(why, "Dim", !Known(t) && (t.Broken || t.Temporary) ? "Note" : null); y.VerticalAlignment = VerticalAlignment.Center; y.Margin = new Thickness(16, 0, 0, 0); put(y, 1); TextBlock k = Words(t.Kind, "Dim", null); k.VerticalAlignment = VerticalAlignment.Center; k.Margin = new Thickness(16, 0, 0, 0); k.TextWrapping = TextWrapping.NoWrap; put(k, 2); put(Arrow(open), 3);
            Button b = new Button { Content = g, Tag = t.Key, Margin = new Thickness(-9, 2, -9, 2) }; b.SetResourceReference(FrameworkElement.StyleProperty, "Fold"); AutomationProperties.SetName(b, t.Name + ", " + t.Kind + (why.Length > 0 ? ", " + why : "") + (fresh ? ", new" : "")); AutomationProperties.SetHelpText(b, open ? "open, press to close" : "press for more"); b.Click += delegate { thingOpen = open ? null : t.Key; DrawObjects(); }; if (!open) return b;
            StackPanel all = new StackPanel(); all.Children.Add(b); if (t.Kind != Objects.Program && t.Command.Length > 0) { TextBlock c = Words("Full command", "Dim", null); c.Margin = new Thickness(0, 4, 0, 0); all.Children.Add(c); c = Words(t.Command.Replace("\\", "\\\u200B"), null, null); c.Margin = new Thickness(0, 0, 0, 4); all.Children.Add(c); }        // the invisible space lets a long path go on in the next line
            WrapPanel facts = new WrapPanel { Margin = new Thickness(0, 4, 0, 8) }; Action<string, string> fact = delegate(string what, string value) { if (string.IsNullOrEmpty(value)) return; StackPanel f = new StackPanel { Width = 300, Margin = new Thickness(0, 0, 18, 8) }; f.Children.Add(Words(what, "Dim", null)); f.Children.Add(Words(value, null, null)); facts.Children.Add(f); };
            if (t.Verdict.State != Trust.None && !t.Unseen) fact("Signed by", (t.Verdict.Company.Length > 0 ? t.Verdict.Company : "Its signer can't be read") + (t.Verdict.State == Trust.Broken ? ", but it no longer matches" : "")); if (t.Host.Length > 0 && !t.Inline) fact("Run by", t.Host);
            if (t.Kind == Objects.Task) fact("When it runs", t.When); else if (t.Kind == Objects.Program) fact("Started by", t.Starter.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) ? "You, or Windows when you signed in" : t.Starter); else fact("Starts", t.When);
            if (!t.Inline && t.Verdict.State != Trust.Missing) { string file = System.IO.Path.GetExtension(t.Path).ToLowerInvariant(); if (file == ".exe" || file == ".dll" || file == ".sys") fact("The file says it is", Objects.Says(t.Path)); try { DateTime changed = File.GetLastWriteTime(t.Path); if (changed.Year > 1980) fact("File changed", Day(changed)); } catch (Exception) { } } fact("First seen", Day(t.First) + (t.Base ? ", or before" : "")); all.Children.Add(facts);
            DockPanel buttons = new DockPanel { Margin = new Thickness(0, 0, 0, 12) }; if (!t.Mine && !t.Unseen) { bool known = seen.Knows(t); Button know = Press(known ? "Put it back on the list" : "I know this one", delegate { seen.Know(t, !known); thingOpen = null; DrawObjects(); }); know.Margin = new Thickness(0); DockPanel.SetDock(know, Dock.Right); buttons.Children.Add(know); }
            StackPanel row = new StackPanel { Orientation = Orientation.Horizontal }; row.Children.Add(Press("Search the web", delegate { Go("https://www.google.com/search?q=" + Uri.EscapeDataString("\"" + (t.Inline ? t.Name : System.IO.Path.GetFileName(t.Path)) + "\" Windows")); })); if (!t.Inline && t.Verdict.State != Trust.Missing) row.Children.Add(Press("Open its folder", delegate { Reveal(t.Path); })); row.Children.Add(Press("Copy details", delegate { Copy(t); })); buttons.Children.Add(row); all.Children.Add(buttons); return all;
        }
        static void Reveal(string path) { try { Process.Start(new ProcessStartInfo(System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), "/select,\"" + path.Replace("\"", "") + "\"") { UseShellExecute = false }).Dispose(); } catch (Exception e) { App.Log("opening a folder: " + e.Message); } }
        static void Copy(Thing t) { try { Clipboard.SetText(Objects.Anonymous(t.Name + "\r\n" + t.Kind + "\r\n" + t.Path + (t.Kind != Objects.Program && t.Command.Length > 0 ? "\r\nCommand: " + t.Command : "") + (t.Kind == Objects.Task ? "\r\nWhen: " + t.When : "") + "\r\nSignature: " + (t.Verdict.State == Trust.None ? "none" : t.Verdict.State + (t.Verdict.Company.Length > 0 ? ", " + t.Verdict.Company : "") + (t.Verdict.Code == 0 ? "" : " (0x" + t.Verdict.Code.ToString("X8") + ")")) + (t.Inline || t.Verdict.State == Trust.Missing ? "" : "\r\nThe file says it is: " + Objects.Says(t.Path)))); } catch (Exception e) { App.Log("copying: " + e.Message); } }

        // Everything that is signed, by company: the biggest few on their own, and the rest behind one more button.
        void Makers(StackPanel to, List<Thing> signed, bool narrowed)
        {
            if (signed.Count == 0) { if (!narrowed || thingTile == 3) to.Children.Add(CardOf(Words("Nothing signed matches.", null, null))); return; } StackPanel s = new StackPanel(); s.Children.Add(Words("Signed, by company", "Title", null)); TextBlock a = Words("The signature is valid, and the file is as its maker left it. Microsoft also signs many drivers that others made, after testing them.", "Dim", null); a.Margin = new Thickness(0, 2, 0, 10); s.Children.Add(a);
            List<IGrouping<string, Thing>> by = signed.GroupBy(Firm, StringComparer.OrdinalIgnoreCase).OrderByDescending(g => g.Count()).ThenBy(g => g.Key, StringComparer.CurrentCultureIgnoreCase).ToList(); bool all = companyOpen == "*" || by.Count <= 8 || by.Skip(7).Any(g => g.Key == companyOpen) || findObjects.Length > 0; WrapPanel w = new WrapPanel(); s.Children.Add(w);
            Action<string, string, string> chip = delegate(string name, string count, string key) { DockPanel d = new DockPanel(); System.Windows.Shapes.Path arrow = Arrow(companyOpen == key); arrow.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(arrow, Dock.Right); d.Children.Add(arrow); TextBlock n = Words(count, "Dim", null); DockPanel.SetDock(n, Dock.Right); d.Children.Add(n); TextBlock x = Words(name, null, null); x.TextWrapping = TextWrapping.NoWrap; x.TextTrimming = TextTrimming.CharacterEllipsis; x.Margin = new Thickness(0, 0, 10, 0); d.Children.Add(x); Button b = new Button { Content = d, Tag = "firm|" + key }; b.SetResourceReference(FrameworkElement.StyleProperty, "Fold"); AutomationProperties.SetName(b, name + ", " + count); b.Click += delegate { companyOpen = companyOpen == key ? null : key; DrawObjects(); }; Border e = new Border { Child = b, Width = 236, CornerRadius = new CornerRadius(6), BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 8, 8) }; e.SetResourceReference(Border.BorderBrushProperty, "Edge"); w.Children.Add(e); };
            foreach (IGrouping<string, Thing> g in all ? by : by.Take(7)) chip(g.Key, g.Count().ToString("N0"), g.Key); if (!all) chip((by.Count - 7) + " more companies", by.Skip(7).Sum(g => g.Count()).ToString("N0"), "*"); else if (companyOpen != null && by.Count > 8 && findObjects.Length == 0) chip("Fewer companies", "", "*");
            IGrouping<string, Thing> chosen = by.FirstOrDefault(g => g.Key == companyOpen); if (chosen != null)
            {
                ListBox l = new ListBox { MaxHeight = 320, Margin = new Thickness(-10, 6, 0, 0), ItemTemplate = (DataTemplate)Window.FindResource("FileRow"), ItemsSource = chosen.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).Select(t => new Row { Short = t.Name + (t.Count > 1 ? "  ×" + t.Count : ""), App = t.Kind, First = t.Verdict.Package ? "Store app" : "", Path = t.Path }).ToList() }; l.SetResourceReference(FrameworkElement.StyleProperty, "Rows"); AutomationProperties.SetName(l, "Signed by " + chosen.Key); l.PreviewMouseWheel += Wheel; s.Children.Add(l);
            }
            to.Children.Add(CardOf(s));
        }
    }
}
