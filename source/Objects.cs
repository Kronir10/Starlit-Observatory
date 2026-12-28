// Starlit Observatory - what is running on this PC: programs, services, drivers and scheduled tasks, and what is known about each. No admin rights needed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Xml;
using Microsoft.Win32;

namespace Observatory
{
    public class Thing
    {
        public string Kind = "", Name = "", Path = "", Command = "", When = "", Starter = "", Host = "";        // Host: the program that runs it, when it is a script or a command
        public bool Inline, Mine, Base; public int Count = 1; public Verdict Verdict; public string Stamp = ""; public DateTime First;        // Inline: a command without a file. Mine: part of this app. Base: it was there at the first look
        public string Key { get { return Kind + "|" + Name + "|" + (Inline ? "" : Path); } }
        public bool Temporary { get { return !Inline && Objects.InTemp(Path); } }
        public bool Broken { get { return Verdict != null && (Verdict.State == Trust.Broken || Verdict.State == Trust.Distrusted); } }
        public bool Signed { get { return Verdict != null && Verdict.State == Trust.Good; } }
        public bool Unseen { get { return Verdict == null || Verdict.State == Trust.Unreadable || Verdict.State == Trust.Missing; } }
        public bool Unsigned { get { return !Broken && !Signed && !Unseen; } }
        public bool New(DateTime now) { return !Base && !Signed && !Unseen && now - First < TimeSpan.FromHours(24); }
    }

    public static class Objects
    {
        public const string Program = "Program", Service = "Service", Driver = "Driver", Task = "Scheduled task";

        // ---- programs
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr to, int size, out int needed);
        [DllImport("kernel32.dll")] static extern IntPtr OpenProcess(int access, bool inherit, int id);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(IntPtr h, int flags, StringBuilder to, ref int size);
        class Running { public int Id, Parent; public long Made; public string Name; }
        static List<Running> All()
        {
            for (int tries = 0, room = 1 << 20; tries < 6; tries++)
            {
                IntPtr b = Marshal.AllocHGlobal(room);
                try
                {
                    int needed, e = NtQuerySystemInformation(5, b, room, out needed); if (e == unchecked((int)0xC0000004)) { room = Math.Max(room * 2, needed + 65536); continue; } if (e != 0) break; List<Running> o = new List<Running>(); int at = 0;
                    while (true) { IntPtr r = new IntPtr(b.ToInt64() + at), name = Marshal.ReadIntPtr(r, 64); int next = Marshal.ReadInt32(r), length = (ushort)Marshal.ReadInt16(r, 56); o.Add(new Running { Id = (int)Marshal.ReadInt64(r, 80), Parent = (int)Marshal.ReadInt64(r, 88), Made = Marshal.ReadInt64(r, 32), Name = length > 0 && name != IntPtr.Zero ? Marshal.PtrToStringUni(name, length / 2) : "" }); if (next == 0) return o; at += next; }
                }
                finally { Marshal.FreeHGlobal(b); }
            }
            return new List<Running>();
        }
        static string FileOf(int id)        // Windows tells everybody where a program's file is, also for programs that run with more rights
        {
            const int room = 2048; IntPtr b = Marshal.AllocHGlobal(room), q = Marshal.AllocHGlobal(24);
            try { Marshal.WriteInt64(q, 0, id); Marshal.WriteInt64(q, 8, (long)room << 16); Marshal.WriteIntPtr(q, 16, b); int needed; if (NtQuerySystemInformation(88, q, 24, out needed) == 0) { int length = (ushort)Marshal.ReadInt16(q, 8); if (length > 0) return Letters(Marshal.PtrToStringUni(b, length / 2)); } } finally { Marshal.FreeHGlobal(q); Marshal.FreeHGlobal(b); }
            IntPtr h = OpenProcess(0x1000, false, id); if (h == IntPtr.Zero) return null; try { StringBuilder s = new StringBuilder(2048); int size = s.Capacity; return QueryFullProcessImageNameW(h, 0, s, ref size) ? s.ToString() : null; } finally { CloseHandle(h); }
        }
        static string Letters(string path) { return path.StartsWith("\\Device\\Mup\\", StringComparison.OrdinalIgnoreCase) ? "\\" + path.Substring(11) : Paths.Friendly(path); }
        static IEnumerable<Thing> Programs()
        {
            List<Running> all = All(); Dictionary<int, Running> by = new Dictionary<int, Running>(); foreach (Running r in all) by[r.Id] = r; Dictionary<string, Thing> o = new Dictionary<string, Thing>(StringComparer.OrdinalIgnoreCase);
            foreach (Running r in all)
            {
                if (r.Id <= 4) continue; string f = FileOf(r.Id); if (string.IsNullOrEmpty(f) || f.IndexOf('\\') < 0) continue; Thing t; if (o.TryGetValue(f, out t)) { t.Count++; continue; }        // Windows' own inner processes have no file
                Running p; o[f] = new Thing { Kind = Program, Name = System.IO.Path.GetFileName(f), Path = f, Starter = by.TryGetValue(r.Parent, out p) && p.Made <= r.Made && p.Id > 4 ? p.Name : "" };        // numbers are used again, so an older program can't have been started by a younger one
            }
            return o.Values;
        }

