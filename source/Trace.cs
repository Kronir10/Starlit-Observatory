// Starlit Observatory - listens to Windows' own file and disk tracing. Needs admin rights. It only listens.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Observatory
{
    public delegate void TraceEvent(Guid kind, int op, int version, int pid, int tid, IntPtr data, int length);

    public class Trace
    {
        delegate void EventCallback(IntPtr record);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "StartTraceW")] static extern int StartTrace(out ulong handle, string name, IntPtr properties);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "ControlTraceW")] static extern int ControlTrace(ulong handle, string name, IntPtr properties, int code);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "OpenTraceW", SetLastError = true)] static extern ulong OpenTrace(IntPtr logfile);
        [DllImport("advapi32.dll")] static extern int ProcessTrace([In] ulong[] handles, int count, IntPtr start, IntPtr end);
        [DllImport("advapi32.dll")] static extern int CloseTrace(ulong handle);
        public const uint Processes = 0x1, Threads = 0x2, Disks = 0x100, FileNames = 0x200, FileActivity = 0x4000000;

        readonly string name; readonly uint flags; readonly Guid id; readonly TraceEvent sink; readonly int least; EventCallback keep; Thread thread; ulong session;
        public string Problem;
        public Trace(string sessionName, Guid sessionId, uint what, int buffers, TraceEvent to) { name = sessionName; id = sessionId; flags = what; least = buffers; sink = to; }

        IntPtr Properties(uint enable)
        {
            const int size = 120 + 2048; IntPtr p = Marshal.AllocHGlobal(size); for (int i = 0; i < size; i += 8) Marshal.WriteInt64(p, i, 0);
            Marshal.WriteInt32(p, 0, size); Marshal.StructureToPtr(id, new IntPtr(p.ToInt64() + 24), false); Marshal.WriteInt32(p, 40, 1); Marshal.WriteInt32(p, 44, 0x20000);
            Marshal.WriteInt32(p, 48, 128); Marshal.WriteInt32(p, 52, least); Marshal.WriteInt32(p, 56, 256);
            Marshal.WriteInt32(p, 64, 0x100 | 0x2000000); Marshal.WriteInt32(p, 68, 1); Marshal.WriteInt32(p, 72, (int)enable); Marshal.WriteInt32(p, 116, 120);
            return p;
        }
        public bool Start()
        {
            IntPtr p = Properties(0); ControlTrace(0, name, p, 1); Marshal.FreeHGlobal(p);          // clears one left behind if the PC or the app stopped suddenly
            p = Properties(flags); int error = StartTrace(out session, name, p); Marshal.FreeHGlobal(p);
            if (error != 0) { Problem = error == 5 ? "Windows refused: admin rights are needed" : error == 1450 ? "too many tracing tools are running at once" : "Windows would not start tracing (error " + error + ")"; return false; }
            keep = OnEvent; IntPtr log = Marshal.AllocHGlobal(448); for (int i = 0; i < 448; i += 8) Marshal.WriteInt64(log, i, 0);
            IntPtr text = Marshal.StringToHGlobalUni(name); Marshal.WriteIntPtr(log, 8, text); Marshal.WriteInt32(log, 28, 0x100 | 0x10000000); Marshal.WriteIntPtr(log, 424, Marshal.GetFunctionPointerForDelegate(keep));
            ulong reader = OpenTrace(log); int last = Marshal.GetLastWin32Error();
            if (reader == ulong.MaxValue) { Problem = "Windows would not open the trace (error " + last + ")"; Stop(); return false; }
            thread = new Thread(delegate() { int e = ProcessTrace(new ulong[] { reader }, 1, IntPtr.Zero, IntPtr.Zero); if (e != 0) Problem = "tracing stopped (error " + e + ")"; CloseTrace(reader); Marshal.FreeHGlobal(log); Marshal.FreeHGlobal(text); });
            thread.IsBackground = true; thread.Name = name; thread.Start(); return true;
        }
        public bool Running { get { return thread != null && thread.IsAlive; } }
        void OnEvent(IntPtr r)
        {
            try { sink((Guid)Marshal.PtrToStructure(new IntPtr(r.ToInt64() + 24), typeof(Guid)), Marshal.ReadByte(r, 45), Marshal.ReadByte(r, 42), Marshal.ReadInt32(r, 12), Marshal.ReadInt32(r, 8), Marshal.ReadIntPtr(r, 96), (ushort)Marshal.ReadInt16(r, 86)); }
            catch (Exception e) { if (Problem == null) Problem = "an event could not be read: " + e.Message; }
        }
        public long Lost() { IntPtr p = Properties(0); try { return ControlTrace(session, null, p, 0) == 0 ? Math.Max((uint)Marshal.ReadInt32(p, 88), (uint)Marshal.ReadInt32(p, 100)) : 0; } finally { Marshal.FreeHGlobal(p); } }        // events that Windows had to drop because nobody could keep up
        public void Stop()
        {
            IntPtr p = Properties(0); ControlTrace(session, null, p, 1); Marshal.FreeHGlobal(p);
            if (thread != null) thread.Join(20000); GC.KeepAlive(keep);
        }
    }

    public class WriteTracker
    {
        public readonly Tally Tally; readonly Trace main; readonly object gate = new object(); readonly System.Diagnostics.Stopwatch clock = System.Diagnostics.Stopwatch.StartNew(); double lastNames = -1000;
        public WriteTracker()
        {
            Tally = new Tally(Paths.Friendly, Paths.DriveOfDisk);
            foreach (System.Diagnostics.Process p in System.Diagnostics.Process.GetProcesses()) { Tally.NameProcess(p.Id, p.ProcessName + ".exe"); p.Dispose(); }
            main = new Trace("StarlitObservatoryWrites", new Guid("6b1f2f0e-6f0f-4d51-9c57-3a1f6b0e7d21"), Trace.Processes | Trace.Threads | Trace.Disks | Trace.FileNames | Trace.FileActivity, 32,
                delegate(Guid k, int op, int v, int pid, int tid, IntPtr d, int n) { lock (gate) { Tally.Clock = clock.Elapsed.TotalSeconds; Tally.Add(k, op, v, pid, tid, d, n); } });
        }
        public bool Start() { return main.Start(); }
        public void Stop() { main.Stop(); }
        public bool Running { get { return main.Running; } }
        public string Problem { get { return main.Problem; } }
        public long Lost { get { return main.Lost(); } }

        // Files that were already open when tracking began have no name yet. Starting and stopping a second, short trace makes Windows list every open file.
        public void FindNames()
        {
            double now = clock.Elapsed.TotalSeconds; lock (gate) if (now - lastNames < 60 || Tally.Nameless() < 1e6 && lastNames > 0) return; lastNames = now;
            Trace t = new Trace("StarlitObservatoryNames", new Guid("b7a1c4de-52f0-4c0b-8f1e-2a86d1e0c9a4"), Trace.Disks | Trace.FileNames, 64,
                delegate(Guid k, int op, int v, int pid, int tid, IntPtr d, int n) { if (k != Tally.FileIo || op != 36 && op != 0 || n < 10) return; ulong key = (ulong)Marshal.ReadInt64(d, 0); lock (gate) { if (!Tally.Wants(key)) return; string s = Marshal.PtrToStringUni(new IntPtr(d.ToInt64() + 8), (n - 8) / 2); int z = s.IndexOf('\0'); Tally.Found(key, z < 0 ? s : s.Substring(0, z)); } });
            if (t.Start()) t.Stop();
        }
        public void Snapshot(out List<Total> apps, out List<FileTotal> files, int most) { lock (gate) { Tally.Clock = clock.Elapsed.TotalSeconds; Tally.Snapshot(out apps, out files, most); } }
    }

    public static class Paths
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern int QueryDosDevice(string device, StringBuilder target, int max);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern IntPtr CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(IntPtr h, uint code, IntPtr input, int inSize, byte[] output, int outSize, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        static List<KeyValuePair<string, string>> volumes; static Dictionary<int, string> disks; static DateTime read;
        static void Read()
        {
            List<KeyValuePair<string, string>> v = new List<KeyValuePair<string, string>>(); Dictionary<int, string> d = new Dictionary<int, string>();
            for (char c = 'A'; c <= 'Z'; c++)
            {
                StringBuilder b = new StringBuilder(1024); if (QueryDosDevice(c + ":", b, 1024) <= 0) continue; v.Add(new KeyValuePair<string, string>(b.ToString(), c + ":"));
                IntPtr h = CreateFile(@"\\.\" + c + ":", 0, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); if (h == new IntPtr(-1)) continue;
                byte[] o = new byte[16]; int got; if (DeviceIoControl(h, 0x2D1080, IntPtr.Zero, 0, o, 16, out got, IntPtr.Zero) && got >= 12 && BitConverter.ToInt32(o, 0) == 7) { int n = BitConverter.ToInt32(o, 4); if (!d.ContainsKey(n)) d[n] = c + ":"; }
                CloseHandle(h);
            }
            v.Sort(delegate(KeyValuePair<string, string> a, KeyValuePair<string, string> b) { return b.Key.Length.CompareTo(a.Key.Length); }); volumes = v; disks = d; read = DateTime.UtcNow;
        }
        static void Fresh() { if (volumes == null || DateTime.UtcNow - read > TimeSpan.FromMinutes(5)) Read(); }        // drives can be plugged in later
        public static string Friendly(string path) { Fresh(); foreach (KeyValuePair<string, string> v in volumes) if (path.StartsWith(v.Key + "\\", StringComparison.OrdinalIgnoreCase)) return v.Value + path.Substring(v.Key.Length); return path; }
        public static string DriveOfDisk(int disk) { Fresh(); string s; return disks.TryGetValue(disk, out s) ? s : "Other"; }
    }
}
