// Starlit Observatory - counting while the app is closed. Optional, and only there when it was switched on.
// Switching it on puts a copy of this program in Program Files, where only an administrator can change it, and adds a Windows task that starts it
// with admin rights when you sign in. It writes only into its own folder and it takes no orders: the window can listen to it, nothing more.
// Switching it off removes the task and the folder.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Reflection;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;

namespace Observatory
{
    public static class Background
    {
        public const int Version = 3;        // raise this when the tracker itself changes; the window then offers to update it
        const string Task = "Starlit Observatory Tracker", Alone = @"Global\StarlitObservatory.Tracker", End = @"Global\StarlitObservatory.Tracker.End";
#if DEMO
        public static string Folder { get { return Path.Combine(App.DataFolder(), "DemoTracker"); } }
#else
        public static string Folder { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Starlit Observatory"); } }
#endif
        public static string Exe { get { return Path.Combine(Folder, "Starlit Observatory Tracker.exe"); } }
        public static string Days { get { return Path.Combine(Folder, "Days"); } }
        public static bool Installed { get { return File.Exists(Exe); } }
        public static string PipeName(string sid) { return "StarlitObservatory.Tracker." + sid; }
        static string Me() { using (WindowsIdentity i = WindowsIdentity.GetCurrent()) return i.User.Value; }
        static void Note(string s) { try { string f = Path.Combine(Folder, "log.txt"); if (File.Exists(f) && new FileInfo(f).Length > 100000) File.Delete(f); File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss ") + s + "\r\n"); } catch (IOException) { } catch (UnauthorizedAccessException) { } }

        // ---- switching on and off; asked by the window, done with admin rights
        public static string Ask(bool on)        // null when it worked
        {
            ProcessStartInfo s = new ProcessStartInfo(Assembly.GetExecutingAssembly().Location, on ? "--background-on " + Me() : "--background-off") { UseShellExecute = true, WindowStyle = ProcessWindowStyle.Hidden };
#if !DEMO
            s.Verb = "runas";
#endif
            try { using (Process p = Process.Start(s)) { p.WaitForExit(); return p.ExitCode == 0 ? null : Why(p.ExitCode, on); } }
            catch (Win32Exception e) { return e.NativeErrorCode == 1223 ? "Nothing was changed, because Windows didn't get a Yes." : "Windows could not do that: " + e.Message; }
        }
        static string Why(int code, bool on)
        {
            if (!on) return code == 5 ? "The tracker is off, but its folder could not be removed: " + Folder : "Background tracking could not be switched off completely.";
            return code == 2 ? "The tracker could not be copied to Program Files." : code == 3 ? "Windows did not accept the task that starts the tracker." : code == 4 ? "The tracker is set up but did not start. It should start when you next sign in." : "Background tracking could not be switched on.";
        }
        public static int SwitchOn(string sid)
        {
            bool had = Installed; try { sid = new SecurityIdentifier(sid).Value; } catch (ArgumentException) { return 1; }
            try { EndTracker(); Directory.CreateDirectory(Folder); if ((File.GetAttributes(Folder) & FileAttributes.ReparsePoint) != 0) return 2; File.Copy(Assembly.GetExecutingAssembly().Location, Exe, true); } catch (IOException) { return 2; } catch (UnauthorizedAccessException) { return 2; }
#if DEMO
            Process.Start(new ProcessStartInfo(Exe, "--background") { UseShellExecute = false }); return 0;
#else
            string xml = Path.Combine(Folder, "task.xml");
            try { File.WriteAllText(xml, TaskXml(sid, Exe), Encoding.Unicode); if (Schedule("/Create /F /TN \"" + Task + "\" /XML \"" + xml + "\"") != 0) { if (!had) Remove(); return 3; } } catch (IOException) { return 3; } finally { try { File.Delete(xml); } catch (IOException) { } }
            if (Schedule("/Run /TN \"" + Task + "\"") != 0) return 4; for (int i = 0; i < 50; i++) { if (Running()) return 0; Thread.Sleep(200); } return 4;
#endif
        }
        public static int SwitchOff() { EndTracker(); int code = Schedule("/Delete /F /TN \"" + Task + "\""); if (code != 0 && Schedule("/Query /TN \"" + Task + "\"") == 0) return 1; return Remove() ? 0 : 5; }
        static bool Remove()
        {
            for (int i = 0; i < 25; i++) { try { if (!Directory.Exists(Folder)) return true; foreach (string f in new string[] { Exe, Path.Combine(Folder, "log.txt"), Path.Combine(Folder, "task.xml") }) File.Delete(f); if (Directory.Exists(Days)) { foreach (string f in Directory.GetFiles(Days)) if (f.EndsWith(".txt") || f.EndsWith(".new")) File.Delete(f); Directory.Delete(Days); } Directory.Delete(Folder); return true; } catch (IOException) { } catch (UnauthorizedAccessException) { } Thread.Sleep(200); }        // only its own files, so anything else put there is left alone
            return false;
        }
        static int Schedule(string what)
        {
#if DEMO
            return what.StartsWith("/Query") ? 1 : 0;
#else
            try { using (Process p = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe"), what) { UseShellExecute = false, CreateNoWindow = true })) { p.WaitForExit(); return p.ExitCode; } } catch (Win32Exception) { return -1; }
#endif
        }
        public static string TaskXml(string sid, string exe)
        {
            string who = sid; try { who = new SecurityIdentifier(sid).Translate(typeof(NTAccount)).Value; } catch (IdentityNotMappedException) { } catch (SystemException) { }
            return "<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n<RegistrationInfo><Author>Starlit Observatory</Author><Description>Counts which apps write to your drives, for Starlit Observatory. Switch it off on the Write Trails page of the app.</Description></RegistrationInfo>\r\n"
                + "<Triggers><LogonTrigger><Enabled>true</Enabled><UserId>" + System.Security.SecurityElement.Escape(who) + "</UserId></LogonTrigger></Triggers>\r\n<Principals><Principal id=\"Author\"><UserId>" + sid + "</UserId><LogonType>InteractiveToken</LogonType><RunLevel>HighestAvailable</RunLevel></Principal></Principals>\r\n"
                + "<Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><AllowHardTerminate>true</AllowHardTerminate><StartWhenAvailable>true</StartWhenAvailable><RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable><IdleSettings><StopOnIdleEnd>false</StopOnIdleEnd><RestartOnIdle>false</RestartOnIdle></IdleSettings><AllowStartOnDemand>true</AllowStartOnDemand><Enabled>true</Enabled><Hidden>false</Hidden><RunOnlyIfIdle>false</RunOnlyIfIdle><WakeToRun>false</WakeToRun><ExecutionTimeLimit>PT0S</ExecutionTimeLimit><Priority>5</Priority><RestartOnFailure><Interval>PT1M</Interval><Count>3</Count></RestartOnFailure></Settings>\r\n"
                + "<Actions Context=\"Author\"><Exec><Command>" + System.Security.SecurityElement.Escape(exe) + "</Command><Arguments>--background</Arguments></Exec></Actions>\r\n</Task>\r\n";
        }
        static bool Running() { try { using (Mutex.OpenExisting(Alone, MutexRights.Synchronize)) return true; } catch (WaitHandleCannotBeOpenedException) { return false; } catch (UnauthorizedAccessException) { return true; } }
        static void EndTracker()
        {
            try { using (EventWaitHandle e = EventWaitHandle.OpenExisting(End, EventWaitHandleRights.Modify)) e.Set(); } catch (WaitHandleCannotBeOpenedException) { } catch (UnauthorizedAccessException) { } for (int i = 0; i < 50 && Running(); i++) Thread.Sleep(200);
            foreach (Process p in Process.GetProcessesByName(Path.GetFileNameWithoutExtension(Exe))) using (p) try { if (string.Equals(p.MainModule.FileName, Exe, StringComparison.OrdinalIgnoreCase)) { p.Kill(); p.WaitForExit(5000); } } catch (Win32Exception) { } catch (InvalidOperationException) { }        // only if asking did not help
            Trace.StopByName("StarlitObservatoryWrites"); Trace.StopByName("StarlitObservatoryNames");
        }

        // ---- the tracker
        interface ISource { bool Start(); void Stop(); bool Running { get; } string Problem { get; } long Lost { get; } void Snapshot(out List<Total> apps, out List<FileTotal> files); }
#if DEMO
        class Source : ISource { DateTime t = DateTime.UtcNow; public bool Start() { return true; } public void Stop() { } public bool Running { get { return true; } } public string Problem { get { return null; } } public long Lost { get { return 0; } } public void Snapshot(out List<Total> a, out List<FileTotal> f) { double s = (DateTime.UtcNow - t).TotalSeconds * 1e6; a = new List<Total> { new Total { App = "msedge.exe", Drive = "C:", Asked = 3 * s, OnDisk = 2.5 * s }, new Total { App = "Windows: file records", Drive = "C:", Asked = 0, OnDisk = s }, new Total { App = "steam.exe", Drive = "D:", Asked = 9 * s, OnDisk = 8.8 * s } }; f = new List<FileTotal> { new FileTotal { Path = @"D:\Games\update.bin", App = "steam.exe", Asked = 9 * s, OnDisk = 8.8 * s } }; } }
#else
        class Source : ISource { readonly WriteTracker t = new WriteTracker(); public bool Start() { return t.Start(); } public void Stop() { t.Stop(); } public bool Running { get { return t.Running; } } public string Problem { get { return t.Problem; } } public long Lost { get { return t.Lost; } } public void Snapshot(out List<Total> a, out List<FileTotal> f) { t.FindNames(); t.Snapshot(out a, out f, 60); } }
#endif
        static readonly object gate = new object(); static ISource source; static DayLog log; static string trouble; static volatile bool ending; static DateTime began;
        public static int Run()
        {
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e) { Note("CRASH " + e.ExceptionObject); try { Trace.StopByName("StarlitObservatoryWrites"); Trace.StopByName("StarlitObservatoryNames"); } catch { } }; string sid = Me(); EventWaitHandleSecurity only = new EventWaitHandleSecurity(); only.AddAccessRule(new EventWaitHandleAccessRule(Admins(), EventWaitHandleRights.FullControl, AccessControlType.Allow)); bool first, made;
            using (Mutex alone = new Mutex(false, Alone, out first)) using (EventWaitHandle end = new EventWaitHandle(false, EventResetMode.ManualReset, End, out made, only))
            {
                if (!first) return 0; began = DateTime.Now; log = new DayLog(Days, DateTime.Now); Microsoft.Win32.SessionEndingEventHandler bye = delegate { Keep(true); }; Microsoft.Win32.SystemEvents.SessionEnding += bye;
                Thread talk = new Thread(delegate() { Talk(sid); }); talk.IsBackground = true; talk.Priority = ThreadPriority.BelowNormal; talk.Start(); Stopwatch clock = new Stopwatch(); DateTime saved = DateTime.UtcNow;
                while (true)
                {
                    if (source == null || !source.Running)
                    {
                        string was = trouble; ISource s = new Source(); lock (gate) { if (source != null) { source.Stop(); source = null; } if (s.Start()) { source = s; trouble = null; log.NewSession(); clock.Restart(); } else trouble = s.Problem ?? "tracking stopped"; } if (trouble != null && trouble != was) Note(trouble);
                    }
                    if (end.WaitOne(source == null ? 30000 : 10000)) break; Look(clock.Elapsed.TotalMinutes); if (DateTime.UtcNow - saved > TimeSpan.FromMinutes(3)) { Keep(false); saved = DateTime.UtcNow; }
                }
                ending = true; Look(clock.Elapsed.TotalMinutes); Keep(true); Microsoft.Win32.SystemEvents.SessionEnding -= bye; lock (gate) { if (source != null) source.Stop(); source = null; } return 0;
            }
        }
        static SecurityIdentifier Admins()
        {
#if DEMO
            return new SecurityIdentifier(WellKnownSidType.WorldSid, null);
#else
            return new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
#endif
        }
        static List<FileTotal> Look(double minutes) { List<FileTotal> f = new List<FileTotal>(); lock (gate) { if (source == null) return f; List<Total> a; source.Snapshot(out a, out f); log.Take(a, DateTime.Now, minutes < 0 ? log.LastClock : minutes); } return f; }
        static void Keep(bool last) { lock (gate) try { log.Save(); } catch (IOException e) { Note("saving: " + e.Message); } catch (UnauthorizedAccessException e) { Note("saving: " + e.Message); } }

        // One listener at a time: the window of the person who switched this on. The pipe only goes one way.
        static void Talk(string sid)
        {
            PipeSecurity who = new PipeSecurity(); who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny)); who.AddAccessRule(new PipeAccessRule(Admins(), PipeAccessRights.FullControl, AccessControlType.Allow)); who.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(sid), PipeAccessRights.Read | PipeAccessRights.Synchronize, AccessControlType.Allow));
            while (!ending)
            {
                try
                {
                    using (NamedPipeServerStream pipe = new NamedPipeServerStream(PipeName(sid), PipeDirection.Out, 1, PipeTransmissionMode.Byte, PipeOptions.None, 0, 65536, who))
                    {
                        pipe.WaitForConnection(); StreamWriter to = new StreamWriter(pipe, new UTF8Encoding(false), 65536); Action<List<string>> send = delegate(List<string> lines) { foreach (string l in lines) to.WriteLine(l); to.Flush(); };
                        send(new List<string> { "BACK\t" + Version + "\t" + began.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) }); Rounds rounds = new Rounds(); Process me = Process.GetCurrentProcess(); TimeSpan cpu = me.TotalProcessorTime; Stopwatch clock = Stopwatch.StartNew();
                        while (!ending)
                        {
                            string bad; long lost; List<FileTotal> files = Look(-1); List<string> o = new List<string>(); lock (gate) { bad = trouble; lost = source == null ? 0 : source.Lost; o.Add("DAY\t" + log.Day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\t" + log.Minutes.ToString("0.0", CultureInfo.InvariantCulture)); foreach (Total t in log.Today.Values) o.Add("A\t" + Helper.Clean(t.App) + "\t" + t.Drive + "\t" + Helper.N(t.Asked) + "\t" + Helper.N(t.OnDisk)); }
                            foreach (FileTotal f in files) o.Add("F\t" + Helper.Clean(f.Path) + "\t" + Helper.Clean(f.App ?? "") + "\t" + Helper.N(f.Asked) + "\t" + Helper.N(f.OnDisk)); me.Refresh(); TimeSpan now = me.TotalProcessorTime;
                            if (clock.Elapsed.TotalSeconds > 0.5) { o.Add("USE\t" + ((now - cpu).TotalSeconds / clock.Elapsed.TotalSeconds / Environment.ProcessorCount * 100).ToString("0.000", CultureInfo.InvariantCulture) + "\t" + Helper.N(me.WorkingSet64)); cpu = now; clock.Restart(); } if (lost > 0) o.Add("LOST\t" + lost); if (bad != null) o.Add("TROUBLE\t" + Helper.Clean(bad)); o.Add("END"); send(o);
#if !DEMO
                            rounds.Go(send);
#endif
                            Thread.Sleep(2000);
                        }
                    }
                }
                catch (IOException) { Thread.Sleep(300); } catch (Exception e) { Note("talking to the window: " + e.Message); Thread.Sleep(5000); }
            }
        }
    }