        // ---- services and drivers that are running
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)] static extern IntPtr OpenSCManagerW(string machine, string database, int access);
        [DllImport("advapi32.dll")] static extern bool CloseServiceHandle(IntPtr h);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool EnumServicesStatusExW(IntPtr manager, int level, int type, int state, IntPtr to, int size, out int needed, out int count, ref int resume, string group);
        static IEnumerable<Thing> Services()
        {
            List<Thing> o = new List<Thing>(); IntPtr m = OpenSCManagerW(null, null, 5); if (m == IntPtr.Zero) return o;
            try
            {
                int needed, count, resume = 0; EnumServicesStatusExW(m, 0, 0x3B, 1, IntPtr.Zero, 0, out needed, out count, ref resume, null); if (needed <= 0) return o; int room = needed + 32768; IntPtr b = Marshal.AllocHGlobal(room);
                try
                {
                    resume = 0; if (!EnumServicesStatusExW(m, 0, 0x3B, 1, b, room, out needed, out count, ref resume, null) && count == 0) return o;
                    for (int i = 0; i < count; i++) { IntPtr r = new IntPtr(b.ToInt64() + i * 56); string name = Marshal.PtrToStringUni(Marshal.ReadIntPtr(r)), shown = Marshal.PtrToStringUni(Marshal.ReadIntPtr(r, 8)); bool driver = (Marshal.ReadInt32(r, 16) & 0xF) != 0; Thing t = OneService(name, shown, driver); if (t != null) o.Add(t); }
                }
                finally { Marshal.FreeHGlobal(b); }
            }
            finally { CloseServiceHandle(m); } return o;
        }
        static Thing OneService(string name, string shown, bool driver)
        {
            string image = null, dll = null; int start = -1;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + name)) { if (k == null) return null; image = Raw(k, "ImagePath"); object s = k.GetValue("Start"); if (s is int) start = (int)s; } if (!driver) { dll = Dll(name); int cut = name.LastIndexOf('_'); if (dll == null && cut > 0) dll = Dll(name.Substring(0, cut)); }        // some services have a copy for each person who is signed in, such as "Name_4f2a1"
            }
            catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { }
            string file, rest; if (driver) { file = DriverFile(image, name); rest = ""; } else if (string.IsNullOrEmpty(image)) return null; else Split(image, out file, out rest, Exists);
            Thing t = new Thing { Kind = driver ? Driver : Service, Name = string.IsNullOrEmpty(shown) ? name : shown, Path = file, Command = driver ? "" : image, When = start == 0 || start == 1 || start == 2 ? "With Windows" : "When something needs it" };
            if (dll != null && System.IO.Path.GetFileName(file).Equals("svchost.exe", StringComparison.OrdinalIgnoreCase)) t.Path = Environment.ExpandEnvironmentVariables(dll); else if (!driver) Behind(t, rest, Exists); return t;
        }
        static string Raw(RegistryKey k, string name) { return k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string; }
        static string Dll(string service) { foreach (string sub in new string[] { "\\Parameters", "" }) try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\" + service + sub)) { string d = k == null ? null : Raw(k, "ServiceDll"); if (!string.IsNullOrEmpty(d)) return d; } } catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } return null; }
        static readonly string Windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        public static string DriverFile(string image, string name)
        {
            if (string.IsNullOrEmpty(image)) return System.IO.Path.Combine(Windows, @"System32\drivers\" + name + ".sys"); return Plain(Environment.ExpandEnvironmentVariables(image.Trim().Trim('"')));
        }
        static string Plain(string f) { if (f.StartsWith(@"\??\")) f = f.Substring(4); if (f.StartsWith(@"\SystemRoot\", StringComparison.OrdinalIgnoreCase)) f = Windows + f.Substring(11); else if (f.StartsWith(@"System32\", StringComparison.OrdinalIgnoreCase) || f.StartsWith(@"SysWOW64\", StringComparison.OrdinalIgnoreCase)) f = System.IO.Path.Combine(Windows, f); return f; }

        // ---- from a command to the file that matters
        static bool Exists(string f) { try { return File.Exists(f); } catch (Exception) { return false; } }
        // Splits "C:\Program Files\App\app.exe /quiet" into the file and the rest. Without quotes, Windows tries it at every space, and so does this.
        public static void Split(string command, out string file, out string rest, Func<string, bool> exists)
        {
            string c = Plain(Environment.ExpandEnvironmentVariables(command.Trim())); rest = ""; if (c.StartsWith("\"")) { int q = c.IndexOf('"', 1); file = Find(q > 0 ? c.Substring(1, q - 1) : c.Substring(1), exists); rest = q > 0 ? c.Substring(q + 1).Trim() : ""; return; }
            for (int i = c.IndexOf(' '); i >= 0; i = c.IndexOf(' ', i + 1)) { string f = Find(c.Substring(0, i), exists); if (exists(f)) { file = f; rest = c.Substring(i + 1).Trim(); return; } }
            if (!exists(Find(c, exists))) { Match m = Regex.Match(c, @"^(.+?\.(exe|dll|com|bat|cmd))(\s+(.*))?$", RegexOptions.IgnoreCase); if (m.Success) { file = Find(m.Groups[1].Value, exists); rest = m.Groups[4].Value; return; } } file = Find(c, exists);
        }
        static string Find(string f, Func<string, bool> exists)        // "notepad" and "notepad.exe" are in Windows' folders
        {
            f = f.Trim().Trim('"'); if (exists(f) && f.IndexOf('\\') >= 0) return f; bool bare = System.IO.Path.GetExtension(f).Length == 0; if (bare && f.IndexOf('\\') >= 0) return exists(f + ".exe") ? f + ".exe" : f; if (f.IndexOf('\\') >= 0 || f.IndexOf('/') >= 0) return f;
            foreach (string d in new string[] { System.IO.Path.Combine(Windows, "System32"), Windows, System.IO.Path.Combine(Windows, @"System32\WindowsPowerShell\v1.0"), System.IO.Path.Combine(Windows, @"System32\wbem") }) foreach (string e in bare ? new string[] { ".exe" } : new string[] { "" }) if (exists(d + "\\" + f + e)) return d + "\\" + f + e; return f;
        }
        static List<string> Words(string s) { List<string> o = new List<string>(); foreach (Match m in Regex.Matches(s, "\"([^\"]*)\"|(\\S+)")) o.Add(m.Groups[1].Success ? m.Groups[1].Value : m.Groups[2].Value); return o; }
        static readonly Dictionary<string, string> Hosts = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { { "powershell.exe", "PowerShell" }, { "pwsh.exe", "PowerShell" }, { "cmd.exe", "Command Prompt" }, { "wscript.exe", "Windows Script Host" }, { "cscript.exe", "Windows Script Host" }, { "mshta.exe", "mshta" }, { "python.exe", "Python" }, { "pythonw.exe", "Python" }, { "py.exe", "Python" }, { "pyw.exe", "Python" }, { "node.exe", "Node.js" } };
        // PowerShell and its kind are signed by Microsoft, but what they are told to run is what counts.
        public static void Behind(Thing t, string rest, Func<string, bool> exists)
        {
            string host = System.IO.Path.GetFileName(t.Path); List<string> w = Words(Environment.ExpandEnvironmentVariables(rest));
            if (host.Equals("conhost.exe", StringComparison.OrdinalIgnoreCase)) { int i = 0; while (i < w.Count && w[i].StartsWith("--")) i++; if (i < w.Count) { string f = Find(w[i], exists); if (exists(f)) { t.Path = f; int at = rest.IndexOf(w[i], StringComparison.OrdinalIgnoreCase); Behind(t, at < 0 ? "" : rest.Substring(at + w[i].Length).TrimStart('"', ' '), exists); } } return; }
            if (host.Equals("rundll32.exe", StringComparison.OrdinalIgnoreCase) || host.Equals("regsvr32.exe", StringComparison.OrdinalIgnoreCase)) { foreach (string x in w) { if (x.StartsWith("/") || x.StartsWith("-")) continue; string f = Find(x.Split(',')[0], exists); if (System.IO.Path.GetExtension(f).Length == 0) f = Find(f + ".dll", exists); if (exists(f)) t.Path = f; return; } return; }
            string said; if (!Hosts.TryGetValue(host, out said) || w.Count == 0) return; string script = null;
            foreach (string x in w)
            {
                if (x.StartsWith("-") || x.StartsWith("/")) continue; Match m = Regex.Match(x, @"([A-Za-z]:\\[^""'&|<>;]*?|[^""'&|<>;\s=(]+)\.(ps1|psm1|bat|cmd|vbs|vbe|js|jse|wsf|hta|py|pyw|exe)\b", RegexOptions.IgnoreCase); if (m.Success) { script = Find(m.Value, exists); break; }
            }
            t.Host = said; if (script != null) { t.Path = script; if (script.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) t.Host = ""; } else t.Inline = true;
        }

        // ---- scheduled tasks that are switched on
        static object Com(object on, string name, BindingFlags how, params object[] with) { return on.GetType().InvokeMember(name, how, null, on, with, CultureInfo.InvariantCulture); }
        static IEnumerable<Thing> Tasks()
        {
            List<Thing> o = new List<Thing>(); Type t = Type.GetTypeFromProgID("Schedule.Service"); if (t == null) return o; object s = Activator.CreateInstance(t); Com(s, "Connect", BindingFlags.InvokeMethod); InFolder(Com(s, "GetFolder", BindingFlags.InvokeMethod, "\\"), o, 0); return o;
        }
        static void InFolder(object folder, List<Thing> to, int deep)
        {
            if (deep > 12) return; try { foreach (object t in Each(Com(folder, "GetTasks", BindingFlags.InvokeMethod, 1))) try { if ((bool)Com(t, "Enabled", BindingFlags.GetProperty)) to.AddRange(ReadTask((string)Com(t, "Path", BindingFlags.GetProperty), (string)Com(t, "Xml", BindingFlags.GetProperty), Exists, ClassFile)); } catch (TargetInvocationException) { } catch (COMException) { } catch (XmlException) { } finally { Marshal.ReleaseComObject(t); } } catch (TargetInvocationException) { } catch (COMException) { }
            try { foreach (object f in Each(Com(folder, "GetFolders", BindingFlags.InvokeMethod, 0))) try { InFolder(f, to, deep + 1); } finally { Marshal.ReleaseComObject(f); } } catch (TargetInvocationException) { } catch (COMException) { }
        }
        static IEnumerable<object> Each(object all) { int n = (int)Com(all, "Count", BindingFlags.GetProperty); for (int i = 1; i <= n; i++) { object x = null; try { x = Com(all, "Item", BindingFlags.GetProperty, i); } catch (TargetInvocationException) { } catch (COMException) { } if (x != null) yield return x; } }
        static string ClassFile(string id)        // the file behind a task that runs a part of Windows instead of a program
        {
            foreach (string sub in new string[] { "InprocServer32", "LocalServer32" }) try { using (RegistryKey k = Registry.ClassesRoot.OpenSubKey("CLSID\\" + id + "\\" + sub)) { string f = k == null ? null : k.GetValue("") as string; if (string.IsNullOrEmpty(f)) continue; string file, rest; Split(f, out file, out rest, Exists); return file; } } catch (System.Security.SecurityException) { } catch (UnauthorizedAccessException) { } return null;
        }
        public static List<Thing> ReadTask(string path, string xml, Func<string, bool> exists, Func<string, string> classFile)
        {
            List<Thing> o = new List<Thing>(); XmlDocument x = new XmlDocument { XmlResolver = null }; x.LoadXml(xml); XmlElement root = x.DocumentElement; XmlElement actions = Child(root, "Actions"); if (actions == null) return o; string when = Times(Child(root, "Triggers")), name = Regex.Replace(path.TrimStart('\\'), @"[-_ ]*S-1-5-21(-\d+)+", ""); if (name.Length == 0 || name.EndsWith("\\")) name = path.TrimStart('\\'); int cut = name.LastIndexOf('\\');
            foreach (XmlNode n in actions.ChildNodes)
            {
                Thing t = new Thing { Kind = Task, Name = cut >= 0 ? name.Substring(cut + 1) : name, When = when };
                if (n.LocalName == "Exec") { string c = Inner(n, "Command"), a = Inner(n, "Arguments"), file, rest; if (c.Length == 0) continue; Split(c, out file, out rest, exists); if (rest.Length > 0) a = rest + " " + a; t.Path = file; t.Command = (c + " " + Inner(n, "Arguments")).Trim(); Behind(t, a, exists); }
                else if (n.LocalName == "ComHandler") { string f = classFile(Inner(n, "ClassId")); if (string.IsNullOrEmpty(f)) continue; t.Path = f; t.Command = "A part of " + System.IO.Path.GetFileName(f); } else continue; o.Add(t);
            }
            return o;
        }
        static XmlElement Child(XmlNode n, string name) { foreach (XmlNode c in n.ChildNodes) if (c.LocalName == name) return c as XmlElement; return null; }
        static string Inner(XmlNode n, string name) { XmlElement c = Child(n, name); return c == null ? "" : c.InnerText.Trim(); }
        static string Times(XmlElement all)
        {
            List<string> o = new List<string>(); if (all != null) foreach (XmlNode t in all.ChildNodes) { if (t.NodeType != XmlNodeType.Element || Inner(t, "Enabled") == "false") continue; string s = OneTime(t); if (!o.Contains(s)) o.Add(s); } return o.Count == 0 ? "Only when something asks for it" : o.Count == 1 ? o[0] : o[0] + ", and " + (o.Count == 2 ? "at another time" : "at " + (o.Count - 1) + " other times");
        }
        static string OneTime(XmlNode t)
        {
            DateTime at; bool timed = DateTime.TryParse(Inner(t, "StartBoundary"), CultureInfo.InvariantCulture, DateTimeStyles.None, out at); string hour = timed ? " at " + at.ToString("t") : "", every = ""; XmlElement again = Child(t, "Repetition"); if (again != null) try { TimeSpan s = XmlConvert.ToTimeSpan(Inner(again, "Interval")); every = s.TotalMinutes < 1 ? "" : s.TotalMinutes < 60 ? s.TotalMinutes == 1 ? "Every minute" : "Every " + s.TotalMinutes.ToString("0") + " minutes" : s.TotalHours == 1 ? "Every hour" : s.TotalHours < 24 ? "Every " + s.TotalHours.ToString("0.#") + " hours" : ""; } catch (FormatException) { }
            if (every.Length > 0) return every;
            switch (t.LocalName) { case "LogonTrigger": return "When someone signs in"; case "BootTrigger": return "When Windows starts"; case "IdleTrigger": return "When the PC is idle"; case "TimeTrigger": return timed ? "Once, on " + at.ToString("MMMM d, yyyy") + hour : "Once"; case "EventTrigger": return "After certain events in Windows"; case "RegistrationTrigger": return "When it is set up"; case "SessionStateChangeTrigger": return "When the PC is locked or unlocked"; case "CalendarTrigger": return Child(t, "ScheduleByWeek") != null ? "Every week" + hour : Child(t, "ScheduleByMonth") != null || Child(t, "ScheduleByMonthDayOfWeek") != null ? "Every month" + hour : Inner(Child(t, "ScheduleByDay") ?? t, "DaysInterval") == "1" || Child(t, "ScheduleByDay") == null ? "Every day" + hour : "Every " + Inner(Child(t, "ScheduleByDay"), "DaysInterval") + " days" + hour; default: return "When Windows says so"; }
        }

        // ---- all of it together
        static readonly string Temp = System.IO.Path.GetTempPath().TrimEnd('\\') + "\\";
        public static bool InTemp(string path) { return path.StartsWith(Temp, StringComparison.OrdinalIgnoreCase) || path.IndexOf(@"\AppData\Local\Temp\", StringComparison.OrdinalIgnoreCase) >= 0 || path.StartsWith(System.IO.Path.Combine(Windows, "Temp") + "\\", StringComparison.OrdinalIgnoreCase); }
        public static string Tidy(string path) { if (!Regex.IsMatch(path, @"^[A-Za-z]:[\\/]")) return path; try { return System.IO.Path.GetFullPath(path); } catch (Exception) { return path; } }        // some tasks write "C:\App\\app.exe" or go up and down again
        public static List<Thing> Gather()
        {
            List<Thing> o = new List<Thing>(); foreach (Func<IEnumerable<Thing>> part in new Func<IEnumerable<Thing>>[] { Programs, Services, Tasks }) try { o.AddRange(part()); } catch (Exception e) { App.Log("looking for " + part.Method.Name.ToLowerInvariant() + ": " + (e.InnerException ?? e).Message); }
            string me = Assembly.GetExecutingAssembly().Location; foreach (Thing t in o) { if (!t.Inline) t.Path = Tidy(t.Path); t.Mine = t.Path.Equals(me, StringComparison.OrdinalIgnoreCase) || t.Path.Equals(Background.Exe, StringComparison.OrdinalIgnoreCase); }
            return o.GroupBy(t => t.Key, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList();
        }
        static string StampOf(string path) { try { FileInfo f = new FileInfo(path); return f.Exists ? f.Length + ":" + f.LastWriteTimeUtc.Ticks : ""; } catch (Exception) { return ""; } }
        static string StampOfText(string s) { using (SHA256 h = SHA256.Create()) return BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(s))).Replace("-", "").Substring(0, 16); }

        // Asks Windows about every file, but only once for each: the answer holds until the file changes. again: ask about all of them anew.
        public static void Check(List<Thing> all, Seen seen, bool again, Func<bool> stop, Action<int, int> far)
        {
            List<IGrouping<string, Thing>> files = all.Where(t => !t.Inline).GroupBy(t => t.Path, StringComparer.OrdinalIgnoreCase).ToList(); int done = 0; foreach (Thing t in all.Where(t => t.Inline)) { t.Verdict = new Verdict { State = Trust.None }; t.Stamp = StampOfText(t.Command); }
            using (Signature s = new Signature()) foreach (IGrouping<string, Thing> g in files)
            {
                if (stop()) return; string stamp = StampOf(g.Key); Verdict v = again || stamp.Length == 0 ? null : seen.Said(g.Key, stamp); if (v == null) { try { v = s.Of(g.Key); } catch (Exception e) { App.Log("checking " + System.IO.Path.GetFileName(g.Key) + ": " + e.Message); v = new Verdict { State = Trust.Unreadable }; } if (stamp.Length > 0 && v.State != Trust.Unreadable && v.State != Trust.Missing) seen.Say(g.Key, stamp, v); }
                foreach (Thing t in g) { t.Verdict = v; t.Stamp = stamp; } done++; if (far != null && (done % 10 == 0 || done == files.Count)) far(done, files.Count);
            }
        }
        // When half of Windows itself seems to be unsigned, it is the check that is broken, not Windows.
        public static bool Doubtful(List<Thing> all) { string own = Windows + "\\"; List<Thing> w = all.Where(t => !t.Inline && !t.Unseen && t.Path.StartsWith(own, StringComparison.OrdinalIgnoreCase)).GroupBy(t => t.Path, StringComparer.OrdinalIgnoreCase).Select(g => g.First()).ToList(); return w.Count >= 10 && w.Count(t => !t.Signed) * 2 > w.Count; }

        public static string Says(string path)        // the name and maker a file gives itself. Anybody can write anything there
        {
            try { FileVersionInfo v = FileVersionInfo.GetVersionInfo(path); string n = !string.IsNullOrWhiteSpace(v.FileDescription) ? v.FileDescription.Trim() : (v.ProductName ?? "").Trim(), c = (v.CompanyName ?? "").Trim(), number = (v.ProductVersion ?? "").Trim(); if (number.Length > 24) number = ""; if (n.Length == 0 && c.Length == 0) return "Nothing: no name and no company"; return (n.Length == 0 ? "No name" : n + (number.Length > 0 && n.IndexOf(number) < 0 ? " " + number : "")) + (c.Length > 0 ? ", by " + c : ", no company"); } catch (Exception) { return ""; }
        }
        // Your own folder is left out of what gets copied, because it usually has your name in it.
        public static string Anonymous(string s) { string me = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile); return string.IsNullOrEmpty(me) ? s : Regex.Replace(s, Regex.Escape(me), "%USERPROFILE%".Replace("$", "$$"), RegexOptions.IgnoreCase); }
    }

    // What was seen before, in one small file: the answers about files, when each thing was first there, and which ones you know.
    public class Seen
    {
        class Once { public DateTime First, Last; public bool Base, Told; } class Answer { public string Stamp; public Verdict Verdict; public bool Used; }
        readonly Dictionary<string, Answer> files = new Dictionary<string, Answer>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, Once> things = new Dictionary<string, Once>(StringComparer.OrdinalIgnoreCase); readonly Dictionary<string, string> known = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase), closed = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase); readonly string file; readonly object gate = new object();
        const string Form = "yyyy-MM-dd HH:mm:ss"; const int Keep = 60;

        public Seen(string file)
        {
            this.file = file; try { if (file != null && File.Exists(file)) foreach (string l in File.ReadAllLines(file)) Read(l.Split('\t')); } catch (Exception e) { App.Log("reading what was seen before: " + e.Message); }
        }
        void Read(string[] p)
        {
            CultureInfo c = CultureInfo.InvariantCulture; DateTime a, b; Trust t; int code; if (p.Length == 7 && p[0] == "A" && Enum.TryParse(p[3], out t) && int.TryParse(p[5], NumberStyles.Integer, c, out code)) files[p[1]] = new Answer { Stamp = p[2], Verdict = new Verdict { State = t, Company = p[4], Code = code, Package = p[6] == "1" } };
            else if (p.Length == 6 && p[0] == "T" && DateTime.TryParseExact(p[2], Form, c, DateTimeStyles.None, out a) && DateTime.TryParseExact(p[3], Form, c, DateTimeStyles.None, out b)) things[p[1]] = new Once { First = a, Last = b, Base = p[4] == "1", Told = p[5] == "1" }; else if (p.Length == 3 && p[0] == "K") known[p[1]] = p[2]; else if (p.Length == 3 && p[0] == "D") closed[p[1]] = p[2];
        }
        public Verdict Said(string path, string stamp) { lock (gate) { Answer a; if (!files.TryGetValue(path, out a) || a.Stamp != stamp) return null; a.Used = true; return a.Verdict; } }
        public void Say(string path, string stamp, Verdict v) { lock (gate) files[path] = new Answer { Stamp = stamp, Verdict = v, Used = true }; }

        // Notes when each thing was first there. The first look of all sets the start: what is there then isn't new.
        public void Note(List<Thing> all, DateTime now)
        {
            lock (gate)
            {
                bool start = things.Count == 0; foreach (Thing t in all) { Once o; if (!things.TryGetValue(t.Key, out o)) things[t.Key] = o = new Once { First = now, Base = start }; o.Last = now; t.First = o.First; t.Base = o.Base; }
                foreach (string k in things.Where(x => (now - x.Value.Last).TotalDays > Keep).Select(x => x.Key).ToList()) { things.Remove(k); known.Remove(k); closed.Remove(k); } foreach (string k in files.Where(x => !x.Value.Used).Select(x => x.Key).ToList()) files.Remove(k); foreach (Answer a in files.Values) a.Used = false;
            }
        }
        public bool Knows(Thing t) { lock (gate) { string s; return known.TryGetValue(t.Key, out s) && s == t.Stamp; } }        // until its file changes
        public void Know(Thing t, bool yes) { lock (gate) { if (yes) known[t.Key] = t.Stamp; else known.Remove(t.Key); } Save(); }
        public bool Closed(Thing t) { lock (gate) { string s; return closed.TryGetValue(t.Key, out s) && s == t.Stamp; } }        // its warning was dismissed
        public void Close(Thing t) { lock (gate) closed[t.Key] = t.Stamp; Save(); }
        public bool Tell(Thing t) { lock (gate) { Once o; if (!things.TryGetValue(t.Key, out o) || o.Told) return false; return o.Told = true; } }        // true once for each
        static string Safe(string s) { return s.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        public string[] Lines()
        {
            CultureInfo c = CultureInfo.InvariantCulture; lock (gate) return files.Select(x => "A\t" + Safe(x.Key) + "\t" + x.Value.Stamp + "\t" + x.Value.Verdict.State + "\t" + Safe(x.Value.Verdict.Company) + "\t" + x.Value.Verdict.Code.ToString(c) + "\t" + (x.Value.Verdict.Package ? "1" : "0"))
                .Concat(things.Select(x => "T\t" + Safe(x.Key) + "\t" + x.Value.First.ToString(Form, c) + "\t" + x.Value.Last.ToString(Form, c) + "\t" + (x.Value.Base ? "1" : "0") + "\t" + (x.Value.Told ? "1" : "0"))).Concat(known.Select(x => "K\t" + Safe(x.Key) + "\t" + x.Value)).Concat(closed.Select(x => "D\t" + Safe(x.Key) + "\t" + x.Value)).ToArray();
        }
        readonly object saving = new object(); public void Save() { if (file == null) return; lock (saving) try { string n = file + ".new"; Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)); File.WriteAllLines(n, Lines()); if (File.Exists(file)) File.Replace(n, file, null); else File.Move(n, file); } catch (Exception e) { App.Log("saving what was seen: " + e.Message); } }
    }
}
