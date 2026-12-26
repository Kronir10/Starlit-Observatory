// Starlit Observatory - when Stargazer should stay out of the way: hidden for an hour or while certain programs run, and paused while a window covers it.
// Programs are only looked at by name, and windows only by their place and size. Nothing is opened, hooked into or changed.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Observatory
{
    public static class Sight
    {
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsZoomed(IntPtr h);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr h, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [DllImport("user32.dll")] static extern int GetWindowTextLength(IntPtr h);
        [DllImport("user32.dll")] static extern int GetSystemMetrics(int index);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out int value, int size);
        [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int what, out Wallpaper.Box value, int size);
        [DllImport("shell32.dll")] static extern int SHQueryUserNotificationState(out int state);
        const int Layered = 0x80000, Through = 0x20, Tool = 0x80, NoFocus = 0x08000000;

        static bool There(IntPtr h) { if (!IsWindowVisible(h) || IsIconic(h)) return false; int cloaked; try { return DwmGetWindowAttribute(h, 14, out cloaked, 4) != 0 || cloaked == 0; } catch (DllNotFoundException) { return true; } catch (EntryPointNotFoundException) { return true; } }        // cloaked: on another virtual desktop, or an app that Windows keeps ready
        static Rect Of(IntPtr h)        // without the invisible border that windows have for resizing
        {
            Wallpaper.Box b; bool ok = false; try { ok = DwmGetWindowAttribute(h, 9, out b, 16) == 0; } catch (DllNotFoundException) { b = new Wallpaper.Box(); } catch (EntryPointNotFoundException) { b = new Wallpaper.Box(); }
            if (!ok && !Desk.GetWindowRect(h, out b)) return Rect.Empty; return b.Right <= b.Left || b.Bottom <= b.Top ? Rect.Empty : new Rect(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top);
        }
        static string Class(IntPtr h) { StringBuilder s = new StringBuilder(64); GetClassName(h, s, 64); return s.ToString(); }
        static bool Desktop(string c) { return c == "Progman" || c == "WorkerW" || c == "Shell_TrayWnd" || c == "Shell_SecondaryTrayWnd"; }

        // Whether nothing of "me" is left once the others lie over it.
        public static bool Covers(Rect me, IEnumerable<Rect> others)
        {
            List<Rect> left = new List<Rect> { me }; foreach (Rect o in others)
            {
                List<Rect> next = new List<Rect>(); foreach (Rect r in left)
                {
                    Rect both = Rect.Intersect(r, o); if (both.IsEmpty || both.Width <= 0 || both.Height <= 0) { next.Add(r); continue; }
                    if (both.Top > r.Top) next.Add(new Rect(r.Left, r.Top, r.Width, both.Top - r.Top)); if (both.Bottom < r.Bottom) next.Add(new Rect(r.Left, both.Bottom, r.Width, r.Bottom - both.Bottom)); if (both.Left > r.Left) next.Add(new Rect(r.Left, both.Top, both.Left - r.Left, both.Height)); if (both.Right < r.Right) next.Add(new Rect(both.Right, both.Top, r.Right - both.Right, both.Height));
                }
                left = next; if (left.Count == 0) return true;
            }
            return false;
        }
        static IEnumerable<Rect> Above(IntPtr mine)
        {
            IntPtr h = GetTopWindow(IntPtr.Zero); for (int i = 0; h != IntPtr.Zero && h != mine && i < 5000; i++, h = GetWindow(h, 2))
            {
                if (!There(h) || (Desk.GetWindowLong(h, -20) & (Layered | Through)) != 0) continue; Rect r = Of(h); if (r.IsEmpty) continue;        // a layered window may be see-through
                if (!IsZoomed(h) && (Desk.GetWindowLong(h, -16) & 0xC00000) == 0xC00000) { if (r.Width <= 16 || r.Height <= 16) continue; r.Inflate(-8, -8); }        // Windows 11 rounds the corners, and what shows beside them counts as visible
                yield return r;
            }
        }
        public static bool Covered(IntPtr mine)
        {
            Wallpaper.Box b; if (mine == IntPtr.Zero || !Desk.GetWindowRect(mine, out b) || b.Right <= b.Left || b.Bottom <= b.Top) return false; Rect me = new Rect(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top), screens = new Rect(GetSystemMetrics(76), GetSystemMetrics(77), Math.Max(1, GetSystemMetrics(78)), Math.Max(1, GetSystemMetrics(79)));
            me.Intersect(screens); return !me.IsEmpty && me.Width > 0 && me.Height > 0 && Covers(me, Above(mine));
        }
        // A game or a video that fills a screen, also when it isn't the window in front.
        public static bool FullScreen()
        {
            int state; try { if (SHQueryUserNotificationState(out state) == 0 && state == 3) return true; } catch (EntryPointNotFoundException) { }
            uint me = (uint)System.Diagnostics.Process.GetCurrentProcess().Id, whose; IntPtr h = GetTopWindow(IntPtr.Zero); for (int i = 0; h != IntPtr.Zero && i < 5000; i++, h = GetWindow(h, 2))
            {
                if (!There(h) || (Desk.GetWindowLong(h, -20) & (Through | Tool | NoFocus)) != 0 || (Desk.GetWindowLong(h, -16) & 0xC00000) == 0xC00000) continue; Rect r = Of(h); if (r.IsEmpty || r.Width < 600 || r.Height < 400) continue; GetWindowThreadProcessId(h, out whose); if (whose == me) continue;
                Desk.Screen s = Desk.ScreenAt(r); if (s == null || r.Left > s.Area.Left || r.Top > s.Area.Top || r.Right < s.Area.Right || r.Bottom < s.Area.Bottom || Desktop(Class(h))) continue; return true;
            }
            return false;
        }
        public static HashSet<int> WithWindow()        // the programs that have a window you could be looking at
        {
            HashSet<int> o = new HashSet<int>(); uint p; IntPtr h = GetTopWindow(IntPtr.Zero); for (int i = 0; h != IntPtr.Zero && i < 5000; i++, h = GetWindow(h, 2)) if (IsWindowVisible(h) && (Desk.GetWindowLong(h, -20) & Tool) == 0 && GetWindowTextLength(h) > 0 && !Desktop(Class(h))) { GetWindowThreadProcessId(h, out p); o.Add((int)p); } return o;
        }
        // "C:\Games\Game.exe", "game" and "game.exe" are all "game.exe"
        public static string Name(string typed) { string s = typed.Trim().Trim('"'); int i = s.LastIndexOfAny(new char[] { '\\', '/' }); if (i >= 0) s = s.Substring(i + 1); s = s.Replace("|", "").Trim(); return s.Length == 0 ? "" : s.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? s : s + ".exe"; }
    }

    public partial class Hub
    {
        DateTime hiddenUntil; string quietFor; volatile string quietMode = "none"; volatile string[] quietList = new string[0]; readonly Busy names = new Busy();        // quietFor: what Stargazer is hidden for right now, or null
        bool Resting { get { return DateTime.UtcNow < hiddenUntil; } }
        bool StarWanted { get { return star.Shown && !Resting && quietFor == null; } }
        void StarNow() { bool want = StarWanted; if (want != gazer.Visible) { if (want) gazer.Show(); else gazer.Hide(); gazer.TidySoon(); } StarFeeds(); StarAway(); }
        void HideForAnHour() { hiddenUntil = DateTime.UtcNow.AddHours(1); StarNow(); }
        string QuietLook()        // away from the window's own thread
        {
            string mode = quietMode; if (mode == "fullscreen") return Sight.FullScreen() ? "a full-screen app" : null; string[] list = quietList; if (mode != "programs" || list.Length == 0) return null; HashSet<string> run = names.Names(); return list.FirstOrDefault(n => run.Contains(n));
        }
        void QuietTook(string found) { if (found == quietFor && (hiddenUntil == DateTime.MinValue || Resting)) return; if (!Resting) hiddenUntil = DateTime.MinValue; quietFor = found; StarNow(); }
        void StarAway()
        {
            bool rest = star.Shown && Resting, busy0 = star.Shown && quietFor != null; Get<StackPanel>("StarAwayPart").Visibility = Show(rest || busy0); Text("StarAway").Text = rest ? "Hidden until " + hiddenUntil.ToLocalTime().ToString("t") : busy0 ? "Hidden while " + quietFor + " is running" : ""; Get<Button>("StarBack").Visibility = Show(rest);
        }
        void QuietSetUp()
        {
            quietMode = Settings.Get("stargazer.quiet", "none"); if (quietMode != "fullscreen" && quietMode != "programs") quietMode = "none"; quietList = Settings.Get("stargazer.quiet.programs", "").Split('|').Select(Sight.Name).Where(n => n.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
            foreach (string one in new string[] { "none", "fullscreen", "programs" }) { string mode = one; RadioButton b = Get<RadioButton>("Quiet_" + mode); b.IsChecked = mode == quietMode; b.Checked += delegate { quietMode = mode; Settings.Set("stargazer.quiet", mode); QuietPage(); }; }
            Get<Button>("StarBack").Click += delegate { hiddenUntil = DateTime.MinValue; StarNow(); };
            Get<Button>("QuietBrowse").Click += delegate { Microsoft.Win32.OpenFileDialog f = new Microsoft.Win32.OpenFileDialog { Filter = "Programs|*.exe", CheckFileExists = true }; if (f.ShowDialog(Window) == true) QuietAdd(f.FileName); };
            Get<Button>("QuietPick").Click += delegate { WrapPanel p = Get<WrapPanel>("QuietRunning"); if (p.Children.Count > 0) p.Children.Clear(); else Pick(p); }; QuietPage();
        }
        void Pick(WrapPanel p)
        {
            HashSet<int> seen = Sight.WithWindow(); List<string> found = names.Names(seen).Where(n => !quietList.Contains(n, StringComparer.OrdinalIgnoreCase) && !n.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase) && !n.Equals(Path.GetFileName(System.Reflection.Assembly.GetExecutingAssembly().Location), StringComparison.OrdinalIgnoreCase)).OrderBy(n => n, StringComparer.OrdinalIgnoreCase).ToList();
            foreach (string one in found) { string n = one; Button b = Small(n, "Add " + n, 0); b.Margin = new Thickness(0, 8, 8, 0); b.Click += delegate { QuietAdd(n); }; p.Children.Add(b); } if (found.Count == 0) { TextBlock t = Words("Nothing else has a window open.", "Dim", null); t.Margin = new Thickness(0, 8, 0, 0); p.Children.Add(t); }
        }
        void QuietAdd(string program) { string n = Sight.Name(program); if (n.Length > 0 && !quietList.Contains(n, StringComparer.OrdinalIgnoreCase)) QuietKeep(quietList.Concat(new string[] { n })); }
        void QuietKeep(IEnumerable<string> list) { quietList = list.ToArray(); Settings.Set("stargazer.quiet.programs", string.Join("|", quietList)); QuietPage(); }
        void QuietPage()
        {
            Get<StackPanel>("QuietPrograms").Visibility = Show(quietMode == "programs"); Get<WrapPanel>("QuietRunning").Children.Clear(); StackPanel p = Get<StackPanel>("QuietList"); p.Children.Clear();
            foreach (string one in quietList) { string n = one; DockPanel d = new DockPanel { Margin = new Thickness(0, 0, 0, 8) }; Button gone = Small("Remove", "Remove " + n, 6); gone.Click += delegate { QuietKeep(quietList.Where(x => x != n)); }; DockPanel.SetDock(gone, Dock.Right); d.Children.Add(gone); d.Children.Add(new TextBlock { Text = n, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis }); p.Children.Add(d); }
            if (quietList.Length == 0) { TextBlock t = Words("None yet. Add a game or another program.", "Dim", null); t.Margin = new Thickness(0, 0, 0, 8); p.Children.Add(t); }
        }
    }
}
