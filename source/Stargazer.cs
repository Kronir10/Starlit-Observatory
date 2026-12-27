// Starlit Observatory - Stargazer, the desktop widget.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Shapes;
using System.Windows.Threading;
using Microsoft.Win32;

namespace Observatory
{
    static class Desk
    {
        [StructLayout(LayoutKind.Sequential)] public struct Pos { public IntPtr Window, After; public int X, Y, W, H; public uint Flags; }
        [StructLayout(LayoutKind.Sequential)] struct Accent { public int State, Flags; public uint Color; public int Animation; }
        [StructLayout(LayoutKind.Sequential)] struct AttributeData { public int Attribute; public IntPtr Data; public int Size; }
        public delegate void WinEvent(IntPtr hook, uint what, IntPtr h, int a, int b, uint thread, uint time);
        [DllImport("user32.dll")] static extern int SetWindowCompositionAttribute(IntPtr h, ref AttributeData d);
        [DllImport("user32.dll")] public static extern bool GetWindowRect(IntPtr h, out Wallpaper.Box r);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] public static extern int GetWindowLong(IntPtr h, int i);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongW")] public static extern int SetWindowLong(IntPtr h, int i, int v);
        [DllImport("user32.dll")] public static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int w, int hh, uint flags);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr h, uint what);
        [DllImport("user32.dll")] static extern IntPtr GetTopWindow(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr h, StringBuilder s, int max);
        [StructLayout(LayoutKind.Sequential)] public struct Dot { public int X, Y; }
        [DllImport("user32.dll")] public static extern bool GetCursorPos(out Dot p);
        [DllImport("user32.dll")] public static extern IntPtr MonitorFromRect(ref Wallpaper.Box r, uint flags);
        [DllImport("user32.dll")] public static extern IntPtr SetWinEventHook(uint from, uint to, IntPtr module, WinEvent call, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] public static extern bool UnhookWinEvent(IntPtr hook);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)] struct MonitorInfo { public int Size; public Wallpaper.Box Area, Work; public uint Flags; [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] public string Name; }
        delegate bool EachMonitor(IntPtr monitor, IntPtr dc, IntPtr box, IntPtr data);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo i);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, EachMonitor each, IntPtr data);
        public class Screen { public string Name; public Rect Area, Work; }
        static Rect Of(Wallpaper.Box b) { return new Rect(b.Left, b.Top, Math.Max(1, b.Right - b.Left), Math.Max(1, b.Bottom - b.Top)); }
        static Screen About(IntPtr monitor) { MonitorInfo i = new MonitorInfo(); i.Size = Marshal.SizeOf(typeof(MonitorInfo)); return monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref i) ? new Screen { Name = i.Name, Area = Of(i.Area), Work = Of(i.Work) } : null; }
        public static Screen ScreenAt(Rect r) { Wallpaper.Box b = new Wallpaper.Box { Left = (int)r.Left, Top = (int)r.Top, Right = (int)r.Right, Bottom = (int)r.Bottom }; return About(MonitorFromRect(ref b, 2)); }
        public static Screen ScreenNamed(string name) { Screen found = null; EachMonitor each = delegate(IntPtr m, IntPtr dc, IntPtr box, IntPtr data) { Screen s = About(m); if (s != null && s.Name == name) found = s; return found == null; }; EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, each, IntPtr.Zero); GC.KeepAlive(each); return found; }

        public static void SetAccent(IntPtr h, int state, byte alpha, Color c)
        {
            Accent a = new Accent { State = state, Color = (uint)(alpha << 24 | c.B << 16 | c.G << 8 | c.R) }; IntPtr p = Marshal.AllocHGlobal(16);
            try { Marshal.StructureToPtr(a, p, false); AttributeData d = new AttributeData { Attribute = 19, Data = p, Size = 16 }; SetWindowCompositionAttribute(h, ref d); } catch (EntryPointNotFoundException) { } finally { Marshal.FreeHGlobal(p); }
        }
        // The window Stargazer should sit directly in front of: the desktop. "Show desktop" (Win+D) lifts the desktop above everything else, so the place moves.
        // Returns false when it is already there.
        public static bool PlaceFor(IntPtr mine, out IntPtr after)
        {
            after = IntPtr.Zero; IntPtr before = IntPtr.Zero, h = GetTopWindow(IntPtr.Zero); Wallpaper.Box me, r; if (!GetWindowRect(mine, out me)) return false; StringBuilder s = new StringBuilder(64);
            for (int i = 0; h != IntPtr.Zero && i < 5000; i++, h = GetWindow(h, 2))
            {
                if (IsWindowVisible(h) && h != mine) { s.Length = 0; GetClassName(h, s, 64); string c = s.ToString(); if ((c == "Progman" || c == "WorkerW") && GetWindowRect(h, out r) && r.Left < me.Right && r.Right > me.Left && r.Top < me.Bottom && r.Bottom > me.Top) { after = before; return before != mine && before != IntPtr.Zero; } }
                before = h;
            }
            return false;
        }
    }

    public class Stargazer
    {
        const double Wide = 280, Spill = 100;
        readonly StarOptions options; readonly ResourceDictionary look; readonly Func<Palette> palette; readonly Func<bool> glass; readonly Action open, writes;
        Window window; IntPtr handle; Border picture, layer, tint; StackPanel body; BlurEffect blur; Wallpaper paper; string paperMark = ""; byte[] paperCache; int shrink = 1; DateTime paperRead, paperChecked; bool windowsBlur, closing, placing, refit; int taskbarMade; IntPtr hook, hookToo; Desk.WinEvent heard; readonly DispatcherTimer watch = new DispatcherTimer(DispatcherPriority.Background); int looks;
        readonly Dictionary<string, FrameworkElement> parts = new Dictionary<string, FrameworkElement>(); readonly DispatcherTimer clock = new DispatcherTimer(DispatcherPriority.Background); TextBlock time, date, sky, degrees, feels, wind, down, up, read, write, total, first, firstSize, clockSpeed, memory, heat; readonly TextBlock[] sysText = new TextBlock[4]; readonly CometBar[] sysBar = new CometBar[4]; Rectangle topLine; Border edges; FaintStars dust; Horizon horizon; readonly TranslateTransform sway = new TranslateTransform(); StackPanel driveRows, topRows, serverRows; Button go; FrameworkElement drivePart, topPart; Reading last; Dictionary<string, double> free = new Dictionary<string, double>(), size = new Dictionary<string, double>(); Dictionary<string, string> labels = new Dictionary<string, string>(); DateTime drivesRead;
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int RegisterWindowMessage(string s);

        public Stargazer(StarOptions o, ResourceDictionary shared, Func<Palette> colors, Func<bool> isGlass, Action openHub, Action openWrites)
        { options = o; look = shared; palette = colors; glass = isGlass; open = openHub; writes = openWrites; near.Tick += delegate { Near(); }; clock.Tick += delegate { Tick(); }; heard = delegate { if (handle != IntPtr.Zero && (!options.Top || !OnTop)) Settle(); Look(); looks = 12; watch.Start(); }; watch.Interval = TimeSpan.FromMilliseconds(100); watch.Tick += delegate { if (handle == IntPtr.Zero) { refit = false; watch.Stop(); return; } if (refit || !options.Top || !OnTop) Settle(); if (looks % 3 == 0) Look(); if (--looks <= 0) { refit = false; watch.Stop(); } }; rest.Tick += delegate { rest.Stop(); Doze(); }; }        // Win+D moves the desktop a moment after it tells us, so keep looking for a second
        public bool Visible { get { return window != null; } }
        public Window Window { get { return window; } }

        // ---- the window
        public void Show()
        {
            if (window != null) return; closing = false; windowsBlur = glass() && options.Moving; Build();
            window = new Window { Title = "Stargazer", Width = Wide, SizeToContent = SizeToContent.Height, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, ShowActivated = false, WindowStartupLocation = WindowStartupLocation.Manual, UseLayoutRounding = true, Left = -10000, Top = -10000, FontSize = 14, AllowsTransparency = !windowsBlur, Background = Brushes.Transparent };
            window.Resources.MergedDictionaries.Add(look); window.SetResourceReference(Control.FontFamilyProperty, "UiFont"); window.SetResourceReference(Control.ForegroundProperty, "Text"); window.Content = Frame(); ContextMenu menu = window.ContextMenu = new ContextMenu(); window.ContextMenuOpening += delegate { string on = Under(); menu.Items.Clear(); if (Menu != null) Menu(menu, on); if (Front != null) Front(); }; Window mine = window;
            window.DpiChanged += delegate { mine.Dispatcher.BeginInvoke(new Action(delegate { Hub.Afresh(mine); }), DispatcherPriority.Loaded); };
            window.SourceInitialized += delegate { Ready(mine); }; window.LocationChanged += delegate { Follow(); }; window.SizeChanged += delegate { Fit(); Follow(); };
            window.MouseLeftButtonDown += delegate(object s, MouseButtonEventArgs e) { if (e.ClickCount == 2 && pressed == null) { if (DateTime.UtcNow - foldedAt > TimeSpan.FromMilliseconds(700)) { string on = Under(); if (OpenAt != null) OpenAt(on); else open(); } return; } if (options.Locked || handle == IntPtr.Zero) return; Desk.GetCursorPos(out grab); Rect r = OnScreen(); grabX = (grab.X - r.X) / r.Width; grabY = (grab.Y - r.Y) / r.Height; mine.CaptureMouse(); };
            window.MouseMove += delegate { if (mine.IsMouseCaptured) Drag(); }; window.MouseLeftButtonUp += delegate { string on = pressed; pressed = null; bool moved = dragging; if (mine.IsMouseCaptured) { Drag(); moved |= dragging; mine.ReleaseMouseCapture(); } Desk.Dot c; Desk.GetCursorPos(out c); if (on != null && !moved && Math.Abs(c.X - grab.X) < 6 && Math.Abs(c.Y - grab.Y) < 6) Fold(on); }; window.LostMouseCapture += delegate { if (!dragging) return; dragging = false; Remember(); Settle(); };
            window.MouseEnter += delegate { Wake(); }; window.MouseLeave += delegate { if (options.Hover) { rest.Interval = TimeSpan.FromMilliseconds(700); rest.Stop(); rest.Start(); } };
            window.Closed += delegate { if (window == mine) { Drop(); if (!closing) Again(); } }; window.Show(); Place(); Refresh(); Tick(); clock.Start(); Hovering();
        }
        void Again() { DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) }; t.Tick += delegate { t.Stop(); if ((Wanted == null || Wanted()) && window == null) Show(); }; t.Start(); }        // Windows took the window away, for example when Explorer restarted
        void Drop() { dragging = asleep = covered = net.Still = refit = false; near.Stop(); rest.Stop(); window = null; handle = IntPtr.Zero; clock.Stop(); paper = null; paperCache = null; if (hook != IntPtr.Zero) { Desk.UnhookWinEvent(hook); hook = IntPtr.Zero; } if (hookToo != IntPtr.Zero) { Desk.UnhookWinEvent(hookToo); hookToo = IntPtr.Zero; } watch.Stop(); }
        public void Hide() { if (window == null) return; closing = true; Window w = window; Drop(); w.Close(); }
        public void Rebuild() { if (window == null) return; Hide(); Show(); }
        void Ready(Window w)
        {
            HwndSource s = (HwndSource)PresentationSource.FromVisual(w); handle = s.Handle; if (windowsBlur) s.CompositionTarget.BackgroundColor = Colors.Transparent; s.AddHook(Hook); taskbarMade = RegisterWindowMessage("TaskbarCreated");
            Desk.SetWindowLong(handle, -20, Desk.GetWindowLong(handle, -20) | 0x80 | 0x08000000); Stance();        // not in Alt+Tab, never takes the focus
            hook = Desk.SetWinEventHook(3, 3, IntPtr.Zero, heard, 0, 0, 0); hookToo = Desk.SetWinEventHook(0x16, 0x17, IntPtr.Zero, heard, 0, 0, 0);        // another window came to the front; a window was minimized or brought back
        }
        // ---- on top of other windows, and letting clicks through
        [DllImport("user32.dll")] static extern bool SetLayeredWindowAttributes(IntPtr h, uint key, byte alpha, uint flags);
        public void Stance()        // after one of the two was changed
        {
            if (handle == IntPtr.Zero) return; int had = Desk.GetWindowLong(handle, -20), now = options.Ghost ? had | 0x20 : had & ~0x20; if (windowsBlur) now = options.Ghost ? now | 0x80000 : now & ~0x80000; if (now != had) { Desk.SetWindowLong(handle, -20, now); if (windowsBlur && options.Ghost) SetLayeredWindowAttributes(handle, 0, 255, 2); }        // Windows only lets clicks through a layered window
            Settle(); Hovering();
        }
        bool OnTop { get { return (Desk.GetWindowLong(handle, -20) & 8) != 0; } }
        void Lift(int to) { placing = true; try { Desk.SetWindowPos(handle, new IntPtr(to), 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x200); } finally { placing = false; } }
        readonly DispatcherTimer near = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(250) };
        void Near() { if (window == null || !options.Hover || !options.Ghost) { near.Stop(); return; } if (MouseIsHere()) Wake(); else if (!asleep && !rest.IsEnabled) { rest.Interval = TimeSpan.FromMilliseconds(700); rest.Start(); } }        // a window that lets clicks through isn't told about the mouse
        bool MouseIsHere() { if (!options.Ghost) return window.IsMouseOver; Desk.Dot c; return Desk.GetCursorPos(out c) && OnScreen().Contains(new Point(c.X, c.Y)); }

        // ---- paused while other windows cover all of it
        bool covered; public bool Covered { get { return covered; } } public event Action CoverChanged;
        void UpdateNetStill() { net.Still = covered || asleep; }
        void Look() { if (window == null || handle == IntPtr.Zero) return; bool c = Sight.Covered(handle); if (c == covered) return; covered = c; UpdateNetStill(); if (!c && !asleep) { net.InvalidateVisual(); Tick(); } if (CoverChanged != null) CoverChanged(); }
        IntPtr Hook(IntPtr h, int m, IntPtr w, IntPtr l, ref bool done)
        {
            if (m == 0x46 && !placing && !options.Top) { Desk.Pos p = (Desk.Pos)Marshal.PtrToStructure(l, typeof(Desk.Pos)); if ((p.Flags & 4) == 0) { p.After = new IntPtr(1); p.Flags |= 0x200; Marshal.StructureToPtr(p, l, false); } }      // stays behind other windows
            else if (m == taskbarMade && m != 0) window.Dispatcher.BeginInvoke(new Action(Rebuild));
            else if (m == 0x7E || m == 0x2E0) window.Dispatcher.BeginInvoke(new Action(delegate { paper = null; paperCache = null; refit = true; Settle(); Follow(); looks = 30; watch.Start(); }));        // the resolution, the monitors or the scaling changed; Windows moves things around for a few seconds after that
            return IntPtr.Zero;
        }
        Desk.Dot grab; double grabX, grabY;
        void Drag()        // worked out from the mouse every time, or it would stay stuck to the edge
        {
            Desk.Dot c; Desk.GetCursorPos(out c); if (handle == IntPtr.Zero || !dragging && Math.Abs(c.X - grab.X) < 4 && Math.Abs(c.Y - grab.Y) < 4) return; dragging = true; Rect at = OnScreen(), to = new Rect(Math.Round(c.X - grabX * at.Width), Math.Round(c.Y - grabY * at.Height), at.Width, at.Height);
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) { Desk.Screen on = Desk.ScreenAt(to); if (on != null) to = Spot.Snap(to, on.Work, 14 * Scaling(), Walls(to, on.Area)); } if (to.X != at.X || to.Y != at.Y) Desk.SetWindowPos(handle, IntPtr.Zero, (int)to.X, (int)to.Y, 0, 0, 0x1 | 0x4 | 0x10);
        }
        static bool Empty(double x, double y, double w, double h) { Wallpaper.Box b = new Wallpaper.Box { Left = (int)x, Top = (int)y, Right = (int)(x + w), Bottom = (int)(y + h) }; return Desk.MonitorFromRect(ref b, 0) == IntPtr.Zero; }
        static string Walls(Rect r, Rect a) { return (Empty(a.Left - 20, r.Y, 10, r.Height) ? "L" : "") + (Empty(a.Right + 10, r.Y, 10, r.Height) ? "R" : "") + (Empty(r.X, a.Top - 20, r.Width, 10) ? "T" : "") + (Empty(r.X, a.Bottom + 10, r.Width, 10) ? "B" : ""); }
        void Settle() { if (handle == IntPtr.Zero) return; Fit(); if (options.Top) { if (!OnTop) Lift(-1); return; } if (OnTop) { Lift(-2); Lift(1); } IntPtr after; if (!Desk.PlaceFor(handle, out after)) return; placing = true; try { Desk.SetWindowPos(handle, after, 0, 0, 0, 0, 0x1 | 0x2 | 0x10 | 0x200); } finally { placing = false; } }
        Rect OnScreen() { Wallpaper.Box b; Desk.GetWindowRect(handle, out b); return new Rect(b.Left, b.Top, Math.Max(1, b.Right - b.Left), Math.Max(1, b.Bottom - b.Top)); }
        void Place()
        {
            string saved = Settings.Get("stargazer.place", ""); home = Spot.Read(saved); if (home != null) { Fit(); Settle(); return; }
            string[] p = saved.Split(','); int x, y; Rect r = OnScreen(); Wallpaper.Box b; Desk.Screen on;        // a place saved by an earlier version has no screen with it
            if (p.Length == 2 && int.TryParse(p[0], out x) && int.TryParse(p[1], out y)) { b = new Wallpaper.Box { Left = x + 20, Top = y, Right = x + (int)Math.Max(40, r.Width - 20), Bottom = y + 40 }; if (Desk.MonitorFromRect(ref b, 0) != IntPtr.Zero) { Desk.SetWindowPos(handle, IntPtr.Zero, x, y, 0, 0, 0x1 | 0x4 | 0x10); Remember(); Grow(100); Settle(); return; } }
            on = Desk.ScreenAt(new Rect(0, 0, 1, 1)); Desk.SetWindowPos(handle, IntPtr.Zero, (int)(on.Work.Right - r.Width - 24 * Scaling()), (int)(on.Work.Top + 24 * Scaling()), 0, 0, 0x1 | 0x4 | 0x10); Remember(); Grow(100); Settle();
        }
        // Another text size. Its width is part of the place that is remembered, so it follows a change of resolution like everything else. The side nearer to the edge of the screen stays where it is.
        public void Resize(int size) { int was = options.Size; if (size == was) return; options.Size = size; options.Save(); if (window != null) Grow(was); else { home = Spot.Read(Settings.Get("stargazer.place", "")); if (home != null) { Widen(was); Settings.Set("stargazer.place", home.ToString()); } } }
        void Grow(int was) { if (home == null || options.Size == was) return; Widen(was); Settings.Set("stargazer.place", home.ToString()); Fit(); Follow(); Peek(); }
        void Widen(int was) { double wide = home.Wide * options.Size / was; if (home.X - home.Area.Left > home.Area.Right - home.X - home.Wide) home.X += home.Wide - wide; home.Wide = wide; }
        Spot home; double zoom = 1; bool dragging; DateTime scaledSince; readonly ScaleTransform size2 = new ScaleTransform(1, 1);
        double Scaling() { PresentationSource s = window == null ? null : PresentationSource.FromVisual(window); return s == null || s.CompositionTarget == null ? 1 : s.CompositionTarget.TransformToDevice.M11; }
        void Fit()        // cheap when nothing changed, so it is simply asked often
        {
            if (home == null || handle == IntPtr.Zero || dragging) return; Desk.Screen on = Desk.ScreenNamed(home.Screen) ?? Desk.ScreenAt(new Rect(home.X, home.Y, home.Wide, 40)); if (on == null) return; double scaling = Scaling();
            if (home.SameSize(on.Area) && Math.Abs(scaling - home.Scaling) > 0.01) { if (scaledSince == DateTime.MinValue) scaledSince = DateTime.UtcNow; else if (DateTime.UtcNow - scaledSince > TimeSpan.FromSeconds(10)) { home.Wide *= scaling / home.Scaling; home.Scaling = scaling; Settings.Set("stargazer.place", home.ToString()); scaledSince = DateTime.MinValue; } }        // a new scaling that stays was chosen in Windows' settings; one that passes comes with a change of resolution
            else scaledSince = DateTime.MinValue;
            Rect to = home.On(on.Area); double z = to.Width / (Wide * scaling); if (Math.Abs(z - zoom) > 0.002 || Math.Abs(window.Width - Wide * zoom) > 0.5) { zoom = z; size2.ScaleX = size2.ScaleY = z; window.Width = Wide * z; paper = null; Window mine = window; mine.Dispatcher.BeginInvoke(new Action(delegate { Hub.Afresh(mine); }), DispatcherPriority.Loaded); }        // drawn again, so thin lines are sharp at the new size
            Rect at = OnScreen(); to = home.Held(to, on.Work, at.Width, at.Height);
            if (home.Edges.Length > 0 && (Math.Abs(at.X - to.X) > 0.5 || Math.Abs(at.Y - to.Y) > 0.5) || Math.Abs(at.X - to.X) > 1 || Math.Abs(at.Y - to.Y) > 1) { Desk.SetWindowPos(handle, IntPtr.Zero, (int)to.X, (int)to.Y, 0, 0, 0x1 | 0x4 | 0x10); Follow(); }
        }
        void Remember() { if (handle == IntPtr.Zero) return; Rect r = OnScreen(); Desk.Screen on = Desk.ScreenAt(r); if (on == null) return; home = new Spot { Screen = on.Name, Area = on.Area, X = r.X, Y = r.Y, Wide = r.Width, Scaling = Scaling(), Edges = Spot.EdgesOf(r, on.Work) }; Settings.Set("stargazer.place", home.ToString()); }
        // Hub fills the menu; it is told which section the mouse is on, or "".
        public Action<ContextMenu, string> Menu; public Action<string> OpenAt; public Func<bool> Wanted;
        string Under() { return options.Order.FirstOrDefault(k => options.On.Contains(k) && parts.ContainsKey(k) && parts[k].IsMouseOver) ?? ""; }
        public void FoldAll() { bool all = AnyOpen(); options.Folded = new HashSet<string>(StarOptions.Keys.Where(k => all && StarOptions.CanFold(k))); Folded(); }
        // ---- folding: a click on a heading leaves only the heading, with the one figure that matters most
        class Head { public StackPanel Inside; public TextBlock Note; public System.Windows.Shapes.Path Arrow; public FrameworkElement Bar, Whole, Mark, Thread, Under, Row; } readonly Dictionary<string, Head> heads = new Dictionary<string, Head>(); string pressed;
        DateTime foldedAt; public bool AnyOpen() { return options.On.Any(k => StarOptions.CanFold(k) && options.Open(k)); }
        void Fold(string key) { foldedAt = DateTime.UtcNow; if (!options.Folded.Remove(key)) options.Folded.Add(key); Folded(); }
        void Folded() { options.Save(); Heads(); if (Changed != null) Changed(); }
        void Heads()
        {
            foreach (KeyValuePair<string, Head> x in heads)
            {
                Head h = x.Value; bool f = options.Folded.Contains(x.Key); Visibility v = f ? Visibility.Collapsed : Visibility.Visible; if (h.Inside.Visibility != v) h.Inside.Visibility = v; h.Arrow.Visibility = f || h.Bar.IsMouseOver ? Visibility.Visible : Visibility.Hidden; h.Arrow.RenderTransform = f ? Side : Transform.Identity; Thickness gap = new Thickness(h.Arrow.Visibility == Visibility.Visible ? 8 : -8, 0, 0, 0); if (h.Thread.Margin != gap) h.Thread.Margin = gap;        // the line makes room for the arrow

                Say2(h.Note, f ? Short(x.Key) : x.Key == "drives" ? drivePart.IsMouseOver ? "read / write" : "free space" : x.Key == "servers" && servers.Count > 0 && h.Whole.IsMouseOver ? "response time" : "");
                Visibility said = h.Note.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed; if (h.Note.Visibility != said) h.Note.Visibility = said;
            }
        }
        static readonly Transform Side = new RotateTransform(-90, 4, 2.5);
        string Short(string key) { return key == "weather" ? degrees.Text : key == "system" ? "Processor " + sysText[0].Text : key == "network" ? "\u2193 " + down.Text + "   \u2191 " + up.Text : key == "drives" ? last == null ? "" : Rate(last.DiskRead + last.DiskWrite) : key == "writes" ? total.Text : key == "servers" ? ServersShort() : ""; }
        public event Action Changed; public Action Front;        // Front: takes the focus just before the menu opens. Stargazer itself never has it, and without it the menu would stay open when you click elsewhere

        // ---- hidden until the mouse is over it. The window stays where it is, empty but not quite: one part in 255 of black, which nobody can see, still tells Windows that the mouse is on it.
        Grid frame; bool asleep; public bool Asleep { get { return asleep; } } readonly DispatcherTimer rest = new DispatcherTimer();
        public void Hovering()        // after the choice changed, or when Stargazer appears: shown for a moment, so you know where it is
        {
            if (window == null) return; Wake(); if (!options.Hover) { window.Background = Brushes.Transparent; return; } window.Background = options.Ghost ? Brushes.Transparent : new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)); if (options.Ghost) near.Start(); rest.Interval = TimeSpan.FromSeconds(3); rest.Start();
        }
        void Peek() { if (window != null && options.Hover && !waking) Hovering(); } bool waking;        // a change you make in the app is shown, even while Stargazer is hidden
        void Fade(double to, int time, Action after) { DoubleAnimation a = new DoubleAnimation(to, TimeSpan.FromMilliseconds(SystemParameters.ClientAreaAnimation ? time : 1)); Grid mine = frame; if (after != null) a.Completed += delegate { if (frame == mine) after(); }; frame.BeginAnimation(UIElement.OpacityProperty, a); }
        void Wake() { rest.Stop(); if (window == null || !asleep) return; asleep = false; UpdateNetStill(); frame.Visibility = Visibility.Visible; if (windowsBlur) { waking = true; try { Refresh(); } finally { waking = false; } } if (!covered) net.InvalidateVisual(); if (last != null) Take(last); Tick(); Fade(1, 130, null); if (CoverChanged != null) CoverChanged(); }
        void Doze()
        {
            if (window == null || !options.Hover || asleep) return; if (MouseIsHere() || dragging || window.ContextMenu.IsOpen) { rest.Interval = TimeSpan.FromMilliseconds(700); rest.Start(); return; }
            asleep = true; UpdateNetStill(); Fade(0, 260, delegate { if (!asleep || window == null) return; frame.Visibility = Visibility.Hidden; if (windowsBlur) Desk.SetAccent(handle, 2, 0, Frost); }); if (CoverChanged != null) CoverChanged();
        }

        // ---- the background
        Grid Frame()
        {
            zoom = 1; size2.ScaleX = size2.ScaleY = 1; Grid g = frame = new Grid { ClipToBounds = true, LayoutTransform = size2 }; blur = new BlurEffect { KernelType = KernelType.Gaussian, RenderingBias = RenderingBias.Performance }; picture = new Border { Margin = new Thickness(-Spill), Effect = blur }; layer = new Border { Child = picture, ClipToBounds = true, CacheMode = new BitmapCache(), Visibility = Visibility.Collapsed };        // kept as a finished picture, so the clock doesn't redo the blur
            tint = new Border(); Border edge = new Border { BorderThickness = new Thickness(1, 0, 1, 1), IsHitTestVisible = false }; edges = edge; edge.SetResourceReference(Border.BorderBrushProperty, "Edge"); Rectangle top = new Rectangle { Height = 3, VerticalAlignment = VerticalAlignment.Top }; top.SetResourceReference(Shape.FillProperty, "TopLine"); topLine = top; dust = new FaintStars { IsHitTestVisible = false }; horizon = new Horizon { IsHitTestVisible = false, RenderTransform = sway };
            body = new StackPanel { Margin = new Thickness(18, 15, 18, 18) }; foreach (UIElement e in new UIElement[] { layer, tint, dust, horizon, body, edge, top }) g.Children.Add(e); Night(); Arrange(); return g;
        }
        void Night()        // the horizon and constellation lines, or the plain lines of Light and Dark
        {
            bool on = palette().Look.On; Visibility yes = on ? Visibility.Visible : Visibility.Collapsed, no = on ? Visibility.Collapsed : Visibility.Visible; topLine.Visibility = no; dust.Visibility = horizon.Visibility = yes; edges.BorderThickness = new Thickness(1, on ? 1 : 0, 1, 1);
            foreach (Head h in heads.Values) { h.Mark.Visibility = h.Thread.Visibility = yes; h.Under.Visibility = no; h.Row.Margin = new Thickness(0, 0, 0, on ? 5 : 0); } Drift(DateTime.Now);
        }
        static readonly Color Frost = Color.FromRgb(20, 28, 58);
        public void Refresh()        // after a change of theme, opacity or wallpaper choice
        {
            if (window == null) return; if ((glass() && options.Moving) != windowsBlur) { Rebuild(); return; } Palette p = palette(); Night(); bool g = glass(); double amount = g ? options.Frost : options.Solid; Color c;
            if (g) { c = Frost; c.A = (byte)Math.Max(1, amount * 0.0078 * 255); } else { c = Themes.ParseColor(p.Colors[0, 1]); c.A = (byte)Math.Max(1, amount * 2.55); }
            if (windowsBlur) { tint.Background = Brushes.Transparent; Desk.SetAccent(handle, amount < 1 ? 2 : 4, (byte)(amount < 1 ? 0 : c.A), Frost); } else tint.Background = new SolidColorBrush(c);
            layer.Visibility = g && !windowsBlur && amount >= 1 ? Visibility.Visible : Visibility.Collapsed; if (layer.Visibility != Visibility.Visible && paper != null) { paper = null; picture.Background = null; paperMark = ""; paperCache = null; TidySoon(); }        // the wallpaper takes memory, so it is only held while it is shown
            layer.Opacity = Math.Min(1, amount / 6); blur.Radius = amount * 0.9; int s0 = blur.Radius < 6 ? 1 : blur.Radius < 16 ? 2 : 4; if (s0 != shrink) { shrink = s0; paper = null; } Follow();
            DropShadowEffect s = null; if (amount < 70) { s = new DropShadowEffect { ShadowDepth = 0, BlurRadius = 7, Opacity = 0.95, Color = p.IsDark ? Colors.Black : Colors.White }; s.Freeze(); } body.Effect = s; dust.Opacity = Math.Min(1, amount / 50);        // over a clear background they would only look like specks on the wallpaper
            if (amount < 50) window.Resources["TextDim"] = look["Text"]; else window.Resources.Remove("TextDim");        // gray text gets lost on a wallpaper
            Peek();
        }
        void Follow()
        {
            if (handle == IntPtr.Zero || layer == null || layer.Visibility != Visibility.Visible || window.ActualWidth <= 0) return; Rect r = OnScreen(); Point middle = new Point(r.X + r.Width / 2, r.Y + r.Height / 2);
            if (paper == null || !paper.Monitor.Contains(middle) && DateTime.UtcNow - paperRead > TimeSpan.FromSeconds(1)) { paperRead = DateTime.UtcNow; paper = Wallpaper.Under(r, shrink); TidySoon(); }
            if (paper.Picture == null) { picture.Background = new SolidColorBrush(paper.Back); return; } double scale = r.Width / Wide; r.Inflate(Spill * scale, Spill * scale); Rect view = paper.Behind(r); ImageBrush image = picture.Background as ImageBrush;
            if (image == null || image.ImageSource != paper.Picture) { image = new ImageBrush(paper.Picture) { Stretch = Stretch.Fill, TileMode = paper.Fit == 1 ? TileMode.Tile : TileMode.None }; picture.Background = image; layer.Background = new SolidColorBrush(paper.Back); }
            if (paper.Fit == 1) { image.ViewportUnits = BrushMappingMode.RelativeToBoundingBox; image.Viewport = new Rect(-view.X / view.Width, -view.Y / view.Height, 1 / view.Width, 1 / view.Height); } else image.Viewbox = view;
        }
        // Pictures that are no longer shown keep their memory until .NET next tidies up, which can take very long in an app this quiet.
        DispatcherTimer tidy; public void TidySoon() { if (tidy == null) { tidy = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(4) }; tidy.Tick += delegate { tidy.Stop(); System.Threading.ThreadPool.QueueUserWorkItem(delegate { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); }); }; } tidy.Stop(); tidy.Start(); }
        static bool SameBytes(byte[] a, byte[] b)
        {
            if (a == b) return true; if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false; return true;
        }
        void NewPaper()
        {
            if (layer.Visibility != Visibility.Visible || DateTime.UtcNow - paperChecked < TimeSpan.FromSeconds(5)) return; paperChecked = DateTime.UtcNow;
            try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(@"Control Panel\Desktop")) { byte[] t = k.GetValue("TranscodedImageCache") as byte[]; string mark = k.GetValue("WallPaper") + "|" + k.GetValue("WallpaperStyle"); if (paperMark != "" && (mark != paperMark || !SameBytes(t, paperCache))) { paper = null; Follow(); } paperMark = mark; paperCache = t; } } catch { }
        }

        // ---- the sections
        static TextBlock Text(string s, double size, string color) { TextBlock t = new TextBlock { Text = s, FontSize = size, TextTrimming = TextTrimming.CharacterEllipsis }; t.SetResourceReference(TextBlock.ForegroundProperty, color); return t; }
        static FrameworkElement Row(TextBlock left, TextBlock right, double above) { DockPanel d = new DockPanel { Margin = new Thickness(0, above, 0, 0) }; if (right != null) { right.Margin = new Thickness(10, 0, 0, 0); DockPanel.SetDock(right, Dock.Right); d.Children.Add(right); } d.Children.Add(left); return d; }
        StackPanel Section(string key, string title)        // gives back the part below the heading
        {
            StackPanel p = new StackPanel { Background = Brushes.Transparent }, inside = new StackPanel(), left = new StackPanel { Orientation = Orientation.Horizontal }; TextBlock note = Text("", 12.5, "TextDim"); note.Margin = new Thickness(10, 0, 0, 0);
            System.Windows.Shapes.Path arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0 L4,4 L8,0"), StrokeThickness = 1.5, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round, Margin = new Thickness(7, 1, 0, 0), Width = 9, Height = 6, VerticalAlignment = VerticalAlignment.Center, Visibility = Visibility.Hidden }; arrow.SetResourceReference(Shape.StrokeProperty, "Heading"); Constellation mark = new Constellation { Mark = true, Width = 9, Height = 9, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center }, thread = new Constellation { Height = 3, VerticalAlignment = VerticalAlignment.Center }; left.Children.Add(mark); left.Children.Add(Text(title, 12.5, "Heading")); left.Children.Add(arrow);
            DockPanel top = new DockPanel(); DockPanel.SetDock(note, Dock.Right); top.Children.Add(note); DockPanel.SetDock(left, Dock.Left); top.Children.Add(left); top.Children.Add(thread); Rectangle l = new Rectangle { Height = 1, Margin = new Thickness(0, 4, 0, 3) }; l.SetResourceReference(Shape.FillProperty, "HeadingLine"); StackPanel bar = new StackPanel { Background = Brushes.Transparent, Cursor = Cursors.Hand }; bar.Children.Add(top); bar.Children.Add(l);
            bar.MouseLeftButtonDown += delegate { pressed = key; Desk.GetCursorPos(out grab); }; bar.MouseEnter += delegate { Heads(); }; bar.MouseLeave += delegate { Heads(); }; p.Children.Add(bar); p.Children.Add(inside); parts[key] = p; heads[key] = new Head { Inside = inside, Note = note, Arrow = arrow, Bar = bar, Whole = p, Mark = mark, Thread = thread, Under = l, Row = top }; return inside;
        }
        static FrameworkElement Bar(out CometBar bar) { return bar = new CometBar { Height = 3, Margin = new Thickness(0, 4, 0, 1) }; }
        static void Fill(CometBar bar, double share) { bar.Share = share; }
        static void Say2(TextBlock t, string s) { if (t.Text != s) t.Text = s; }

        void Build()
        {
            parts.Clear(); heads.Clear(); pressed = null; lines.Clear(); StackPanel p = new StackPanel(); time = Text("", 36, "Text"); time.Margin = new Thickness(0, -4, 0, 0); date = Text("", 14.5, "Heading"); p.Children.Add(time); p.Children.Add(date); parts["clock"] = p;
            p = Section("weather", "WEATHER"); sky = Text("", 14, "Text"); degrees = Text("", 14, "Text"); feels = Text("", 14, "TextDim"); wind = Text("", 14, "TextDim"); p.Children.Add(Row(sky, degrees, 2)); p.Children.Add(Row(feels, wind, 3));
            p = Section("system", "SYSTEM"); string[] n = { "Processor", "Memory", "Graphics load", "Graphics memory" }; for (int i = 0; i < 4; i++) { sysText[i] = Text("–", 14, "Text"); p.Children.Add(Row(Text(n[i], 14, "Text"), sysText[i], i == 0 ? 2 : 5)); p.Children.Add(Bar(out sysBar[i])); if (i < 3) { TextBlock more = Text("", 13, "TextDim"); more.VerticalAlignment = VerticalAlignment.Bottom; more.Margin = new Thickness(10, 0, 0, 0); DockPanel d = (DockPanel)sysText[i].Parent; d.Children.Remove(sysText[i]); sysText[i].Margin = new Thickness(10, 0, 0, 0); sysText[i].HorizontalAlignment = HorizontalAlignment.Right; Grid held = new Grid { MinWidth = 48 }; held.Children.Add(sysText[i]); DockPanel.SetDock(held, Dock.Right); d.Children.Insert(0, held); DockPanel.SetDock(more, Dock.Right); d.Children.Insert(1, more); if (i == 0) clockSpeed = more; else if (i == 1) memory = more; else heat = more; } }
            p = Section("network", "NETWORK"); down = Text("–", 14, "Text"); up = Text("–", 14, "Text"); p.Children.Add(Row(Text("Download", 14, "NetDown"), down, 2)); p.Children.Add(Row(Text("Upload", 14, "NetUp"), up, 3)); if (net.Parent != null) ((Panel)net.Parent).Children.Remove(net); p.Children.Add(net);
            p = Section("servers", "SERVERS"); serverRows = p; serverMark = null; parts["servers"].MouseEnter += delegate { ServerRows(); }; parts["servers"].MouseLeave += delegate { ServerRows(); };
            p = Section("drives", "DRIVES"); driveRows = new StackPanel(); p.Children.Add(driveRows); read = Text("–", 14, "TextDim"); write = Text("–", 14, "TextDim"); p.Children.Add(Row(Text("Read", 14, "TextDim"), read, 5)); p.Children.Add(Row(Text("Write", 14, "TextDim"), write, 3)); drivePart = parts["drives"]; drivePart.MouseEnter += delegate { DriveRows(); }; drivePart.MouseLeave += delegate { DriveRows(); };
            p = Section("top", "TOP PROCESSES"); topRows = new StackPanel(); p.Children.Add(topRows); topPart = parts["top"]; topPart.MouseEnter += delegate { TopRows(); }; topPart.MouseLeave += delegate { TopRows(); };
            p = Section("writes", "WRITE TRAILS"); total = Text("", 14, "Text"); first = Text("", 14, "TextDim"); firstSize = Text("", 14, "TextDim"); p.Children.Add(Row(Text("Counted today", 14, "Text"), total, 2)); p.Children.Add(Row(first, firstSize, 3)); go = new Button { Height = 28, FontSize = 13, Margin = new Thickness(0, 8, 0, 0), Focusable = false }; go.SetResourceReference(FrameworkElement.StyleProperty, "Btn"); go.Click += delegate { writes(); }; p.Children.Add(go); Heads();
        }
        public void Arrange()
        {
            if (body == null) return; Peek(); body.Children.Clear(); foreach (string k in options.Order) if (options.On.Contains(k)) { FrameworkElement e = parts[k]; e.Margin = new Thickness(0, body.Children.Count == 0 ? 0 : 16, 0, 0); body.Children.Add(e); }
            if (body.Children.Count == 0) body.Children.Add(Text("No sections chosen", 14, "TextDim"));
        }
        static readonly int[] Around = { 0, 0, 1, 0, 2, 1, 2, 2, 1, 2, 0, 2, -1, 1, -2, 0, -2, -1, -1, -2, 0, -2, 1, -1 };
        void Drift(DateTime t)        // in the OLED theme everything inside moves by a pixel or two every few minutes, so nothing lights the same spot all day
        {
            int i = palette().Oled ? (int)(t.TimeOfDay.TotalMinutes / 3) % (Around.Length / 2) : 0; double one = 1 / Math.Max(0.1, Scaling() * zoom), x = Around[i * 2] * one, y = Around[i * 2 + 1] * one; double above = palette().Look.On ? 26 : 15; sway.X = x; sway.Y = y; Thickness m = new Thickness(18 + x, above + y, 18 - x, 18 - y); if (body.Margin != m) body.Margin = m;
        }
        void Tick()
        {
            if (window == null) return; Look(); DateTime t = DateTime.Now; if (asleep || covered) { clock.Interval = TimeSpan.FromSeconds(1); return; } Say2(time, t.ToString("t")); Say2(date, t.ToString("dddd, ", CultureInfo.CurrentCulture) + t.ToString("M", CultureInfo.CurrentCulture)); NewPaper(); Drift(t); clock.Interval = TimeSpan.FromMilliseconds(1000 - DateTime.Now.Millisecond + 5);
        }
        static string Gb(double v) { return double.IsNaN(v) ? "–" : v >= 1024.0 * 1073741824 ? (v / 1073741824 / 1024).ToString("0.0") + " TB" : v >= 100.0 * 1073741824 ? (v / 1073741824).ToString("0") + " GB" : v >= 1073741824 ? (v / 1073741824).ToString("0.0") + " GB" : (v / 1048576).ToString("0") + " MB"; }
        static string Rate(double v) { return double.IsNaN(v) ? "–" : Say.Rate(v); }
        static string Percent(double v) { return double.IsNaN(v) ? "–" : v.ToString("0") + "%"; }

        readonly TwoLines net = new TwoLines { Height = 34, Margin = new Thickness(0, 7, 0, 0) }; Reading drawn;
        public void Take(Reading r)
        {
            if (r != drawn) { drawn = r; net.Add(r.Down, r.Up); } if (window == null) return; last = r; if (asleep || covered) return; Settle(); double m = r.MemoryUsed / r.MemoryTotal; Say2(sysText[0], Percent(r.Cpu)); Say2(sysText[1], Percent(m * 100)); Say2(clockSpeed, double.IsNaN(r.CpuGHz) ? "" : r.CpuGHz.ToString("0.00") + " GHz"); Say2(memory, double.IsNaN(m) ? "" : (r.MemoryUsed / 1073741824).ToString("0.0") + " / " + Math.Round(r.MemoryTotal / 1073741824).ToString("0") + " GB"); Say2(heat, double.IsNaN(r.Heat) ? "" : r.Heat.ToString("0") + " °C"); Say2(sysText[2], Percent(r.Gpu)); Say2(sysText[3], Gb(r.Vram)); Fill(sysBar[0], r.Cpu / 100); Fill(sysBar[1], m); Fill(sysBar[2], r.Gpu / 100); Fill(sysBar[3], r.Vram / r.VramTotal);
            Say2(down, Rate(r.Down)); Say2(up, Rate(r.Up)); Say2(read, Rate(r.DiskRead)); Say2(write, Rate(r.DiskWrite)); if (options.Open("drives")) { FreeSpace(); DriveRows(); } if (options.Open("top")) TopRows(); Heads();
        }
        bool looking;
        void FreeSpace()        // asked away from the window's own thread, because a sleeping drive can take seconds to answer
        {
            if (looking || DateTime.UtcNow - drivesRead < TimeSpan.FromSeconds(30)) return; looking = true; drivesRead = DateTime.UtcNow; Dispatcher d = window.Dispatcher;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate
            {
                Dictionary<string, double> f = new Dictionary<string, double>(), s = new Dictionary<string, double>(); Dictionary<string, string> l = new Dictionary<string, string>(); try { foreach (DriveInfo i in DriveInfo.GetDrives()) try { if (i.DriveType == DriveType.Fixed && i.IsReady) { string n = i.Name.Substring(0, 2).ToUpperInvariant(); f[n] = i.AvailableFreeSpace; s[n] = i.TotalSize; l[n] = i.VolumeLabel ?? ""; } } catch (IOException) { } catch (UnauthorizedAccessException) { } } catch (IOException) { }
                d.BeginInvoke(new Action(delegate { looking = false; free = f; size = s; labels = l; if (window != null) DriveRows(); }));
            });
        }
        class Line { public FrameworkElement All; public TextBlock Kind, Left, Right; public CometBar Bar; }
        readonly Dictionary<StackPanel, List<Line>> lines = new Dictionary<StackPanel, List<Line>>();
        void Rows(StackPanel p, List<string[]> want, bool bars)        // name, value, what stands before the name, and the share for its bar
        {
            List<Line> have; if (!lines.TryGetValue(p, out have)) lines[p] = have = new List<Line>();
            while (have.Count < want.Count) { Line n = new Line { Left = Text("", 14, "Text"), Right = Text("", 14, "Text") }; StackPanel s = new StackPanel { Margin = new Thickness(0, have.Count == 0 ? 2 : 3, 0, 0) }; DockPanel d = (DockPanel)Row(n.Left, n.Right, 0); s.Children.Add(d); n.Kind = Text("", 14, bars ? "Text" : "TextDim"); if (bars) { n.Kind.Margin = new Thickness(0, 0, 8, 0); n.Left.SetResourceReference(TextBlock.ForegroundProperty, "TextDim"); } else n.Kind.Width = 40; DockPanel.SetDock(n.Kind, Dock.Left); d.Children.Insert(0, n.Kind); if (bars) s.Children.Add(Bar(out n.Bar)); n.All = s; p.Children.Add(s); have.Add(n); }
            while (have.Count > want.Count) { p.Children.Remove(have[have.Count - 1].All); have.RemoveAt(have.Count - 1); }
            for (int i = 0; i < want.Count; i++) { Say2(have[i].Left, want[i][0]); Say2(have[i].Right, want[i][1]); Say2(have[i].Kind, want[i][2]); if (bars) Fill(have[i].Bar, double.Parse(want[i][3], CultureInfo.InvariantCulture)); }
        }
        void DriveRows()
        {
            if (window == null) return; bool over = drivePart.IsMouseOver; string label; Heads(); List<string[]> o = new List<string[]>();
            foreach (string n in free.Keys.OrderBy(k => k)) { double a, b, s = size[n]; string v = Gb(free[n]); if (over) v = last != null && last.DriveRead != null && last.DriveWrite != null ? (last.DriveRead.TryGetValue(n, out a) ? Rate(a) : "–") + " / " + (last.DriveWrite.TryGetValue(n, out b) ? Rate(b) : "–") : "…"; o.Add(new string[] { labels.TryGetValue(n, out label) ? label : "", v, n, (s > 0 ? 1 - free[n] / s : 0).ToString(CultureInfo.InvariantCulture) }); }
            Rows(driveRows, o, true);
        }
        void TopRows()        // the top one of each, or the top three while the mouse is over the section
        {
            if (window == null || last == null) return; int n = topPart.IsMouseOver ? 3 : 1; List<string[]> o = new List<string[]>();
            Action<string, List<Use>, Func<double, string>> add = delegate(string kind, List<Use> u, Func<double, string> say) { if (u == null) return; bool one = false; foreach (Use x in u.Take(n)) { o.Add(new string[] { x.App, say(x.Amount), one ? "" : kind }); one = true; } };
            add("CPU", last.TopCpu, v => v < 10 ? v.ToString("0.0") + "%" : v.ToString("0") + "%"); add("RAM", last.TopMemory, Gb); add("GPU", last.TopGraphics, Gb); Rows(topRows, o, false);
        }
        // ---- the servers: a line for each, and its buttons below it
        List<Server> servers = new List<Server>(); Action<Server, Launch> openFor; string serverMark; readonly List<TextBlock> serverText = new List<TextBlock>(); readonly List<FrameworkElement> serverLine = new List<FrameworkElement>();
        public bool Checking; public Func<Server, string> Past; public void Servers(List<Server> all, Action<Server, Launch> go) { servers = all; openFor = go; ServerRows(); }
        string ServersShort() { if (servers.Count == 0) return ""; List<Server> down = servers.Where(s => s.Down).ToList(); return down.Count > 1 ? down.Count + " down" : down.Count == 1 ? down[0].Name + " down" : servers.All(s => s.Known) ? servers.Count == 1 ? "Up" : "All up" : "…"; }
        void ServerRows()
        {
            if (window == null || covered) return; string mark = Observatory.Servers.Write(servers); bool over = parts["servers"].IsMouseOver;
            if (mark != serverMark)        // built again only when something about them was changed
            {
                serverMark = mark; serverText.Clear(); serverLine.Clear(); serverRows.Children.Clear(); if (servers.Count == 0) { TextBlock t = Text("Add one in the app", 14, "Text"); t.Margin = new Thickness(0, 2, 0, 0); serverRows.Children.Add(t); }
                foreach (Server one in servers)
                {
                    Server s = one; TextBlock state = Text("", 14, "TextDim"); serverText.Add(state); FrameworkElement line = Row(Text(s.Name, 14, "Text"), state, serverText.Count == 1 ? 2 : 8); ((Panel)line).Background = Brushes.Transparent; serverLine.Add(line); serverRows.Children.Add(line); if (s.Launches.Count == 0) continue; int wide = s.Launches.Count == 4 ? 2 : Math.Min(3, s.Launches.Count);
                    System.Windows.Controls.Primitives.UniformGrid g = new System.Windows.Controls.Primitives.UniformGrid { Columns = wide, Margin = new Thickness(-3, 4, -3, 0) }; foreach (Launch x in s.Launches) { Launch l = x; Button b = new Button { Content = new TextBlock { Text = l.Name, TextTrimming = TextTrimming.CharacterEllipsis }, Height = 28, FontSize = 13, Padding = new Thickness(6, 0, 6, 0), Margin = new Thickness(3, 0, 3, 4), Focusable = false, ToolTip = l.Name.Length > 14 ? l.Name : null }; b.SetResourceReference(FrameworkElement.StyleProperty, "Btn"); b.Click += delegate { openFor(s, l); }; g.Children.Add(b); } serverRows.Children.Add(g);
                }
            }
            for (int i = 0; i < serverText.Count; i++) { Server s = servers[i]; double ms = s.Known && !s.Down ? s.Doors.Max(d => d.Took) : double.NaN; string past = Past == null ? "" : Past(s); if (past.Length == 0) serverLine[i].ToolTip = null; else if (!past.Equals(serverLine[i].ToolTip)) serverLine[i].ToolTip = past; Say2(serverText[i], Checking ? "Checking…" : over && !double.IsNaN(ms) ? ms < 1 ? "under 1 ms" : ms.ToString("0") + " ms" : s.State); serverText[i].SetResourceReference(TextBlock.ForegroundProperty, s.Down ? "Bad" : s.Known ? "NetDown" : "TextDim"); } Heads();
        }
        public void Sky(Sky s, bool havePlace, bool failed) { if (window == null || covered) return; Say2(sky, s == null ? failed ? "The weather can't be reached" : havePlace ? "Asking for the weather…" : "Choose a place in the app" : s.Words); Say2(degrees, s == null ? "" : s.Degrees(s.Now)); Say2(feels, s == null || double.IsNaN(s.Feels) ? "" : "Feels like " + s.Degrees(s.Feels)); Say2(wind, s == null || double.IsNaN(s.Wind) ? "" : s.Breeze); feels.Visibility = wind.Visibility = s == null ? Visibility.Collapsed : Visibility.Visible; Heads(); }
        public void Writes(bool tracking, List<Total> today)
        {
            if (window == null || covered) return; Say2(total, tracking ? Say.Size(today.Sum(t => t.OnDisk)) : "Not tracking"); var top = tracking ? today.GroupBy(t => t.App).Select(g => new { App = g.Key, Size = g.Sum(t => t.OnDisk) }).OrderByDescending(x => x.Size).FirstOrDefault() : null;
            Say2(first, top == null ? "" : top.App); Say2(firstSize, top == null ? "" : Say.Size(top.Size)); first.Visibility = firstSize.Visibility = top == null ? Visibility.Collapsed : Visibility.Visible; string b = tracking ? "See what's writing" : "Open Write Trails"; if (!Equals(go.Content, b)) go.Content = b; Heads();
        }
    }
}
