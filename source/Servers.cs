// Starlit Observatory - the servers you add yourself: whether they answer, and buttons that open something for them.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Observatory
{
    public class Door { public string Name = ""; public int Number; public double Took = double.NaN; public int Missed; public bool Down { get { return Missed >= 2; } } }        // one port. Took: milliseconds, NaN while unknown
    public class Launch { public string Name = "", Program = "", Arguments = "", Secret = ""; }        // Secret: encrypted by Windows, see Safe
    public class Server
    {
        public string Name = "", Address = ""; public List<Door> Doors = new List<Door>(); public bool Tell; public List<Launch> Launches = new List<Launch>(); public bool Known; public DateTime Away;
        public bool Down { get { return Known && Doors.Any(d => d.Down); } }
        public string State { get { if (!Known) return "…"; List<Door> down = Doors.Where(d => d.Down).ToList(); return down.Count == 0 ? "Up" : down.Count == Doors.Count ? "Down" : (down.All(d => d.Name.Length > 0) ? string.Join(", ", down.Select(d => d.Name).ToArray()) : down.Count + " of " + Doors.Count) + " down"; } }        // port numbers stay out of sight; pictures of Stargazer get shared

        // Takes one round of answers: milliseconds for each port, or less than zero for no answer. Gives back 1 when the server came back, -1 when it went away, 0 otherwise.
        // One missed answer means little, so it takes two in a row; what is found the very first time counts at once, and isn't news.
        public int Take(double[] took, DateTime now)
        {
            bool was = Down, first = !Known; for (int i = 0; i < Doors.Count && i < took.Length; i++) { Door d = Doors[i]; if (took[i] >= 0) { d.Took = took[i]; d.Missed = 0; } else { d.Missed = first ? 2 : Math.Min(2, d.Missed + 1); if (d.Down) d.Took = double.NaN; } }
            Known = true; if (Down && !was) Away = now; return first || was == Down ? 0 : Down ? -1 : 1;
        }
        public bool Doubtful { get { return Known && Doors.Any(d => d.Missed == 1); } }
    }

    public static class Safe        // Windows encrypts it for this Windows account on this PC; copied anywhere else it can't be read
    {
        [StructLayout(LayoutKind.Sequential)] struct Blob { public int Size; public IntPtr Data; }
        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptProtectData(ref Blob a, string what, IntPtr more, IntPtr none, IntPtr ask, int flags, out Blob b);
        [DllImport("crypt32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool CryptUnprotectData(ref Blob a, IntPtr what, IntPtr more, IntPtr none, IntPtr ask, int flags, out Blob b);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);
        static byte[] Pass(byte[] given, bool close)
        {
            Blob a = new Blob { Size = given.Length, Data = Marshal.AllocHGlobal(Math.Max(1, given.Length)) }, b;
            try { Marshal.Copy(given, 0, a.Data, given.Length); if (!(close ? CryptProtectData(ref a, "Starlit Observatory", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out b) : CryptUnprotectData(ref a, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 1, out b))) throw new Win32Exception(Marshal.GetLastWin32Error()); }
            finally { for (int i = 0; i < given.Length; i++) Marshal.WriteByte(a.Data, i, 0); Marshal.FreeHGlobal(a.Data); }
            try { byte[] o = new byte[b.Size]; Marshal.Copy(b.Data, o, 0, b.Size); return o; } finally { LocalFree(b.Data); }
        }
        public static string Close(string plain) { return plain.Length == 0 ? "" : Convert.ToBase64String(Pass(Encoding.UTF8.GetBytes(plain), true)); }
        public static string Open(string closed) { return closed.Length == 0 ? "" : Encoding.UTF8.GetString(Pass(Convert.FromBase64String(closed), false)); }
    }

    public static class Servers
    {
        // ---- keeping them: servers apart by /, their parts by |, buttons by ; and a button's parts by , with everything in between escaped
        static string E(string s) { return Uri.EscapeDataString(s); } static string U(string s) { return Uri.UnescapeDataString(s); }
        public static string Write(IEnumerable<Server> all) { return string.Join("/", all.Select(s => string.Join("|", new string[] { E(s.Name), E(s.Address), E(Ports(s.Doors)), s.Tell ? "1" : "0", string.Join(";", s.Launches.Select(l => string.Join(",", new string[] { E(l.Name), E(l.Program), E(l.Arguments), E(l.Secret) })).ToArray()) })).ToArray()); }
        public static List<Server> Read(string kept)
        {
            List<Server> o = new List<Server>(); foreach (string x in kept.Split('/')) { string[] p = x.Split('|'); string wrong; if (p.Length != 5) continue; Server s = new Server { Name = U(p[0]), Address = U(p[1]), Doors = Ports(U(p[2]), out wrong), Tell = p[3] == "1" }; if (s.Address.Length == 0 || s.Doors.Count == 0) continue; foreach (string y in p[4].Split(';')) { string[] l = y.Split(','); if (l.Length == 4) s.Launches.Add(new Launch { Name = U(l[0]), Program = U(l[1]), Arguments = U(l[2]), Secret = U(l[3]) }); } o.Add(s); }
            return o;
        }
        // "80, Name 443"
        public static string Ports(List<Door> all) { return string.Join(", ", all.Select(d => (d.Name + " " + d.Number).Trim()).ToArray()); }
        public static List<Door> Ports(string typed, out string wrong)
        {
            wrong = null; List<Door> o = new List<Door>(); foreach (string x in typed.Split(',', ';', '\n')) { string s = x.Trim(); if (s.Length == 0) continue; Match m = Regex.Match(s, @"^(?:(.*?)[\s:=]+)?([0-9]{1,5})$"); int n; if (!m.Success || !int.TryParse(m.Groups[2].Value, out n) || n < 1 || n > 65535) { wrong = "\"" + s + "\" isn't a port. A port is a number from 1 to 65535."; continue; } if (!o.Any(d => d.Number == n)) o.Add(new Door { Name = m.Groups[1].Value.Trim(), Number = n }); }
            return o;
        }
        // Someone may paste a web address, or address:port
        public static string Address(string typed, out int port)
        {
            port = 0; string s = typed.Trim(); Uri u; if (s.Contains("://") && Uri.TryCreate(s, UriKind.Absolute, out u) && u.Host.Length > 0) { port = u.Port > 0 ? u.Port : 0; return u.Host.Trim('[', ']'); }
            Match m = Regex.Match(s, @"^([^:/\s]+):([0-9]{1,5})/?$"); if (m.Success) { port = int.Parse(m.Groups[2].Value); return m.Groups[1].Value; } return s.Trim('/');
        }

        // ---- asking: all at once, so one that doesn't answer doesn't hold up the others
        public static double[][] Ask(List<KeyValuePair<string, int[]>> all, int wait)
        {
            double[][] o = all.Select(a => a.Value.Select(p => -1.0).ToArray()).ToArray(); List<TcpClient> open = new List<TcpClient>(); int left = all.Sum(a => a.Value.Length); if (left == 0) return o; bool over = false; ManualResetEvent done = new ManualResetEvent(false); Stopwatch t = Stopwatch.StartNew();
            for (int i = 0; i < all.Count; i++) for (int j = 0; j < all[i].Value.Length; j++)
                {
                    int a = i, b = j; IPAddress ip; TcpClient c = IPAddress.TryParse(all[i].Key, out ip) && ip.AddressFamily == AddressFamily.InterNetworkV6 ? new TcpClient(AddressFamily.InterNetworkV6) : new TcpClient(); open.Add(c); double from = t.Elapsed.TotalMilliseconds;
                    AsyncCallback heard = delegate(IAsyncResult r) { double ms = -1; try { c.EndConnect(r); ms = t.Elapsed.TotalMilliseconds - from; } catch (SocketException) { } catch (ObjectDisposedException) { } catch (NullReferenceException) { } catch (InvalidOperationException) { } lock (o) { if (!over) { o[a][b] = ms; if (--left == 0) done.Set(); } } };
                    try { c.BeginConnect(all[i].Key, all[i].Value[j], heard, null); } catch (Exception e) { if (!(e is SocketException || e is ArgumentException || e is InvalidOperationException)) throw; lock (o) { if (!over && --left == 0) done.Set(); } }
                }
            done.WaitOne(wait); double[][] copy; lock (o) { over = true; copy = o.Select(x => (double[])x.Clone()).ToArray(); } done.Dispose(); foreach (TcpClient c in open) try { c.Close(); } catch (SocketException) { } return copy;
        }

        // ---- opening
        public static bool Web(string s) { return s.StartsWith("http://", StringComparison.OrdinalIgnoreCase) || s.StartsWith("https://", StringComparison.OrdinalIgnoreCase); }
        // {password} becomes the password as one argument, whatever is in it
        public static string Line(string arguments, string secret) { return Regex.Replace(arguments, "\"?\\{password\\}\"?", delegate { return "\"" + Regex.Replace(Regex.Replace(secret, "(\\\\*)\"", "$1$1\\\""), "(\\\\+)$", "$1$1") + "\""; }, RegexOptions.IgnoreCase); }
        public static string Open(Launch l)        // gives back what went wrong, or null. The arguments are never written to the log, because the password may be in them
        {
            try
            {
                string p = Environment.ExpandEnvironmentVariables(l.Program.Trim().Trim('"')); ProcessStartInfo i = new ProcessStartInfo(p) { UseShellExecute = true };
                if (!Web(p)) { if (Path.IsPathRooted(p)) { if (!File.Exists(p) && !Directory.Exists(p)) return "\"" + p + "\" isn't there anymore."; i.WorkingDirectory = Path.GetDirectoryName(p); } string s = ""; if (l.Arguments.IndexOf("{password}", StringComparison.OrdinalIgnoreCase) >= 0) try { s = Safe.Open(l.Secret); } catch (Exception) { return "The saved password can't be read here. Type it again on the Stargazer page."; } i.Arguments = Line(l.Arguments, s); }
                using (Process.Start(i)) { } return null;
            }
            catch (Win32Exception e) { return e.NativeErrorCode == 1223 ? null : e.Message; } catch (InvalidOperationException e) { return e.Message; } catch (ArgumentException e) { return e.Message; } catch (IOException e) { return e.Message; }
        }
    }

    public partial class Hub
    {
        List<Server> servers = new List<Server>(); Server editing, draft; bool asking; DateTime askNext, askedLast, calmUntil; readonly DispatcherTimer askTime = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(3) };
        bool Watched { get { return servers.Count > 0 && star.On.Contains("servers"); } }        // also while nothing is on the screen, or the history would have gaps
        readonly Uptime uptime = new Uptime(Path.Combine(App.DataFolder(), "server-history.txt")); bool checking;
        void CheckServers() { if (servers.Count == 0 || checking) return; checking = true; askNext = DateTime.MinValue; gazer.Checking = true; ServerStates(); AskServers(); if (!asking) Checked(); }        // by hand; when a round is on its way already, its answer will do
        void Checked() { if (!checking) return; checking = gazer.Checking = false; ServerStates(); }
        void ServersSetUp() { servers = Servers.Read(Settings.Get("servers", "")); Get<Button>("ServerCheck").Click += delegate { CheckServers(); }; askTime.Tick += delegate { AskServers(); }; askTime.Start(); Get<Button>("ServerAdd").Click += delegate { Edit(null); }; ServerList(); }
        void ServersChanged() { Settings.Set("servers", Servers.Write(servers)); askNext = DateTime.MinValue; ServerList(); ShowServers(); AskServers(); }
        void ShowServers() { if (star.Shown) gazer.Servers(servers, OpenFor); }
        void OpenFor(Server s, Launch l) { string wrong = Servers.Open(l); if (wrong != null) { App.Log("opening something for a server: " + (wrong.StartsWith("\"") ? "the file is gone" : wrong)); tray.Tell((l.Name.Length > 0 ? l.Name : s.Name) + " didn't open", wrong, delegate { Get<RadioButton>("GoStar").IsChecked = true; Open(); }); } }
        void AskServers()        // every half minute; again after a few seconds when one didn't answer
        {
            DateTime n = DateTime.UtcNow; if (asking || n < askNext || !Watched) return; if (askedLast != DateTime.MinValue && n - askedLast > TimeSpan.FromMinutes(2)) calmUntil = n.AddMinutes(1); askedLast = n;        // after sleep the network needs a moment, so that isn't reported
            bool net; try { net = NetworkInterface.GetIsNetworkAvailable(); } catch (NetworkInformationException) { net = true; } List<Server> mine = servers.ToList(); if (!net && !mine.All(s => s.Address == "localhost" || s.Address.StartsWith("127."))) { askNext = n.AddSeconds(15); foreach (Server s in mine) { s.Known = false; uptime.Skip(Uptime.Key(s)); } ServerStates(); return; }
            asking = true; askNext = n.AddSeconds(30); List<KeyValuePair<string, int[]>> all = mine.Select(s => new KeyValuePair<string, int[]>(s.Address, s.Doors.Select(d => d.Number).ToArray())).ToList();
            ThreadPool.QueueUserWorkItem(delegate
            {
                double[][] got = null; try { got = Servers.Ask(all, 2500); } catch (Exception e) { App.Log("asking the servers: " + e.Message); }
                Window.Dispatcher.BeginInvoke(new Action(delegate
                {
                    asking = false; if (got == null) foreach (Server s in mine) uptime.Skip(Uptime.Key(s)); if (got == null || leaving) { Checked(); return; } bool calm = DateTime.UtcNow < calmUntil; HashSet<string> counted0 = new HashSet<string>();
                    for (int i = 0; i < mine.Count; i++)
                    {
                        Server s = mine[i]; string key = Uptime.Key(s); if (!servers.Contains(s) || calm && got[i].Any(v => v < 0)) { uptime.Skip(key); continue; } int news = s.Take(got[i], DateTime.Now); if (counted0.Add(key)) { uptime.Took(key, s.Down, s.Doubtful, DateTime.UtcNow); if (news < 0) uptime.Went(key, s.Away); else if (news > 0) uptime.Back(key, DateTime.Now); } if (!s.Tell || news == 0) continue; Server who = s; Action show = delegate { Get<RadioButton>("GoStar").IsChecked = true; Open(); };
                        if (news < 0) tray.Tell(s.Name + " isn't answering", s.Doors.Count > 1 && s.State != "Down" ? s.State.Substring(0, s.State.Length - 5) + " stopped answering." : "It stopped answering at " + s.Away.ToString("t") + ".", show); else tray.Tell(s.Name + " is back", "It was away for " + For(DateTime.Now - s.Away) + ".", show);
                    }
                    if (mine.Any(s => s.Doubtful)) askNext = DateTime.UtcNow.AddSeconds(5); uptime.Save(false); checking = gazer.Checking = false; ServerStates(); if (servers.Any(s => !mine.Contains(s))) askNext = DateTime.MinValue;
                }));
            });
        }
        internal static string For(TimeSpan t) { return t.TotalMinutes < 1.5 ? "about a minute" : t.TotalMinutes < 90 ? Math.Round(t.TotalMinutes) + " minutes" : t.TotalHours < 36 ? Math.Round(t.TotalHours) + " hours" : Math.Round(t.TotalDays) + " days"; }

        // ---- the list and the form on the Stargazer page
        readonly Dictionary<Server, TextBlock> serverStates = new Dictionary<Server, TextBlock>(), serverPast = new Dictionary<Server, TextBlock>();
        string PastOf(Server s) { return uptime.Say(Uptime.Key(s), s.Down, DateTime.Now); }
        void ServerStates() { foreach (KeyValuePair<Server, TextBlock> x in serverStates) { x.Value.Text = checking ? "Checking…" : x.Key.State; x.Value.SetResourceReference(TextBlock.ForegroundProperty, x.Key.Down ? "Bad" : "TextDim"); } foreach (KeyValuePair<Server, TextBlock> x in serverPast) { string t = PastOf(x.Key); x.Value.Text = t; x.Value.Visibility = Show(t.Length > 0); } Get<Button>("ServerCheck").IsEnabled = !checking; ShowServers(); }
        static Button Small(string s, string spoken, double left) { Button b = new Button { Content = s, Height = 28, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(left, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center }; b.SetResourceReference(FrameworkElement.StyleProperty, "Btn"); System.Windows.Automation.AutomationProperties.SetName(b, spoken); return b; }
        static void Twice(Button b, Action sure) { DispatcherTimer t = new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) }; object was = b.Content; t.Tick += delegate { t.Stop(); b.Content = was; }; b.Click += delegate { if (t.IsEnabled) { t.Stop(); sure(); } else { b.Content = "Sure?"; t.Start(); } }; }        // a second click within four seconds
        void ServerList()
        {
            StackPanel p = Get<StackPanel>("ServerRows"); p.Children.Clear(); serverStates.Clear(); serverPast.Clear(); Get<Button>("ServerCheck").Visibility = Show(servers.Count > 0 && draft == null); Get<Button>("ServerAdd").Visibility = Show(draft == null); Get<StackPanel>("ServerForm").Visibility = Show(draft != null);
            foreach (Server one in servers)
            {
                Server s = one; DockPanel d = new DockPanel { Margin = new Thickness(0, 0, 0, 10) }; Button gone = Small("Remove", "Remove " + s.Name, 6), edit = Small("Edit", "Edit " + s.Name, 6); Twice(gone, delegate { servers.Remove(s); if (editing == s) { editing = draft = null; } ServersChanged(); }); edit.Click += delegate { Edit(s); };
                DockPanel.SetDock(gone, Dock.Right); d.Children.Add(gone); DockPanel.SetDock(edit, Dock.Right); d.Children.Add(edit); if (servers.IndexOf(s) > 0) { Button up = Small("Move up", "Move " + s.Name + " up", 6); up.Click += delegate { int i = servers.IndexOf(s); if (i < 1) return; servers.RemoveAt(i); servers.Insert(i - 1, s); ServersChanged(); }; DockPanel.SetDock(up, Dock.Right); d.Children.Add(up); }
                TextBlock state = new TextBlock { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 8, 0) }; DockPanel.SetDock(state, Dock.Right); d.Children.Add(state); serverStates[s] = state; StackPanel t = new StackPanel { VerticalAlignment = VerticalAlignment.Center }; t.Children.Add(new TextBlock { Text = s.Name, TextTrimming = TextTrimming.CharacterEllipsis, TextWrapping = TextWrapping.NoWrap }); TextBlock was = Words("", "Dim", null); serverPast[s] = was; t.Children.Add(was); d.Children.Add(t); p.Children.Add(d);
            }
            if (servers.Count == 0 && draft == null) { TextBlock t = Words("None yet. Add a game server, a media server or anything else that answers on a port.", "Dim", null); t.Margin = new Thickness(0, 0, 0, 10); p.Children.Add(t); } ServerStates();
        }
        void Edit(Server s)
        {
            editing = s; draft = s == null ? new Server() : Servers.Read(Servers.Write(new Server[] { s }))[0]; ServerList(); Form(null);
        }
        static TextBox Box(StackPanel p, string label, string value, string hint, UIElement beside)
        {
            p.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 8, 0, 4) }); TextBox b = new TextBox { Text = value }; b.SetResourceReference(FrameworkElement.StyleProperty, "Write"); System.Windows.Automation.AutomationProperties.SetName(b, label); DockPanel d = new DockPanel(); System.Windows.Input.KeyboardNavigation.SetTabNavigation(d, System.Windows.Input.KeyboardNavigationMode.Local); b.TabIndex = 1; if (beside != null) { DockPanel.SetDock(beside, Dock.Right); System.Windows.Input.KeyboardNavigation.SetTabIndex(beside, 2); d.Children.Add(beside); } d.Children.Add(b); p.Children.Add(d);
            if (hint != null) { TextBlock t = Words(hint, "Dim", null); t.Margin = new Thickness(0, 3, 0, 0); p.Children.Add(t); } return b;
        }
        void Form(string focus)
        {
            StackPanel p = Get<StackPanel>("ServerForm"); p.Children.Clear(); Server s = draft; if (s == null) return; List<Action> keep = new List<Action>(); TextBlock title = Words(editing == null ? "New server" : "Edit " + editing.Name, "Title", null); p.Children.Add(title);
            TextBox name = Box(p, "Name", s.Name, null, null), address = Box(p, "Address", s.Address, "A name or a number, such as 192.168.1.20. For a server on this PC, use 127.0.0.1.", null); string typed = portsTyped ?? Servers.Ports(s.Doors); TextBox ports = Box(p, "Ports", typed, "The server's own settings or manual say which. Separate several with commas, and put a name before each to see which one is down.", null);
            CheckBox tell = new CheckBox { Content = "Tell me when it goes down or comes back", IsChecked = s.Tell, Margin = new Thickness(0, 6, 0, 0) }; tell.SetResourceReference(FrameworkElement.StyleProperty, "Check"); p.Children.Add(tell); keep.Add(delegate { s.Name = name.Text.Trim(); s.Address = address.Text.Trim(); portsTyped = ports.Text; s.Tell = tell.IsChecked == true; });
            TextBlock about = Words("Buttons", "Title", null); about.Margin = new Thickness(0, 14, 0, 0); p.Children.Add(about); p.Children.Add(Words("Each one opens a program or a web page from Stargazer.", "Dim", null));
            foreach (Launch one in s.Launches)
            {
                Launch l = one; StackPanel q = new StackPanel(); Border card = new Border { Child = q, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Padding = new Thickness(14, 6, 14, 14), Margin = new Thickness(0, 10, 0, 0) }; card.SetResourceReference(Border.BorderBrushProperty, "ButtonEdge"); p.Children.Add(card);
                Button browse = Small("Browse…", "Browse for the program", 8), drop = Small("Remove button", "Remove this button", 0); browse.Height = 32; TextBox n = Box(q, "Button text", l.Name, null, null), g = Box(q, "Program or web address", l.Program, null, browse), a = Box(q, "Launch options", l.Arguments, "Optional. Write {password} where the password below should go.", null);
                browse.Click += delegate { Microsoft.Win32.OpenFileDialog f = new Microsoft.Win32.OpenFileDialog { Filter = "Programs|*.exe;*.lnk;*.bat;*.cmd|All files|*.*", CheckFileExists = true }; if (f.ShowDialog(Window) == true) g.Text = f.FileName; };
                q.Children.Add(new TextBlock { Text = "Password", Margin = new Thickness(0, 8, 0, 4) }); PasswordBox w = new PasswordBox(); w.SetResourceReference(FrameworkElement.StyleProperty, "Secret"); System.Windows.Automation.AutomationProperties.SetName(w, "Password"); q.Children.Add(w); TextBlock had = Words("", "Dim", null); had.Margin = new Thickness(0, 3, 0, 0); q.Children.Add(had);
                Action say = delegate { had.Text = l.Secret.Length > 0 && w.Password.Length == 0 ? "One is saved. Leave this empty to keep it." : "Optional. Windows encrypts it for your account on this PC."; }; say(); w.PasswordChanged += delegate { say(); };
                keep.Add(delegate { l.Name = n.Text.Trim(); l.Program = g.Text.Trim(); l.Arguments = a.Text.Trim(); if (w.Password.Length > 0) l.Secret = Safe.Close(w.Password); else if (l.Arguments.IndexOf("{password}", StringComparison.OrdinalIgnoreCase) < 0) l.Secret = ""; }); drop.HorizontalAlignment = HorizontalAlignment.Left; drop.Margin = new Thickness(0, 12, 0, 0); drop.Click += delegate { foreach (Action k in keep) k(); s.Launches.Remove(l); Form(null); }; q.Children.Add(drop); if (focus == "button" && l == s.Launches[s.Launches.Count - 1]) n.Loaded += delegate { n.Focus(); card.BringIntoView(); };
            }
            Button more = Small("Add a button", "Add a button", 0); more.HorizontalAlignment = HorizontalAlignment.Left; more.Margin = new Thickness(0, 10, 0, 0); more.Click += delegate { foreach (Action k in keep) k(); Launch last = s.Launches.LastOrDefault(); s.Launches.Add(last == null || Servers.Web(last.Program) ? new Launch() : new Launch { Program = last.Program, Arguments = last.Arguments }); Form("button"); }; p.Children.Add(more);        // the next one is often the same program with another account
            TextBlock wrong = Words("", null, "Bad"); wrong.Margin = new Thickness(0, 12, 0, 0); wrong.Visibility = Visibility.Collapsed; p.Children.Add(wrong); StackPanel end = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 14, 0, 0) }; Button save = new Button { Content = "Save" }, no = Small("Cancel", "Cancel", 8); save.SetResourceReference(FrameworkElement.StyleProperty, "BtnPrimary"); no.Height = double.NaN; no.VerticalAlignment = VerticalAlignment.Stretch; end.Children.Add(save); end.Children.Add(no); p.Children.Add(end);
            no.Click += delegate { portsTyped = null; editing = draft = null; ServerList(); };
            save.Click += delegate
            {
                foreach (Action k in keep) k(); string w; int port; string at = Servers.Address(s.Address, out port); List<Door> doors = Servers.Ports(portsTyped, out w); if (doors.Count == 0 && w == null && port > 0) doors.Add(new Door { Number = port });
                if (at.Length == 0) w = "The address is missing."; else if (w == null && doors.Count == 0) w = "Which port should it look at?"; Launch empty = s.Launches.FirstOrDefault(l => l.Program.Length == 0); if (w == null && empty != null) w = "The button \"" + (empty.Name.Length > 0 ? empty.Name : "without a text") + "\" has no program or web address yet."; Launch bare = s.Launches.FirstOrDefault(l => l.Secret.Length > 0 && l.Arguments.IndexOf("{password}", StringComparison.OrdinalIgnoreCase) < 0); if (w == null && bare != null && !Servers.Web(bare.Program)) w = "The button \"" + bare.Name + "\" has a password, but {password} isn't in its launch options, so it wouldn't be used.";
                if (w != null) { wrong.Text = w; wrong.Visibility = Visibility.Visible; wrong.UpdateLayout(); end.BringIntoView(); return; }
                s.Address = at; s.Doors = doors; if (s.Name.Length == 0) s.Name = at; foreach (Launch l in s.Launches) if (l.Name.Length == 0) l.Name = "Open " + s.Name; int i = editing == null ? -1 : servers.IndexOf(editing); if (i < 0) servers.Add(s); else servers[i] = s; portsTyped = null; editing = draft = null; ServersChanged();
            };
            if (focus == null && editing == null && s.Name.Length == 0) name.Loaded += delegate { name.Focus(); name.BringIntoView(); };
        }
        string portsTyped;
    }
}