    // The window's side: listens to the tracker, and keeps trying as long as it is installed.
    public class BackSession : Session
    {
        readonly string name; NamedPipeClientStream line;
        public BackSession() { using (WindowsIdentity i = WindowsIdentity.GetCurrent()) name = Background.PipeName(i.User.Value); }
        public override bool Start(out string problem) { problem = null; Thread t = new Thread(Listen); t.IsBackground = true; t.Start(); return true; }
        void Listen()
        {
            int misses = 0;
            while (!stopping)
            {
                if (!Background.Installed) { Over("Background tracking was removed."); return; }
                try { using (line = new NamedPipeClientStream(".", name, PipeDirection.In, PipeOptions.None, TokenImpersonationLevel.Anonymous)) { line.Connect(1000); misses = 0; using (StreamReader r = new StreamReader(line, Encoding.UTF8)) Read(r); } }
                catch (TimeoutException) { } catch (IOException) { } catch (ObjectDisposedException) { } catch (InvalidOperationException) { } catch (UnauthorizedAccessException) { }
                if (stopping) return; if (++misses == 8) Hand(new List<string> { "AWAY" }); Thread.Sleep(misses < 10 ? 500 : 5000);
            }
        }
        public override void Stop() { stopping = true; try { if (line != null) line.Dispose(); } catch { } }
    }
}
