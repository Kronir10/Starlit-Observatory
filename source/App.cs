// Starlit Observatory - the window.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;

[assembly: AssemblyTitle("Starlit Observatory")]
[assembly: AssemblyProduct("Starlit Observatory")]
[assembly: AssemblyCompany("Kronir")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Kronir")]
[assembly: AssemblyVersion("1.4.0.0")]
[assembly: AssemblyFileVersion("1.4.0.0")]
[assembly: System.Runtime.Versioning.TargetFramework(".NETFramework,Version=v4.6.2", FrameworkDisplayName = ".NET Framework 4.6.2")]

namespace Observatory
{
    public class Row { public string App { get; set; } public string Drive { get; set; } public string First { get; set; } public string Second { get; set; } public string Path { get; set; } public string Short { get; set; } public double A, B, C; public string Short0, Drive0; public bool Same(Row r) { return App == r.App && Drive == r.Drive && First == r.First && Second == r.Second && Path == r.Path && Short == r.Short; } }

    public static class App
    {
        public static string DataFolder() { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StarlitObservatory"); }
        public static void Log(string s) { try { Directory.CreateDirectory(DataFolder()); string f = Path.Combine(DataFolder(), "log.txt"); if (File.Exists(f) && new FileInfo(f).Length > 200000) File.Delete(f); File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + "\r\n"); } catch { } }

        [STAThread]
        public static int Main(string[] args)
        {
            if (args.Length == 3 && args[0] == "--helper") { int id; return int.TryParse(args[2], out id) ? Helper.Run(args[1], id) : 1; }
            if (args.Length == 1 && args[0] == "--background") { int code = 1; Thread run = new Thread(delegate() { code = Background.Run(); }); run.Start(); run.Join(); return code; }        // on a thread of its own kind, or Windows' sign-out message would never arrive
            if (args.Length == 2 && args[0] == "--background-on") return Background.SwitchOn(args[1]); if (args.Length == 1 && args[0] == "--background-off") return Background.SwitchOff();
            if (args.Length == 2 && args[0] == "--again") { int before; if (int.TryParse(args[1], out before)) try { using (Process p = Process.GetProcessById(before)) p.WaitForExit(20000); } catch (ArgumentException) { } catch (InvalidOperationException) { } catch (Win32Exception) { } args = new string[0]; }        // started by itself after settings were restored
            bool first; using (Mutex one = new Mutex(true, "StarlitObservatory.Window", out first)) using (EventWaitHandle ask = new EventWaitHandle(false, EventResetMode.AutoReset, "StarlitObservatory.Open"))
            {
                bool quiet = args.Length == 1 && args[0] == "--widget"; if (!first) { if (!quiet) { try { Native.AllowSetForegroundWindow(-1); } catch (EntryPointNotFoundException) { } ask.Set(); } return 0; }
                AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { Log("CRASH " + e.ExceptionObject); }; Application app = new Application(); app.DispatcherUnhandledException += delegate(object o, DispatcherUnhandledExceptionEventArgs e) { Log("ERROR " + e.Exception); e.Handled = true; };
                app.ShutdownMode = ShutdownMode.OnExplicitShutdown; Hub hub;
                try { hub = new Hub(app); hub.Start(quiet); } catch (Exception e) { Log("CRASH at the start: " + e); MessageBox.Show("Starlit Observatory could not start.\n\n" + e.Message + "\n\nThe details are in " + Path.Combine(DataFolder(), "log.txt"), "Starlit Observatory", MessageBoxButton.OK, MessageBoxImage.Error); return 1; }
                Thread t = new Thread(delegate() { while (ask.WaitOne()) app.Dispatcher.BeginInvoke(new Action(hub.Open)); }); t.IsBackground = true; t.Start(); return app.Run();
            }
        }
    }

    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] public struct Margins { public int L, R, T, B; }
        [StructLayout(LayoutKind.Sequential)] public struct Placement { public int Size, Flags, Show, MinX, MinY, MaxX, MaxY, Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] public static extern bool GetWindowPlacement(IntPtr h, ref Placement p);
        [DllImport("user32.dll")] public static extern bool SetWindowPlacement(IntPtr h, ref Placement p);
        [DllImport("dwmapi.dll")] public static extern int DwmSetWindowAttribute(IntPtr h, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")] public static extern int DwmExtendFrameIntoClientArea(IntPtr h, ref Margins m);
        [DllImport("user32.dll")] public static extern bool AllowSetForegroundWindow(int process);
        [DllImport("user32.dll")] public static extern IntPtr SendMessage(IntPtr h, int message, IntPtr w, IntPtr l);
        public static int Set(IntPtr h, int attribute, int value) { try { return DwmSetWindowAttribute(h, attribute, ref value, 4); } catch (DllNotFoundException) { return -1; } }
        public static int ColorRef(string hex) { Color c = Themes.ParseColor(hex); return c.R | c.G << 8 | c.B << 16; }
    }

    // Starts the helper with admin rights and listens to what it sends.
    public class Session
    {
        public event Action<List<string>> Received; public event Action<string> Ended; NamedPipeServerStream pipe; protected volatile bool stopping; public Process Helper;
        protected void Hand(List<string> b) { if (!stopping && Received != null) Received(b); }
        protected void Over(string why) { if (!stopping && Ended != null) Ended(why); }
        protected void Read(StreamReader r) { List<string> batch = new List<string>(); string l; while ((l = r.ReadLine()) != null) { batch.Add(l); if (l == "END" || l == "STARTED" || l == "DEND" || l.StartsWith("HEND\t") || l.StartsWith("PROBLEM\t") || l.StartsWith("BACK\t")) { List<string> b = batch; batch = new List<string>(); Hand(b); } } }
        public virtual bool Start(out string problem)
        {
            problem = null; string name = "StarlitObservatory-" + Guid.NewGuid().ToString("N"); pipe = new NamedPipeServerStream(name, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous);
            try { ProcessStartInfo s = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, "--helper " + name + " " + Process.GetCurrentProcess().Id) { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
#if !DEMO
                s.Verb = "runas";
#endif
                Helper = Process.Start(s); }
            catch (Win32Exception e) { pipe.Dispose(); problem = e.NativeErrorCode == 1223 ? "Tracking stays off, because Windows didn't get a Yes." : "Windows could not start the tracker: " + e.Message; return false; }
            Thread t = new Thread(Listen); t.IsBackground = true; t.Start(); return true;
        }
        void Listen()
        {
            string why = null;
            try
            {
                IAsyncResult w = pipe.BeginWaitForConnection(null, null); while (!w.AsyncWaitHandle.WaitOne(500)) { if (stopping) return; if (Gone()) { why = "The tracker closed before it could start."; return; } } pipe.EndWaitForConnection(w);
                Read(new StreamReader(pipe, Encoding.UTF8));
            }
            catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { }
            finally { try { pipe.Dispose(); } catch { } Over(why ?? "The tracker stopped."); }
        }
        bool Gone() { try { return Helper != null && Helper.HasExited; } catch (Win32Exception) { return false; } }        // Windows may not say, because the helper has more rights than this window
        public virtual void Stop() { stopping = true; try { pipe.Dispose(); } catch { } }
    }

    public partial class Hub
    {
        public readonly Window Window; readonly LineGraph graph = new LineGraph(); readonly DayChart chart = new DayChart(); readonly LineGraph cardGraph = new LineGraph(); readonly CardLog cards = new CardLog(); string cardApp; readonly Meters meters = new Meters(); System.Threading.Timer meterTimer; int busy; readonly List<double>[] past = new List<double>[6]; Reading now = new Reading(); int metric;
        Session session; bool started; readonly Stopwatch sessionClock = new Stopwatch(); DateTime sessionStart; DayLog log; List<Total> totals = new List<Total>(); List<FileTotal> files = new List<FileTotal>(); Past history = new Past(); string historyProblem; bool historyRead, historyLogged;
        DateTime? day; string app, appDrive = "", drive = "All", helperUse = "", problem = ""; double lost; int looks; readonly Dictionary<string, double> usualOn = new Dictionary<string, double>(); DateTime saved = DateTime.UtcNow; ThemeChoice choice; bool filling; TimeSpan cpu = Process.GetCurrentProcess().TotalProcessorTime; readonly Stopwatch cpuClock = Stopwatch.StartNew(); double load; string driveList = "";
        static readonly string[] Metric = { "Processor", "Memory", "Graphics load", "Graphics memory", "Drive activity", "Network" };

        T Get<T>(string n) where T : class { T t = Window.FindName(n) as T; if (t == null) throw new InvalidOperationException("missing: " + n); return t; }
        TextBlock Text(string n) { return Get<TextBlock>(n); }
        static Visibility Show(bool b) { return b ? Visibility.Visible : Visibility.Collapsed; }

        bool Shown { get { return Window.IsVisible && Window.WindowState != WindowState.Minimized; } }
        void WindowShownChanged() { if (Shown) { ShowNow(); Writes(); if (metric >= 0 && Get<StackPanel>("PageOverview").IsVisible) DrawGraph(); if (Get<StackPanel>("PageCard").IsVisible) CardPage(); if (Get<StackPanel>("PageDrives").IsVisible) DrivesPage(); if (Get<StackPanel>("PageObjects").IsVisible) ObjectsPage(); } CardFeed(); }
        readonly Application application; readonly StarOptions star = new StarOptions(); readonly Stargazer gazer; bool leaving;
        public Hub(Application a)
        {
            application = a;
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("Window.xaml")) Window = (Window)XamlReader.Load(s);
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("App.ico")) if (s != null) Window.Icon = BitmapFrame.Create(s, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
            for (int i = 0; i < 6; i++) past[i] = new List<double>(); log = new DayLog(Path.Combine(App.DataFolder(), "Days"), DateTime.Now);
            Get<Border>("GraphHost").Child = graph; Get<Border>("DaysHost").Child = chart; Get<Border>("CardHost").Child = cardGraph; Panel night = Get<Grid>("HeaderSky"); night.Children.Add(new Horizon { Header = true }); night.Children.Add(new FaintStars { Wide = true, Tile = 1080, Each = 34 }); choice = Themes.LoadChoice(); Drawing();        // before the first window, or the graphics driver would already be loaded
            foreach (ThemeChoice t in Enum.GetValues(typeof(ThemeChoice))) { ThemeChoice mine = t; RadioButton b = Get<RadioButton>("Theme" + t); b.IsChecked = t == choice; b.Checked += delegate { choice = mine; Themes.SaveChoice(mine); Paint(); }; }
            for (int i = 0; i < 6; i++) { int mine = i; Get<RadioButton>("Tile" + i).Checked += delegate { metric = mine; DrawGraph(); }; } Get<RadioButton>("Tile0").IsChecked = true;
            Get<RadioButton>("GoOverview").Checked += delegate { Page(0); }; Get<RadioButton>("GoWrites").Checked += delegate { Text("ExportNote").Visibility = Visibility.Collapsed; Page(1); Writes(); }; Get<RadioButton>("GoCard").Checked += delegate { Page(3); CardPage(); }; Get<RadioButton>("GoStar").Checked += delegate { Page(2); }; Get<RadioButton>("GoDrives").Checked += delegate { Page(4); DrivesPage(); }; Get<RadioButton>("GoObjects").Checked += delegate { Page(6); ObjectsPage(); }; Get<RadioButton>("GoAbout").Checked += delegate { Page(5); AboutPage(); }; Get<Button>("DrivesTrack").Click += delegate { StartTracking(); DrawDrives(); }; Get<RadioButton>("GoOverview").IsChecked = true;
            Get<Button>("BackOn").Click += delegate { BackSwitch(!Background.Installed || backOld); }; Get<Button>("BackOff").Click += delegate { BackSwitch(false); };
            Get<Button>("Track").Click += delegate { if (back) BackSwitch(false); else if (session == null) StartTracking(); else StopTracking(""); };
            Get<Button>("AllApps").Click += delegate { app = null; Get<ListBox>("Apps").SelectedIndex = -1; Writes(); };
            Get<Button>("AlertNext").Click += delegate { oddAt = (oddAt + 1) % Math.Max(1, odd.Count); Alert(); }; Get<Button>("AlertShow").Click += delegate { if (odd.Count > 0) { Get<TextBox>("FindWrites").Clear(); app = odd[oddAt].App; appDrive = ""; day = odd[oddAt].Today ? (DateTime?)null : odd[oddAt].Biggest; Writes(); } };
            chart.Picked += delegate(DateTime d) { day = d == DateTime.Today ? (DateTime?)null : d; Writes(); };
            ListBox apps = Get<ListBox>("Apps"); apps.SelectionChanged += delegate { if (filling) return; Row r = apps.SelectedItem as Row; app = r == null ? null : r.App; appDrive = r == null ? "" : r.Drive; Days(); FileRows(); }; apps.PreviewMouseWheel += Wheel; Get<ListBox>("Files").PreviewMouseWheel += Wheel; ListBox cl = Get<ListBox>("CardApps"); cl.PreviewMouseWheel += Wheel; cl.SelectionChanged += delegate { if (filling) return; Row r = cl.SelectedItem as Row; cardApp = r == null || r.App == Rest0 ? null : r.App; CardPage(); }; Get<Button>("CardAll").Click += delegate { cardApp = null; CardPage(); };
            Window.DpiChanged += delegate { Window.Dispatcher.BeginInvoke(new Action(delegate { Afresh(Window); }), DispatcherPriority.Loaded); };        // sizes were rounded for the old scaling; without this, text and icons can end up a pixel out of shape
            Size0(); Window.SourceInitialized += delegate { PutBack(); Paint(); }; Window.Activated += delegate { Rest(false); }; Window.Deactivated += delegate { Rest(true); }; Window.IsVisibleChanged += delegate { WindowShownChanged(); }; Window.StateChanged += delegate { WindowShownChanged(); };
            Window.Closing += delegate(object o, CancelEventArgs e) { if (leaving) return; KeepPlace(); if (star.Shown || stay) { gazer.TidySoon(); e.Cancel = true; Window.Hide(); if (!star.Shown && !Settings.Yes("tray.told", false)) { Settings.Set("tray.told", true); tray.Tell("Still running", "Starlit Observatory is here in the tray. Right-click the icon for more, or to exit.", null); } } else Quit(); }; application.SessionEnding += delegate { KeepPlace(); leaving = true; SaveLog(); uptime.Save(true); };
            gazer = new Stargazer(star, Window.Resources, delegate { return painted ?? Themes.Resolve(choice, Themes.WindowsUsesDark()); }, delegate { return choice == ThemeChoice.Glass; }, Open, delegate { Get<RadioButton>("GoWrites").IsChecked = true; Open(); }); gazer.Menu = StarMenu; gazer.OpenAt = OpenAt; gazer.Past = PastOf; gazer.Wanted = delegate { return StarWanted; }; gazer.CoverChanged += StarFeeds; tray = new Tray(); gazer.Front = tray.Front; tray.Clicked += Open; tray.Menu += TrayMenu; gazer.Changed += delegate { StarPage(); StarFeeds(); }; StarSetUp(); AlertsSetUp(); AboutSetUp(); TablesSetUp(); ServersSetUp(); QuietSetUp(); BackupSetUp(); ObjectsSetUp(); StarAway();
            SystemEvents.UserPreferenceChanged += Prefer; Page(0); Paint(); Writes(); meterTimer = new System.Threading.Timer(Measure, null, 200, 2000);
        }
        public void Start(bool quiet) { StartFromHere(); if (quiet) calmUntil = DateTime.UtcNow.AddMinutes(1); if (!quiet) Window.Show(); StarNow(); if (Background.Installed) Listen(new BackSession()); }
        public void Open() { if (leaving) return; if (!Window.IsVisible) Window.Show(); if (Window.WindowState == WindowState.Minimized) Window.WindowState = WindowState.Normal; Window.Activate(); }
        void Quit()
        {
            if (leaving) return; KeepPlace(); leaving = true; if (session != null) { session.Stop(); session = null; } SaveLog(); uptime.Save(true); if (meterTimer != null) meterTimer.Dispose(); meters.Dispose(); names.Dispose(); SystemEvents.UserPreferenceChanged -= Prefer; gazer.Hide(); tray.Dispose(); application.Shutdown();
        }
        // The window comes back where it was, at the size it had. The first time it is 1080 by 800, or less on a small screen.
        void Size0() { Rect free = SystemParameters.WorkArea; Window.Width = Math.Max(Window.MinWidth, Math.Min(Window.Width, free.Width - 20)); Window.Height = Math.Max(Window.MinHeight, Math.Min(Window.Height, free.Height - 20)); if (Settings.Get("window", "").Length > 0) Window.WindowStartupLocation = WindowStartupLocation.Manual; }
        void PutBack()
        {
            string[] p = Settings.Get("window", "").Split(','); int[] v = new int[5]; if (p.Length != 5) return; for (int i = 0; i < 5; i++) if (!int.TryParse(p[i], out v[i])) return; if (v[2] - v[0] < 300 || v[3] - v[1] < 200) return;
            Native.Placement w = new Native.Placement { Size = 44, Show = v[4] == 1 ? 3 : 1, MinX = -1, MinY = -1, MaxX = -1, MaxY = -1, Left = v[0], Top = v[1], Right = v[2], Bottom = v[3] }; Native.SetWindowPlacement(new WindowInteropHelper(Window).Handle, ref w);        // Windows itself keeps it on a screen that is there
        }
        void KeepPlace() { IntPtr h = new WindowInteropHelper(Window).Handle; Native.Placement w = new Native.Placement { Size = 44 }; if (h == IntPtr.Zero || !Native.GetWindowPlacement(h, ref w)) return; Settings.Set("window", w.Left + "," + w.Top + "," + w.Right + "," + w.Bottom + "," + (w.Show == 3 || w.Show == 2 && (w.Flags & 2) != 0 ? 1 : 0)); }
        void Prefer(object o, UserPreferenceChangedEventArgs e) { if (e.Category == UserPreferenceCategory.General) Window.Dispatcher.BeginInvoke(new Action(delegate { if (choice == ThemeChoice.System && painted != Themes.Resolve(choice, Themes.WindowsUsesDark()) || choice == ThemeChoice.Glass && effects != Effects()) Paint(); })); }

        // Lists inside a page: once a list is at its end, the wheel moves the page.
        void Wheel(object sender, MouseWheelEventArgs e)
        {
            ScrollViewer inner = Inside(sender as DependencyObject); if (inner != null && (e.Delta < 0 && inner.VerticalOffset < inner.ScrollableHeight || e.Delta > 0 && inner.VerticalOffset > 0)) return;
            e.Handled = true; ScrollViewer s = Get<ScrollViewer>("Scroller"); s.ScrollToVerticalOffset(s.VerticalOffset - e.Delta / 2.0);
        }
        // The lists are refreshed every two seconds. The scroll position, the selected row and the keyboard stay where they were.
        void Fill(ListBox l, List<Row> rows, Row chosen)
        {
            List<Row> had = l.ItemsSource as List<Row>; bool same = had != null && had.Count == rows.Count; for (int i = 0; same && i < rows.Count; i++) same = had[i].Same(rows[i]); bool was = filling; filling = true;
            try
            {
                if (same && !toTop) { l.SelectedIndex = chosen == null ? -1 : rows.IndexOf(chosen); return; } ScrollViewer s = Inside(l); double at = s == null ? 0 : s.VerticalOffset; bool keys = l.IsKeyboardFocusWithin; l.ItemsSource = rows; l.SelectedItem = chosen;
                if (keys) { l.UpdateLayout(); ListBoxItem i = chosen == null ? null : l.ItemContainerGenerator.ContainerFromItem(chosen) as ListBoxItem; if (i != null) i.Focus(); else l.Focus(); } if (s != null) s.ScrollToVerticalOffset(toTop ? 0 : at);
            }
            finally { filling = was; }
        }
        static ScrollViewer Inside(DependencyObject o) { if (o == null || o is ScrollViewer) return o as ScrollViewer; for (int i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++) { ScrollViewer s = Inside(VisualTreeHelper.GetChild(o, i)); if (s != null) return s; } return null; }

        // ---- look
        bool glassOn, glassInk, effects; Palette painted;
        void Paint()
        {
            Drawing(); Palette p = painted = Themes.Resolve(choice, Themes.WindowsUsesDark()); effects = Effects(); Themes.Apply(p, Window.Resources); Style tab = (Style)Window.FindResource(p.Look.On ? "NavStar" : "Nav"); foreach (RadioButton b in Get<StackPanel>("Pages").Children) if (b.Style != tab) b.Style = tab; Get<Border>("PagesLine").Visibility = Show(p.Look.On); HwndSource s = PresentationSource.FromVisual(Window) as HwndSource; glassOn = false;
            if (s != null)
            {
                bool wanted = choice == ThemeChoice.Glass && effects; Native.Set(s.Handle, 20, p.IsDark ? 1 : 0); Native.Set(s.Handle, 35, Native.ColorRef(p.Caption)); Native.Set(s.Handle, 36, Native.ColorRef(p.CaptionText));
                glassOn = Native.Set(s.Handle, 38, wanted ? 3 : 1) == 0 && wanted; int edge = glassOn ? -1 : 0; Native.Margins m = new Native.Margins { L = edge, R = edge, T = edge, B = edge }; try { if (Native.DwmExtendFrameIntoClientArea(s.Handle, ref m) != 0) glassOn = false; } catch (DllNotFoundException) { glassOn = false; }
                s.CompositionTarget.BackgroundColor = glassOn ? Colors.Transparent : Colors.Black;
            }
            if (glassOn && Window.IsActive) Window.Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(delegate { if (glassOn && Window.IsActive) { Native.SendMessage(s.Handle, 0x86, IntPtr.Zero, IntPtr.Zero); Native.SendMessage(s.Handle, 0x86, new IntPtr(1), IntPtr.Zero); } }));       // Windows draws new glass gray until the window is next clicked; this tells it the window is in use
            Rest(!Window.IsActive); graph.InvalidateVisual(); chart.InvalidateVisual(); cardGraph.InvalidateVisual(); if (gazer != null) { gazer.Refresh(); StarPage(); gazer.TidySoon(); }
        }
        // Drawn by the processor, the app needs no graphics memory of its own and leaves the graphics driver unloaded, which saves ordinary memory too. There is so little to draw that it costs next to nothing.
        // Glass is the exception: its blur is work for the graphics card.
        bool useCard = Settings.Yes("draw.card", false); void Drawing() { RenderMode m = useCard || choice == ThemeChoice.Glass ? RenderMode.Default : RenderMode.SoftwareOnly; if (RenderOptions.ProcessRenderMode != m) RenderOptions.ProcessRenderMode = m; foreach (PresentationSource s in PresentationSource.CurrentSources) { HwndSource h = s as HwndSource; if (h != null && h.CompositionTarget != null && h.CompositionTarget.RenderMode != m) h.CompositionTarget.RenderMode = m; } }
        void Rest(bool resting) { if (choice != ThemeChoice.Glass) { if (Window.Resources.Contains("Bg") && glassInk) { glassInk = false; Window.Resources.Remove("Bg"); } return; } glassInk = true; Window.Resources["Bg"] = Themes.MakeBrush(glassOn && !resting ? Themes.Glass.Colors[0, 1] : Themes.GlassAtRest); }
        public static void Afresh(DependencyObject o) { UIElement e = o as UIElement; if (e != null) { e.InvalidateMeasure(); e.InvalidateArrange(); e.InvalidateVisual(); } for (int i = 0, n = VisualTreeHelper.GetChildrenCount(o); i < n; i++) Afresh(VisualTreeHelper.GetChild(o, i)); }
        static bool Effects() { try { return Convert.ToInt32(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", "EnableTransparency", 1) ?? 1) != 0; } catch { return true; } }
        void Page(int n) { Get<StackPanel>("PageOverview").Visibility = Show(n == 0); Get<StackPanel>("PageWrites").Visibility = Show(n == 1); Get<StackPanel>("PageStar").Visibility = Show(n == 2); Get<StackPanel>("PageCard").Visibility = Show(n == 3); Get<StackPanel>("PageDrives").Visibility = Show(n == 4); Get<StackPanel>("PageAbout").Visibility = Show(n == 5); Get<StackPanel>("PageObjects").Visibility = Show(n == 6); CardFeed(); Get<ScrollViewer>("Scroller").ScrollToTop(); }

        // ---- overview
        void Measure(object o)
        {
            if (Interlocked.Exchange(ref busy, 1) == 1) return;
            try { string found = QuietLook(); Reading r = meters.Take(); Window.Dispatcher.BeginInvoke(new Action(delegate { if (leaving) return; QuietTook(found); Measured(r); })); } catch (Exception e) { App.Log("reading: " + e.Message); } finally { Interlocked.Exchange(ref busy, 0); }
        }
        static string Percent(double v) { return double.IsNaN(v) ? "–" : v.ToString("0") + "%"; }
        static string Gb(double v) { return double.IsNaN(v) ? "–" : (v / 1073741824).ToString("0.0") + " GB"; }
        static string Rate(double v) { return double.IsNaN(v) ? "–" : Say.Rate(v); }
        void Measured(Reading r)
        {
            now = r; if (DateTime.Today != log.Day && (session == null || !started)) { try { log.Turn(DateTime.Now); } catch (Exception e) { App.Log("a new day: " + e.Message); } Warnings(); Writes(); } gazer.Take(r); if (r.Card != null) { cards.Take(r.Card, r.Vram, DateTime.Now, Front); CardWatch(); if (Shown && Get<StackPanel>("PageCard").IsVisible) CardPage(); } WeatherTime(); UpdateTime(); ObjectsTime(); if (Shown && Get<StackPanel>("PageDrives").IsVisible) DrivesPage(); double[] v = { r.Cpu, r.MemoryUsed / r.MemoryTotal * 100, r.Gpu, r.Vram, r.DiskRead + r.DiskWrite, r.Down + r.Up }; for (int i = 0; i < 6; i++) { past[i].Add(v[i]); if (past[i].Count > 1800) past[i].RemoveAt(0); }
            if (!Shown) return; ShowNow(); if (metric >= 0 && Get<StackPanel>("PageOverview").IsVisible) DrawGraph();
        }
        void ShowNow()
        {
            Reading r = now; double mem = r.MemoryUsed / r.MemoryTotal * 100, disk = r.DiskRead + r.DiskWrite, net = r.Down + r.Up;
            Text("Now0").Text = Percent(r.Cpu); Text("Sub0").Text = double.IsNaN(r.CpuGHz) ? " " : r.CpuGHz.ToString("0.00") + " GHz"; Text("Now1").Text = Percent(mem); Text("Sub1").Text = Gb(r.MemoryUsed) + " of " + Gb(r.MemoryTotal);
            Text("Now2").Text = Percent(r.Gpu); Text("Sub2").Text = double.IsNaN(r.Heat) ? "Busiest part of the card" : r.Heat.ToString("0") + " °C"; Text("Now3").Text = Gb(r.Vram); Text("Sub3").Text = double.IsNaN(r.VramTotal) ? " " : "of " + Gb(r.VramTotal);
            Text("Now4").Text = Rate(disk); Text("Sub4").Text = "Read " + Rate(r.DiskRead) + ", write " + Rate(r.DiskWrite); Text("Now5").Text = Rate(net); Text("Sub5").Text = "Down " + Rate(r.Down) + ", up " + Rate(r.Up);
            using (Process me = Process.GetCurrentProcess()) { TimeSpan t = me.TotalProcessorTime; load = load * 0.7 + 0.3 * 100 * (t - cpu).TotalSeconds / Math.Max(0.1, cpuClock.Elapsed.TotalSeconds) / Environment.ProcessorCount; cpu = t; cpuClock.Restart(); Text("Foot").Text = "This app is using " + load.ToString("0.0") + "% of the processor and " + (me.PrivateMemorySize64 / 1e6).ToString("0") + " MB of memory" + helperUse; }
        }
        static double Nice(double v) { if (!(v > 0)) return 1e6; double p = Math.Pow(10, Math.Floor(Math.Log10(v))); foreach (double m in new double[] { 1, 2, 5, 10 }) if (v <= m * p) return Math.Max(1e6, m * p); return v; }
        void DrawGraph()
        {
            List<double> v = past[metric]; graph.Values = v; double most = 0; foreach (double x in v) if (x > most) most = x; graph.Top = metric < 3 ? 100 : metric == 3 ? (double.IsNaN(now.VramTotal) ? Math.Max(1, most * 1.25) : now.VramTotal) : Nice(most * 1.05);
            Text("GraphTitle").Text = Metric[metric]; Text("GraphTop").Text = "Top of graph: " + (metric < 3 ? "100%" : metric == 3 ? Gb(graph.Top) : Say.Rate(graph.Top)); int span = 60; foreach (int m in new int[] { 30, 20, 10, 5, 2 }) if (v.Count <= m * 30) span = m; graph.Slots = span * 30; Text("GraphFrom").Text = span + " minutes ago"; graph.InvalidateVisual();
        }

        // ---- VRAM
        const string Rest0 = "Windows and the driver"; static string Mb(double v) { return double.IsNaN(v) ? "–" : Math.Abs(v) >= 1000 * 1048576.0 ? (v / 1073741824).ToString("0.0") + " GB" : (v / 1048576).ToString("0") + " MB"; }
        void CardFeed() { meters.WantCard = Shown && Get<StackPanel>("PageCard").IsVisible; meters.WantHeat = Shown && Get<StackPanel>("PageOverview").IsVisible || gazer != null && gazer.Visible && !gazer.Covered && !gazer.Asleep && star.Open("system"); }
        void CardPage()
        {
            List<CardApp> all = cards.Apps.Values.Where(a => a.Now >= 1048576).OrderByDescending(a => a.Now).ToList(); CardApp one; if (cardApp == null || !cards.Apps.TryGetValue(cardApp, out one)) { one = null; cardApp = null; }
            Text("CardWhat").Text = one == null ? "In use" : one.App; Text("CardNow").Text = one == null ? Mb(now.Vram) : Mb(one.Now); Text("CardFree").Text = double.IsNaN(now.VramTotal) || double.IsNaN(now.Vram) ? "" : Gb(now.VramTotal - now.Vram) + " of " + Gb(now.VramTotal) + " free"; Get<Button>("CardAll").Visibility = Show(one != null); Text("CardMore").Visibility = Show(one != null); if (one != null) Text("CardMore").Text = "Task Manager's figure is " + Mb(one.Listed) + ". " + (double.IsNaN(one.First) ? "First seen at " + one.Seen.ToString("t") : "Change is counted from " + one.Since.ToString("t"));
            List<double> v = one == null ? cards.Total : one.Past; double most = 0; foreach (double x in v) if (x > most) most = x; cardGraph.Values = v; cardGraph.Top = one == null && !double.IsNaN(now.VramTotal) ? now.VramTotal : Math.Max(64 * 1048576.0, most * 1.25); int span = 720; foreach (int m in new int[] { 360, 180, 60, 30, 10 }) if (cards.Total.Count <= m * CardLog.PerMinute) span = m; cardGraph.Slots = span * CardLog.PerMinute; Text("CardFrom").Text = span < 120 ? span + " minutes ago" : span / 60 + " hours ago"; cardGraph.InvalidateVisual();
            List<Row> rows = orderCard.Sort(all.Where(a => Order.Has(a.App, findCard)).Select(a => new Row { App = a.App, A = a.Now, B = a.Highest, C = a.Change, First = Mb(a.Now), Second = Mb(a.Highest), Short = double.IsNaN(a.First) ? "new" : Math.Abs(a.Change) < 1048576 ? "0 MB" : (a.Change > 0 ? "+" : "−") + Mb(Math.Abs(a.Change)), Drive = !double.IsNaN(a.First) && a.Change >= 300 * 1048576.0 ? "up" : "" }));
            double other = now.Vram - all.Sum(a => a.Now); if (rows.Count > 0 && findCard.Length == 0 && other >= 20 * 1048576.0) rows.Add(new Row { App = Rest0, First = Mb(other), Second = "", Short = "", Drive = "" });
            Fill(Get<ListBox>("CardApps"), rows, one == null ? null : rows.FirstOrDefault(r => r.App == one.App));
            Text("CardNote").Text = all.Count > 0 && rows.Count == 0 ? "No app matches." : rows.Count == 0 ? "Windows has not listed any apps yet. This needs a graphics driver that reports memory per app." : "Change is counted from two minutes after an app was first seen. Click an app to see it over time, with Task Manager's figure.";
            CardApp up = all.Where(a => a.Climbing && !a.Dismissed).OrderByDescending(a => a.Change).FirstOrDefault(); Get<Border>("CardAlert").Visibility = Show(up != null); if (up == null) return;
            Text("CardAlertTitle").Text = up.App + " keeps taking more: " + Mb(up.First) + " at " + up.Since.ToString("t") + ", " + Mb(up.Now) + " now"; Text("CardAlertText").Text = up.App.Equals("dwm", StringComparison.OrdinalIgnoreCase) ? "This is the part of Windows that draws your desktop. Signing out and back in gives the memory back." : "Games do this while they load new areas. With other apps it can be a leak, and closing and reopening the app gives the memory back.";
        }

        // ---- Write Trails
        void StartTracking()
        {
            Listen(new Session());
        }
        void Listen(Session to)
        {
            problem = ""; started = false; back = to is BackSession; backOld = false; session = to; Session mine = session; session.Received += delegate(List<string> b) { Window.Dispatcher.BeginInvoke(new Action(delegate { if (session == mine) Took(b); })); }; session.Ended += delegate(string why) { Window.Dispatcher.BeginInvoke(new Action(delegate { if (session != mine) return; if (switching) { EndSession(); SaveLog(); Writes(); } else StopTracking(why); })); };
            string p; if (!session.Start(out p)) { session = null; problem = p; } Writes();
        }
        void StopTracking(string why) { Session s = session; session = null; if (s != null) s.Stop(); started = false; if (back) { back = false; log.SetOther(null, 0, log.Day); } problem = why; helperUse = ""; sessionClock.Reset(); SaveLog(); Writes(); if (why.Length > 0) App.Log("tracking: " + why); }
        // ---- counting while the app is closed
        bool back, backOld, backAway, switching; string backProblem = "";
        void BackCard()
        {
            bool there = Background.Installed; Get<Border>("BackBox").Visibility = Show(!there || !back || backOld || backAway || switching || backProblem.Length > 0); Button on = Get<Button>("BackOn"), off = Get<Button>("BackOff"); on.Visibility = Show(!there || backOld); on.Content = switching ? "Waiting for Windows…" : there ? "Update" : "Turn on"; off.Visibility = Show(there); on.IsEnabled = off.IsEnabled = !switching;
            Text("BackText").Text = !there ? "Write Trails can start with Windows and count while this app is closed. Windows asks for your permission once. It puts a small tracker in Program Files and adds a task that starts it; turning this off removes both."
                : backOld ? "This is on, but the tracker is from an older version of the app. Updating it needs your permission once more." : backAway ? "This is on, but the tracker isn't running. It should start again when you next sign in to Windows." : "This is on. It counts from the moment you sign in, whether or not this app is open."; Text("BackProblem").Text = backProblem; Text("BackProblem").Visibility = Show(backProblem.Length > 0);
        }
        void EndSession() { Session s = session; session = null; if (s != null) s.Stop(); started = false; helperUse = ""; sessionClock.Reset(); }
        void BackSwitch(bool on)
        {
            if (switching) return; switching = true; backProblem = ""; bool running = on && session != null && !back; if (!running) EndSession(); SaveLog(); Dictionary<DateTime, KeyValuePair<double, Dictionary<string, Total>>> kept = null; KeyValuePair<double, Dictionary<string, Total>>? fresh = log.Other; DateTime freshDay = log.Day; back = false; Writes();        // tracking that is running goes on until the background tracker has taken over, so saying No changes nothing
            ThreadPool.QueueUserWorkItem(delegate
            {
                string wrong; try { if (!on) { kept = DayLog.ReadAll(Background.Days); if (fresh != null) kept[freshDay] = fresh.Value; } wrong = Background.Ask(on); } catch (Exception e) { wrong = e.Message; App.Log("background tracking: " + e); }
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    switching = false; backProblem = wrong ?? ""; if (wrong != null) App.Log("background tracking: " + wrong); if (leaving) return; if (Background.Installed) { EndSession(); SaveLog(); Listen(new BackSession()); return; } if (running) { Writes(); return; }
                    log.SetOther(null, 0, log.Day); if (!on && kept != null) try { log.AddAll(kept); } catch (IOException e) { App.Log("keeping the days: " + e.Message); } Writes();
                }));
            });
        }
        void SaveLog() { try { log.Save(); } catch (Exception e) { App.Log("saving the day: " + e.Message); } saved = DateTime.UtcNow; }
        static double D(string s) { double d; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out d) ? d : 0; }
        void Took(List<string> lines)
        {
            string kind = lines[lines.Count - 1];
            if (kind.StartsWith("BACK\t")) { string[] h = kind.Split('\t'); int v; DateTime since; started = true; backAway = false; backOld = h.Length < 3 || !int.TryParse(h[1], out v) || v < Background.Version; sessionStart = h.Length > 2 && DateTime.TryParseExact(h[2], "yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out since) ? since : DateTime.Now; problem = ""; totals.Clear(); files.Clear(); Writes(); return; }
            if (kind == "DEND") { TookDrives(lines); return; }
            if (kind == "AWAY") { backAway = true; started = false; helperUse = ""; Writes(); return; }
            if (kind == "STARTED") { started = true; sessionStart = DateTime.Now; sessionClock.Restart(); log.NewSession(); totals.Clear(); files.Clear(); Writes(); return; }
            if (kind.StartsWith("PROBLEM\t")) { if (switching) { EndSession(); SaveLog(); Writes(); return; } StopTracking("Tracking could not run: " + kind.Substring(8) + "."); return; }
            if (kind.StartsWith("HEND\t"))
            {
                historyRead = true; historyProblem = kind.Length > 5 ? kind.Substring(5) : null; string note = historyProblem ?? lines.Where(l => l.StartsWith("NOTE\t")).Select(l => l.Substring(5)).FirstOrDefault() ?? ""; if (historyProblem != null || !historyLogged) App.Log("history: " + note); historyLogged = historyProblem == null; if (historyProblem != null) { Warnings(); Writes(); return; } Past h = new Past();
                foreach (string l in lines) { string[] p = l.Split('\t'); DateTime d; if (p.Length == 4 && p[0] == "H" && DateTime.TryParseExact(p[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out d) && d <= DateTime.Today) h.Add(d, p[2], D(p[3])); }
                history = h; past0 = h.FindUnusual(); usualNow.Clear(); usualOn.Clear(); Warnings(); Writes(); return;
            }
            List<Total> t = new List<Total>(); List<FileTotal> f = new List<FileTotal>(); lost = lines.Where(l => l.StartsWith("LOST\t")).Select(l => D(l.Substring(5))).FirstOrDefault();
            foreach (string l in lines) { string[] p = l.Split('\t'); if (p.Length < 3) continue; if (p[0] == "A" && p.Length == 5) t.Add(new Total { App = p[1], Drive = p[2], Asked = D(p[3]), OnDisk = D(p[4]) }); else if (p[0] == "F" && p.Length == 5) f.Add(new FileTotal { Path = p[1], App = p[2], Asked = D(p[3]), OnDisk = D(p[4]) }); else if (p[0] == "USE") helperUse = ". The tracker is using " + D(p[1]).ToString("0.00") + "% and " + (D(p[2]) / 1e6).ToString("0") + " MB"; }
            totals = t; files = f; string[] its = lines.Where(l => l.StartsWith("DAY\t")).Select(l => l.Split('\t')).FirstOrDefault(); DateTime of; string sick = lines.Where(l => l.StartsWith("TROUBLE\t")).Select(l => l.Substring(8)).FirstOrDefault() ?? "";
            if (its != null && its.Length == 3 && DateTime.TryParseExact(its[1], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out of)) { log.SetOther(t, D(its[2]), of); sick = sick.Length > 0 ? "The tracker could not count: " + sick + "." : ""; if (sick != problem) { problem = sick; Writes(); } } else log.Take(t, DateTime.Now, sessionClock.Elapsed.TotalMinutes); if (DateTime.UtcNow - saved > TimeSpan.FromMinutes(5)) SaveLog(); Warnings(); if (Get<StackPanel>("PageWrites").IsVisible) { if (day == null) Table(); if (++looks % 8 == 0) Days(); } StarWrites();
        }
        static string Family(string a) { return a != null && a.StartsWith("Windows: ") ? "Windows" : a; }

        // Windows writes its record of an hour long after it, and sometimes none at all. So for each app the higher of its figure and our own count is used.
        Dictionary<DateTime, Dictionary<string, double>> counted; DateTime countedOn;
        void ReadCounted()        // the days before today, from this app and from the background tracker
        {
            counted = new Dictionary<DateTime, Dictionary<string, double>>(); countedOn = DateTime.Today;
            foreach (string f in new string[] { Path.Combine(App.DataFolder(), "Days"), Background.Days }) try { foreach (KeyValuePair<DateTime, KeyValuePair<double, Dictionary<string, Total>>> d in DayLog.ReadAll(f, DateTime.Today.AddDays(-70))) { if (d.Key >= DateTime.Today) continue; Dictionary<string, double> o; if (!counted.TryGetValue(d.Key, out o)) counted[d.Key] = o = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); Count(o, d.Value.Value.Values); } } catch (Exception e) { App.Log("reading past days: " + e.Message); }
        }
        static void Count(Dictionary<string, double> to, IEnumerable<Total> from) { foreach (Total t in from) { double had; string a = Family(t.App); to.TryGetValue(a, out had); to[a] = had + t.OnDisk; } }
        Dictionary<string, double> DayOf(DateTime d)
        {
            Dictionary<string, double> all, own, o = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); if (history.Days.TryGetValue(d, out all)) foreach (KeyValuePair<string, double> x in all) o[x.Key] = x.Value; if (counted == null || countedOn != DateTime.Today) ReadCounted();
            if (d == DateTime.Today) { own = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase); Count(own, log.Today.Values); } else if (!counted.TryGetValue(d, out own)) return o;
            foreach (KeyValuePair<string, double> x in own) { double has; if (x.Key == "svchost.exe") { has = o.Where(y => y.Key.StartsWith("svchost.exe [")).Sum(y => y.Value); if (x.Value > has) o[x.Key] = x.Value - has; } else if (!o.TryGetValue(x.Key, out has) || x.Value > has) o[x.Key] = x.Value; } return o;        // Windows splits svchost.exe by service
        }
        double OfDay(DateTime d, string a) { Dictionary<string, double> o = DayOf(d); double v; if (a == null) return o.Values.Sum(); a = Family(a); if (a == "svchost.exe") return o.Where(x => x.Key.StartsWith("svchost.exe")).Sum(x => x.Value); return o.TryGetValue(a, out v) ? v : 0; }

        void Writes()
        {
            bool on = session != null && started; BackCard(); Button b = Get<Button>("Track"); b.Visibility = Show(!switching && !(back && Get<Border>("BackBox").Visibility == Visibility.Visible)); b.Content = session == null ? "Start tracking" : started ? "Stop tracking" : "Waiting for Windows…"; b.IsEnabled = session == null || started; b.Style = (Style)Window.FindResource(session == null ? "BtnPrimary" : "Btn"); if (back) { b.Content = "Turn off background"; b.IsEnabled = true; }
            bool any = on || back || log.Today.Count > 0 || history.Days.Count > 0; Get<Border>("Off").Visibility = Show(!any); Get<StackPanel>("On").Visibility = Show(any); Text("OffProblem").Text = problem; Text("OffProblem").Visibility = Show(problem.Length > 0);
            Text("WritesNote").Text = on && back ? problem.Length > 0 ? problem : "Counting in the background since " + (sessionStart.Date == DateTime.Today ? sessionStart.ToString("t") : sessionStart.ToString("dddd, t")) + ", also while this app is closed. Turn it off before you delete the app." : on ? "Tracking since " + sessionStart.ToString("t") + (stay ? ". It keeps going until you exit the app." : star.Shown ? ". It keeps going while Stargazer is on your desktop." : ". It stops when you close this window.") : any && problem.Length > 0 ? problem : "What is writing to your drives, and how much"; Get<Border>("FilesCard").Visibility = Show(day == null && files.Count > 0);
            Alert(); Table(); Days(); StarWrites(); if (Get<StackPanel>("PageDrives").IsVisible) { drivesDrawn = null; DrawDrives(); }
        }
        void Table()
        {
            List<Row> rows = new List<Row>(); bool live = day == null; Get<Button>("HeadApps1").Visibility = Show(live); Get<StackPanel>("Drives").Visibility = Show(live);
            if (live)
            {
                List<Total> t = log.Today.Values.Where(x => x.OnDisk >= 500 || x.Asked >= 500 && x.Drive != "Other").ToList(); DriveButtons(t.GroupBy(x => x.Drive).Where(g => g.Sum(x => x.OnDisk) >= 1e5).Select(g => g.Key).OrderBy(x => x.Length > 2 ? 1 : 0).ThenBy(x => x).ToList());
                if (drive != "All") t = t.Where(x => x.Drive == drive).ToList(); Text("DayTitle").Text = "Reached " + (drive == "All" ? "your drives" : drive) + " today"; Text("DayTotal").Text = Say.Size(t.Sum(x => x.OnDisk));
                double m = log.Minutes; Text("DaySub").Text = "Counted over " + (m < 1.5 ? "the last minute" : m < 90 ? m.ToString("0") + " minutes" : (m / 60).ToString("0.0") + " hours") + " of tracking" + (lost > 0 ? ". The PC was too busy to report everything (" + lost.ToString("N0") + " events missed), so the real figures are a little higher" : ""); Text("ColFirst").Text = "Reached drive"; Text("ColSecond").Text = "App asked for";
                HashSet<string> writers = new HashSet<string>(findWrites.Length == 0 ? new string[0] : files.Where(x => Order.Has(x.Path, findWrites)).Select(x => x.App)); foreach (Total x in t.Where(x => Order.Has(x.App, findWrites) || writers.Contains(x.App))) rows.Add(new Row { App = x.App, Drive = x.Drive, A = x.OnDisk, B = x.Asked, First = Say.Size(x.OnDisk), Second = x.App.StartsWith("Windows") && x.Asked < 1 ? "" : Say.Size(x.Asked) });
            }
            else
            {
                DateTime d = day.Value; Dictionary<string, double> all = DayOf(d); Text("DayTitle").Text = "Apps asked to write on " + d.ToString("dddd, MMMM d"); Text("DayTotal").Text = Say.Size(all.Values.Sum()); Text("DaySub").Text = history.Crowded.Contains(d) ? "Something big was written on this day. Windows credits part of that to other apps, so trust the total more than the list" : history.AfterGap(d) ? "The days before have no record, so this may include some of their writes" : (counted.ContainsKey(d) ? "From Windows' own records, or this app's count where that is higher" : "From Windows' own records. Less than this may have reached the drive"); Text("ColFirst").Text = "Asked for"; Text("ColSecond").Text = "Usual day";
                foreach (KeyValuePair<string, double> x in all.Where(x => Order.Has(x.Key, findWrites))) { double usual; if (!usualOn.TryGetValue(x.Key + "\t" + d.Ticks, out usual)) usualOn[x.Key + "\t" + d.Ticks] = usual = history.Usual(x.Key, d); rows.Add(new Row { App = x.Key, Drive = "", A = x.Value, B = usual, First = Say.Size(x.Value), Second = Say.Size(usual) }); }
            }
            rows = orderApps.Sort(rows); Text("AppsNone").Visibility = Show(rows.Count == 0 && findWrites.Length > 0); Fill(Get<ListBox>("Apps"), rows, app == null ? null : rows.FirstOrDefault(r => r.App == app && r.Drive == appDrive) ?? rows.FirstOrDefault(r => r.App == app) ?? rows.FirstOrDefault(r => Family(r.App) == Family(app)));
            FileRows();
        }
        void FileRows()        // the busiest files, or those of the app that is selected
        {
            List<FileTotal> f = day != null ? new List<FileTotal>() : files.Where(x => drive == "All" || x.Path.StartsWith(drive, StringComparison.OrdinalIgnoreCase)).ToList(); string who = app != null && f.Any(x => x.App == app) ? app : null; if (who != null) f = f.Where(x => x.App == who).ToList(); f = f.Where(x => Order.Has(x.Path, findWrites) || Order.Has(x.App, findWrites)).ToList();
            Get<Border>("FilesCard").Visibility = Show(f.Count > 0); Text("FilesTitle").Text = who == null ? "Busiest files since tracking started" : "Files of " + who + " since tracking started";
            Fill(Get<ListBox>("Files"), orderFiles.Sort(f.Where(x => x.OnDisk >= 500 || who != null && x.Asked >= 500).Select(x => new Row { Path = x.Path, Short0 = x.Path, Drive0 = x.App, A = x.OnDisk < 500 ? 0 : x.OnDisk, B = x.Asked, Short = Shorten(x.Path), App = x.App, First = x.OnDisk < 500 ? "asked " + Say.Size(x.Asked) : Say.Size(x.OnDisk) })), null);
        }
        static string Shorten(string p) { string[] s = p.Split('\\'); return s.Length <= 4 || p.Length < 60 ? p : s[0] + "\\" + s[1] + "\\…\\" + s[s.Length - 2] + "\\" + s[s.Length - 1]; }
        void DriveButtons(List<string> names)
        {
            names.Insert(0, "All"); string key = string.Join("|", names.ToArray()); if (key == driveList) return; driveList = key; if (!names.Contains(drive)) drive = "All"; StackPanel p = Get<StackPanel>("Drives"); p.Children.Clear();
            foreach (string n in names) { string mine = n; RadioButton b = new RadioButton { Content = n, GroupName = "Drives", Style = (Style)Window.FindResource("Segment"), IsChecked = n == drive }; b.Checked += delegate { drive = mine; Table(); }; p.Children.Add(b); }
        }
        void Days()
        {
            bool have = history.Days.Count > 0; Get<Button>("AllApps").Visibility = Show(app != null && have); Get<Button>("Export").Visibility = Show(have || log.Today.Count > 0); Text("DaysTitle").Text = app == null ? "Past days" : Family(app) + " by day"; List<DayBar> bars = new List<DayBar>();
            if (counted == null || countedOn != DateTime.Today) ReadCounted();
            if (have)
            {
                DateTime first = history.Days.Keys.First(), last = DateTime.Today; if ((last - first).TotalDays > 62) first = last.AddDays(-62); HashSet<DateTime> strange = new HashSet<DateTime>(past0.Where(u => app == null || u.App == Family(app)).SelectMany(u => u.Days));
                for (DateTime d = first; d <= last; d = d.AddDays(1)) { bool none = !history.Days.ContainsKey(d) && !counted.ContainsKey(d); double v = OfDay(d, app); bars.Add(new DayBar { Day = d, Value = v, Missing = none && d != last, Odd = strange.Contains(d), Tip = d.ToString("ddd, MMM d") + "\n" + (none && d != last ? "No record" : Say.Size(v)) }); }
            }
            chart.Bars = bars; chart.Selected = day ?? DateTime.Today; chart.InvalidateVisual(); Text("DaysTop").Text = have ? "Tallest: " + Say.Size(chart.Top()) : "";
            Text("DaysNote").Text = have ? "What apps asked Windows to write, from Windows' own records, or this app's count where that is higher. Click a day to see its apps, or click an app to see its days." + (bars.Any(b => b.Missing) ? " Short gray marks are days with no record." : "") : historyProblem != null ? "Windows is using its history file and it could not be read. " + (session != null ? "Trying again in a few minutes." : "Start tracking to try again.") + " The details are in the log." : session != null && !historyRead ? "Reading the history Windows keeps…" : "Start tracking to read the history Windows keeps.";
        }

        // ---- Stargazer
        bool settingUp; readonly Dictionary<string, Border> partRows = new Dictionary<string, Border>(); string dragging; const double PartHeight = 40; const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run", AllowedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", RunName = "Starlit Observatory"; static string RunLine { get { return "\"" + Assembly.GetExecutingAssembly().Location + "\" --widget"; } } Place place; Sky sky; DateTime skyNext, skyGot; bool skyFailed; bool skyBusy; int skyAsked;
        void StarFeeds() { bool on = gazer.Visible && !gazer.Covered && !gazer.Asleep; meters.WantDrives = on && star.Open("drives"); meters.WantTop = on && star.Open("top"); CardFeed(); if (on) { gazer.Take(now); StarWrites(); gazer.Sky(sky, place != null, skyFailed); ShowServers(); } }
        // ---- the icon beside the clock, and how the app starts and closes
        readonly Tray tray; bool stay = Settings.Yes("tray.stay", true); ContextMenu menu;
        void TrayMenu()
        {
            if (menu != null) menu.IsOpen = false; ContextMenu m = menu = new ContextMenu(); m.Resources.MergedDictionaries.Add(Window.Resources); m.SetResourceReference(FrameworkElement.StyleProperty, typeof(ContextMenu));
            Func<string, bool, Action, MenuItem> add = delegate(string s, bool ticked, Action a) { MenuItem i = new MenuItem { Header = s, IsChecked = ticked, IsEnabled = a != null }; if (a != null) i.Click += delegate { a(); }; m.Items.Add(i); return i; }; Action line = delegate { Separator s = new Separator(); s.SetResourceReference(FrameworkElement.StyleProperty, "MenuLine"); m.Items.Add(s); };
            add("Open Starlit Observatory", false, Open).FontWeight = FontWeights.SemiBold; add("Show Stargazer", star.Shown && !Resting, delegate { Star(!star.Shown || Resting); }); if (star.Shown && !Resting && quietFor != null) add("Hidden while " + quietFor + " is running", false, null); if (star.Top) add("Let clicks pass through Stargazer", star.Through, delegate { Through(!star.Through, false); }); line();
            if (back) add(backAway ? "Background tracking isn't running" : "Counting in the background", false, null); else if (switching || session != null && !started) add("Waiting for Windows…", false, null); else if (session == null) add("Start tracking", false, StartTracking); else add("Stop tracking", false, delegate { StopTracking(""); });
            line(); add("Start with Windows", StartsWithWindows(), delegate { StartWithWindows(!StartsWithWindows()); StarPage(); }); add("Exit", false, Quit); tray.Front(); m.Placement = PlacementMode.MousePoint; m.IsOpen = true;
        }
        void TrayTip() { if (tray != null) tray.Tip = "Starlit Observatory" + (session != null && started ? "\nWritten today: " + Say.Size(log.Today.Values.Sum(t => t.OnDisk)) : ""); }
        void StarWrites() { TrayTip(); if (gazer != null && gazer.Visible && star.On.Contains("writes")) gazer.Writes(session != null && started, log.Today.Values.ToList()); }
        void Star(bool on) { star.Shown = on; star.Save(); hiddenUntil = DateTime.MinValue; StarNow(); StarPage(); Writes(); }
        void OnTop(bool on) { star.Top = on; star.Save(); gazer.Stance(); StarPage(); }
        void Through(bool on, bool tell) { star.Through = on; star.Save(); gazer.Stance(); StarPage(); if (on && tell) tray.Tell("Clicks now go through Stargazer", "Right-click this icon beside the clock to turn that off.", null); }
        void TextSize(int size) { gazer.Resize(size); StarPage(); }
        // Opens the page that belongs to a section of Stargazer.
        void OpenAt(string section)
        {
            string page = section == "drives" ? "GoDrives" : section == "writes" ? "GoWrites" : section == "weather" || section == "servers" || section == "settings" ? "GoStar" : section == "system" || section == "top" || section == "network" ? "GoOverview" : null; if (page != null) Get<RadioButton>(page).IsChecked = true; if (section == "network") Get<RadioButton>("Tile5").IsChecked = true; Open();
            if (section == "weather" || section == "servers") Window.Dispatcher.BeginInvoke(new Action(delegate { Get<Border>(section == "weather" ? "PlaceCard" : "ServerCard").BringIntoView(); if (section == "weather") Get<TextBox>("PlaceText").Focus(); }), DispatcherPriority.ContextIdle);
        }
        void StarMenu(ContextMenu m, string on)
        {
            Func<ItemsControl, string, bool, Action, MenuItem> add = delegate(ItemsControl to, string s, bool ticked, Action a) { MenuItem i = new MenuItem { Header = s, IsChecked = ticked }; if (a != null) i.Click += delegate { a(); }; to.Items.Add(i); return i; }; Action line = delegate { Separator s = new Separator(); s.SetResourceReference(FrameworkElement.StyleProperty, "MenuLine"); m.Items.Add(s); };
            add(m, "Open Starlit Observatory", false, Open).FontWeight = FontWeights.SemiBold; string there = on == "weather" ? "Change place" : on == "servers" ? "Edit servers" : on == "drives" ? "Open Drives" : on == "writes" ? "Open Write Trails" : on == "system" || on == "top" || on == "network" ? "Open Overview" : null;
            if (there != null) add(m, there, false, delegate { OpenAt(on); }); if (on == "servers" && servers.Count > 0) add(m, "Check servers now", false, CheckServers); add(m, "Stargazer settings", false, delegate { OpenAt("settings"); }); line();
            MenuItem theme = add(m, "Theme", false, null), solid = add(m, "Opacity", false, null), size = add(m, "Text size", false, null); foreach (ThemeChoice t in Enum.GetValues(typeof(ThemeChoice))) { ThemeChoice mine = t; add(theme, t.ToString(), t == choice, delegate { Get<RadioButton>("Theme" + mine).IsChecked = true; }); }
            int now0 = choice == ThemeChoice.Glass ? star.Frost : star.Solid; foreach (int v in new int[] { 100, 80, 60, 40, 20, 0, now0 }.Distinct().OrderByDescending(x => x)) { int mine = v; add(solid, v + "%", v == now0, delegate { if (choice == ThemeChoice.Glass) star.Frost = mine; else star.Solid = mine; star.Save(); gazer.Refresh(); StarPage(); gazer.TidySoon(); }); }
            for (int i = 0; i < StarOptions.Sizes.Length; i++) { int mine = StarOptions.Sizes[i]; add(size, StarOptions.SizeNames[i], mine == star.Size, delegate { TextSize(mine); }); } line();
            add(m, "Keep on top", star.Top, delegate { OnTop(!star.Top); }); if (star.Top) add(m, "Let clicks pass through", star.Through, delegate { Through(!star.Through, true); }); add(m, "Keep it in place", star.Locked, delegate { star.Locked = !star.Locked; star.Save(); StarPage(); }); add(m, gazer.AnyOpen() ? "Fold all sections" : "Unfold all sections", false, gazer.FoldAll); line();
            add(m, "Hide for an hour", false, HideForAnHour); add(m, "Take Stargazer off the desktop", false, delegate { Star(false); if (!Window.IsVisible && !stay) Quit(); }); add(m, "Exit", false, Quit);
        }
        static bool StartsWithWindows() { try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey)) if (k == null || !Mine(k.GetValue(RunName) as string)) return false; using (RegistryKey a = Registry.CurrentUser.OpenSubKey(AllowedKey)) { byte[] b = a == null ? null : a.GetValue(RunName) as byte[]; return b == null || b.Length == 0 || (b[0] & 1) == 0; } } catch { return false; } }        // Task Manager can switch it off without removing it
        static void StartWithWindows(bool on) { try { using (RegistryKey k = Registry.CurrentUser.CreateSubKey(RunKey)) if (on) k.SetValue(RunName, RunLine); else k.DeleteValue(RunName, false); using (RegistryKey k = Registry.CurrentUser.OpenSubKey(AllowedKey, true)) if (k != null) k.DeleteValue(RunName, false); } catch (Exception e) { App.Log("starting with Windows: " + e.Message); } }
        static string Runs(string line) { if (line == null) return ""; line = line.Trim(); int i = line.StartsWith("\"") ? line.IndexOf('"', 1) : line.IndexOf(" --"); return i < 0 ? line.Trim('"') : line.Substring(0, i).Trim('"'); }
        static bool Mine(string line) { return Runs(line).Equals(Assembly.GetExecutingAssembly().Location, StringComparison.OrdinalIgnoreCase); }
        static void StartFromHere() { try { using (RegistryKey k = Registry.CurrentUser.OpenSubKey(RunKey, true)) if (k != null && k.GetValue(RunName) != null && !File.Exists(Runs(k.GetValue(RunName) as string))) k.SetValue(RunName, RunLine); } catch (Exception e) { App.Log("starting with Windows: " + e.Message); } }        // the app was moved to another folder; another copy that is still there keeps its place
        void StarSetUp()
        {
            string[] p = Settings.Get("weather.place", "").Split('|'); double a, b; if (p.Length == 3 && double.TryParse(p[1], NumberStyles.Float, CultureInfo.InvariantCulture, out a) && double.TryParse(p[2], NumberStyles.Float, CultureInfo.InvariantCulture, out b)) place = new Place { Name = p[0], Latitude = a, Longitude = b };
            Action<string, Action<bool>> check = delegate(string n, Action<bool> set) { CheckBox c = Get<CheckBox>(n); RoutedEventHandler h = delegate { if (!settingUp) set(c.IsChecked == true); }; c.Checked += h; c.Unchecked += h; };
            check("StarShown", Star); check("StarLocked", v => { star.Locked = v; star.Save(); }); check("StarTop", OnTop); check("StarThrough", v => Through(v, true)); for (int i = 0; i < StarOptions.Sizes.Length; i++) { int mine = StarOptions.Sizes[i]; RadioButton z = new RadioButton { Content = StarOptions.SizeNames[i], GroupName = "StarSizes", Tag = mine }; z.SetResourceReference(FrameworkElement.StyleProperty, "Segment"); z.Checked += delegate { if (!settingUp) TextSize(mine); }; Get<StackPanel>("StarSizes").Children.Add(z); } check("StarHover", v => { star.Hover = v; star.Save(); gazer.Hovering(); }); check("UseCard", v => { useCard = v; Settings.Set("draw.card", v); Drawing(); gazer.TidySoon(); }); check("RunStart", StartWithWindows); check("RunTray", v => { stay = v; Settings.Set("tray.stay", v); Writes(); }); check("StarMoving", v => { star.Moving = v; star.Save(); gazer.Refresh(); StarFeeds(); });
            Slider s = Get<Slider>("StarOpacity"); DispatcherTimer later = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) }; later.Tick += delegate { later.Stop(); star.Save(); gazer.TidySoon(); };
            s.ValueChanged += delegate { int v = (int)Math.Round(s.Value); Text("StarAmount").Text = v + "%"; if (settingUp) return; if (choice == ThemeChoice.Glass) star.Frost = v; else star.Solid = v; gazer.Refresh(); later.Stop(); later.Start(); };
            Get<Button>("StarReset").Click += delegate { star.Order = StarOptions.Keys.ToList(); Reordered(); };
            StackPanel list = Get<StackPanel>("StarParts"); foreach (string k in StarOptions.Keys) partRows[k] = PartRow(k); PartOrder();
            list.MouseMove += delegate(object o, MouseEventArgs e) { if (dragging == null) return; if (star.Move(dragging, (int)Math.Floor(e.GetPosition(list).Y / PartHeight))) { PartOrder(); gazer.Arrange(); } };
            list.MouseLeftButtonUp += delegate { if (dragging != null) list.ReleaseMouseCapture(); }; list.LostMouseCapture += delegate { if (dragging == null) return; partRows[dragging].Background = Brushes.Transparent; dragging = null; star.Save(); };
            Get<Button>("PlaceFind").Click += delegate { FindPlace(); }; Get<TextBox>("PlaceText").KeyDown += delegate(object o, KeyEventArgs e) { if (e.Key == Key.Enter) { e.Handled = true; FindPlace(); } }; StarPage();
        }
        Border PartRow(string key)
        {
            string name = StarOptions.NameOf(key); Border row = new Border { Height = PartHeight, CornerRadius = new CornerRadius(5), Background = Brushes.Transparent, BorderThickness = new Thickness(0, 1, 0, 0) }; row.SetResourceReference(Border.BorderBrushProperty, "Edge"); DockPanel d = new DockPanel(); row.Child = d;
            System.Windows.Shapes.Path dots = new System.Windows.Shapes.Path { Data = Geometry.Parse("M0,0h3v3h-3z M6,0h3v3h-3z M0,6h3v3h-3z M6,6h3v3h-3z M0,12h3v3h-3z M6,12h3v3h-3z"), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }; dots.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TextDim");
            Border grip = new Border { Width = 34, Background = Brushes.Transparent, Child = dots, Cursor = Cursors.SizeNS, ToolTip = "Drag to move" }; grip.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { e.Handled = true; if (Get<StackPanel>("StarParts").CaptureMouse()) { dragging = key; row.SetResourceReference(Border.BackgroundProperty, "Hover"); } }; DockPanel.SetDock(grip, Dock.Left); d.Children.Add(grip);
            foreach (int by in new int[] { 1, -1 })
            {
                int step = by; System.Windows.Shapes.Path arrow = new System.Windows.Shapes.Path { Data = Geometry.Parse(step < 0 ? "M0,5 L5,0 L10,5" : "M0,0 L5,5 L10,0"), StrokeThickness = 2, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round }; arrow.SetResourceReference(System.Windows.Shapes.Shape.StrokeProperty, "Text");
                Button b = new Button { Content = arrow, Width = 34, Height = 28, Padding = new Thickness(0), Margin = new Thickness(6, 0, 0, 0), Tag = step }; b.SetResourceReference(FrameworkElement.StyleProperty, "Btn"); System.Windows.Automation.AutomationProperties.SetName(b, "Move " + name + (step < 0 ? " up" : " down"));
                b.Click += delegate { if (star.Move(key, star.Order.IndexOf(key) + step)) { Reordered(); b.Focus(); } }; DockPanel.SetDock(b, Dock.Right); d.Children.Add(b);
            }
            CheckBox c = new CheckBox { Content = name, IsChecked = star.On.Contains(key), VerticalAlignment = VerticalAlignment.Center }; c.SetResourceReference(FrameworkElement.StyleProperty, "Check"); RoutedEventHandler h = delegate { if (c.IsChecked == true) star.On.Add(key); else star.On.Remove(key); star.Save(); gazer.Arrange(); StarFeeds(); StarPage(); }; c.Checked += h; c.Unchecked += h; d.Children.Add(c); return row;
        }
        void Reordered() { star.Save(); PartOrder(); gazer.Arrange(); }
        void PartOrder()
        {
            StackPanel list = Get<StackPanel>("StarParts"); for (int i = 0; i < star.Order.Count; i++) { Border row = partRows[star.Order[i]]; if (i < list.Children.Count && list.Children[i] == row) continue; list.Children.Remove(row); list.Children.Insert(i, row); }
            for (int i = 0; i < star.Order.Count; i++) foreach (UIElement e in ((DockPanel)partRows[star.Order[i]].Child).Children) { Button b = e as Button; if (b != null) b.IsEnabled = (int)b.Tag < 0 ? i > 0 : i < star.Order.Count - 1; }
        }
        void StarPage()
        {
            settingUp = true; bool g = choice == ThemeChoice.Glass; Get<CheckBox>("StarShown").IsChecked = star.Shown; Get<CheckBox>("StarLocked").IsChecked = star.Locked; Get<CheckBox>("RunStart").IsChecked = StartsWithWindows(); Get<CheckBox>("RunTray").IsChecked = stay; Get<CheckBox>("StarMoving").IsChecked = star.Moving; Get<CheckBox>("StarHover").IsChecked = star.Hover; Get<CheckBox>("StarTop").IsChecked = star.Top; Get<CheckBox>("StarThrough").IsChecked = star.Through; Get<CheckBox>("StarThrough").IsEnabled = star.Top; foreach (RadioButton z in Get<StackPanel>("StarSizes").Children) z.IsChecked = (int)z.Tag == star.Size; Get<CheckBox>("UseCard").IsChecked = useCard; Get<Slider>("StarOpacity").Value = g ? star.Frost : star.Solid; Text("StarAmount").Text = (g ? star.Frost : star.Solid) + "%"; settingUp = false;
            Text("StarFull").Text = g ? "Frosted" : "Solid"; Get<StackPanel>("StarMovingPart").Visibility = Show(g); Get<Border>("PlaceCard").Visibility = Show(star.On.Contains("weather")); Get<Border>("ServerCard").Visibility = Show(star.On.Contains("servers")); Text("PlaceNow").Text = place == null ? "Which town or city should it show?" : "Showing the weather for " + place.Name;
        }
        void FindPlace()
        {
            string typed = Get<TextBox>("PlaceText").Text.Trim(); if (typed.Length < 2) return; StackPanel list = Get<StackPanel>("PlaceList"); Button find = Get<Button>("PlaceFind"); find.IsEnabled = false; list.Children.Clear(); Action<string> tell = delegate(string s) { list.Children.Clear(); TextBlock t = new TextBlock { Text = s, TextWrapping = TextWrapping.Wrap }; list.Children.Add(t); };
            ThreadPool.QueueUserWorkItem(delegate
            {
                List<Place> found = null; string wrong = null; try { found = Weather.Find(typed); } catch (Exception e) { wrong = e.Message; }
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    find.IsEnabled = true; if (found == null) { App.Log("weather place: " + wrong); tell("The weather service could not be reached. Try again in a moment."); return; } if (found.Count == 0) { tell("No place by that name was found. Try the nearest bigger town."); return; } list.Children.Clear();
                    foreach (Place one in found) { Place mine = one; Button b = new Button { Content = mine.Name, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 6) }; b.SetResourceReference(FrameworkElement.StyleProperty, "Btn"); b.Click += delegate { place = mine; Settings.Set("weather.place", mine.Name.Replace('|', ' ') + "|" + mine.Latitude.ToString(CultureInfo.InvariantCulture) + "|" + mine.Longitude.ToString(CultureInfo.InvariantCulture)); sky = null; skyAsked++; skyBusy = false; skyNext = DateTime.MinValue; list.Children.Clear(); Get<TextBox>("PlaceText").Text = ""; StarPage(); skyFailed = false; gazer.Sky(null, true, false); WeatherTime(); }; list.Children.Add(b); }
                }));
            });
        }
        void WeatherTime()        // every 20 minutes, and only while the section is on the desktop
        {
            if (place == null || skyBusy || !StarWanted || !star.On.Contains("weather") || DateTime.UtcNow < skyNext) return; skyBusy = true; Place p = place; int mine = skyAsked; bool metric = RegionInfo.CurrentRegion.IsMetric;
            ThreadPool.QueueUserWorkItem(delegate { Sky s = null; string wrong = null; try { s = Weather.At(p, metric); } catch (Exception e) { wrong = e.Message; } Window.Dispatcher.BeginInvoke(new Action(delegate { if (mine != skyAsked) return; skyBusy = false; skyNext = DateTime.UtcNow.AddMinutes(s == null ? 3 : 20); if (s == null) { App.Log("weather: " + wrong); if (DateTime.UtcNow - skyGot > TimeSpan.FromHours(2)) { sky = null; skyFailed = true; gazer.Sky(null, true, true); } return; } sky = s; skyGot = DateTime.UtcNow; skyFailed = false; gazer.Sky(s, true, false); })); });
        }
    }
}
