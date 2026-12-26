// Starlit Observatory - live readings from Windows' own performance counters. No admin rights needed.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace Observatory
{
    public class Reading { public double Cpu = double.NaN, CpuGHz = double.NaN, Heat = double.NaN, MemoryUsed = double.NaN, MemoryTotal = double.NaN, Gpu = double.NaN, Vram = double.NaN, VramTotal = double.NaN, DiskRead = double.NaN, DiskWrite = double.NaN, Down = double.NaN, Up = double.NaN; public Dictionary<string, double> DriveRead, DriveWrite; public List<Use> TopCpu, TopMemory, TopGraphics; public Dictionary<string, CardUse> Card; }

    public class Meters : IDisposable
    {
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhOpenQueryW(IntPtr source, IntPtr user, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr user, out IntPtr counter);
        [DllImport("pdh.dll")] static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] static extern int PdhCloseQuery(IntPtr query);
        [DllImport("pdh.dll")] static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref int size, out int count, IntPtr items);
        [StructLayout(LayoutKind.Sequential)] struct MemoryStatus { public uint Length, Load; public ulong Total, Free, a, b, c, d, e; }
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx(ref MemoryStatus s);

        IntPtr more, eachRead, eachWrite, eachGpu, eachListed; string card; int turn; readonly Busy busy = new Busy(); readonly Heat heat = new Heat(); public volatile bool WantHeat, WantDrives, WantTop, WantCard;        // only asked for while they are shown
        IntPtr query, cpu, speed, gpu, vram, read, write, down, up; readonly double baseGHz, vramTotal;
        public Meters()
        {
            try
            {
                if (PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out query) != 0) { query = IntPtr.Zero; return; }
                cpu = Add(@"\Processor Information(_Total)\% Processor Utility"); if (cpu == IntPtr.Zero) cpu = Add(@"\Processor(_Total)\% Processor Time"); speed = Add(@"\Processor Information(_Total)\% Processor Performance");
                gpu = Add(@"\GPU Engine(*)\Utilization Percentage"); vram = Add(@"\GPU Adapter Memory(*)\Dedicated Usage"); read = Add(@"\PhysicalDisk(_Total)\Disk Read Bytes/sec"); write = Add(@"\PhysicalDisk(_Total)\Disk Write Bytes/sec");
                down = Add(@"\Network Interface(*)\Bytes Received/sec"); up = Add(@"\Network Interface(*)\Bytes Sent/sec"); PdhCollectQueryData(query);
                if (PdhOpenQueryW(IntPtr.Zero, IntPtr.Zero, out more) != 0) more = IntPtr.Zero; else { eachRead = Add(more, @"\LogicalDisk(*)\Disk Read Bytes/sec"); eachWrite = Add(more, @"\LogicalDisk(*)\Disk Write Bytes/sec"); eachGpu = Add(more, @"\GPU Process Memory(*)\Local Usage"); eachListed = Add(more, @"\GPU Process Memory(*)\Dedicated Usage"); }
            }
            catch (DllNotFoundException) { query = IntPtr.Zero; } catch (EntryPointNotFoundException) { query = IntPtr.Zero; }
            try { using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"HARDWARE\DESCRIPTION\System\CentralProcessor\0")) baseGHz = Convert.ToDouble(k.GetValue("~MHz")) / 1000; } catch { baseGHz = double.NaN; }
            vramTotal = double.NaN;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\{4d36e968-e325-11ce-bfc1-08002be10318}")) foreach (string n in k.GetSubKeyNames()) { if (n.Length != 4) continue; try { using (RegistryKey g = k.OpenSubKey(n)) { object v = g.GetValue("HardwareInformation.qwMemorySize"); double d = v is long ? (long)v : v is byte[] && ((byte[])v).Length == 8 ? BitConverter.ToInt64((byte[])v, 0) : 0; if (d > 0 && !(vramTotal >= d)) vramTotal = d; } } catch (System.Security.SecurityException) { } }
            }
            catch { }
        }
        IntPtr Add(string path) { return Add(query, path); }
        static IntPtr Add(IntPtr to, string path) { IntPtr c; return PdhAddEnglishCounterW(to, path, IntPtr.Zero, out c) == 0 ? c : IntPtr.Zero; }
        static List<KeyValuePair<string, double>> Values(IntPtr counter)
        {
            List<KeyValuePair<string, double>> o = new List<KeyValuePair<string, double>>(); if (counter == IntPtr.Zero) return o; int size = 0, count; const uint asDouble = 0x200 | 0x8000;     // 0x8000: do not cap at 100
            int e = PdhGetFormattedCounterArrayW(counter, asDouble, ref size, out count, IntPtr.Zero); if (e != unchecked((int)0x800007D2) || size <= 0) return o; IntPtr p = Marshal.AllocHGlobal(size);
            try { if (PdhGetFormattedCounterArrayW(counter, asDouble, ref size, out count, p) == 0) for (int i = 0; i < count; i++) { IntPtr at = new IntPtr(p.ToInt64() + i * (IntPtr.Size + 16)); int status = Marshal.ReadInt32(at, IntPtr.Size); if (status == 0 || status == 1) o.Add(new KeyValuePair<string, double>(Marshal.PtrToStringUni(Marshal.ReadIntPtr(at)), BitConverter.Int64BitsToDouble(Marshal.ReadInt64(at, IntPtr.Size + 8)))); } }
            finally { Marshal.FreeHGlobal(p); }
            return o;
        }
        static double Sum(IntPtr c) { List<KeyValuePair<string, double>> v = Values(c); if (v.Count == 0) return double.NaN; double s = 0; foreach (KeyValuePair<string, double> x in v) s += x.Value; return s; }
        static double Most(IntPtr c) { double m = double.NaN; foreach (KeyValuePair<string, double> x in Values(c)) if (double.IsNaN(m) || x.Value > m) m = x.Value; return m; }        // the busiest network adapter: a VPN or a virtual machine passes the same traffic through a second one
        public Reading Take()
        {
#if DEMO || NOPDH
            double q = Environment.TickCount / 1000.0; return More(new Reading { Cpu = 14 + 6 * Math.Sin(q / 7) + 4 * Math.Sin(q), CpuGHz = 4.62, MemoryUsed = 26.3e9, MemoryTotal = 68.7e9, Gpu = 6 + 4 * Math.Sin(q / 5), Vram = 3.1 * 1073741824, VramTotal = 16 * 1073741824.0, DiskRead = 3.1e6, DiskWrite = 9.6e6 + 5e6 * Math.Sin(q / 3), Down = 2e4 + 1.2e6 * Math.Pow(Math.Max(0, Math.Sin(q / 9)), 12) * (1 + 0.3 * Math.Sin(q * 2)), Up = 84e3 + 3e5 * Math.Pow(Math.Max(0, Math.Sin(q / 11 + 1)), 20) });
#endif
            Reading r = new Reading(); MemoryStatus m = new MemoryStatus(); m.Length = 64; if (GlobalMemoryStatusEx(ref m)) { r.MemoryTotal = m.Total; r.MemoryUsed = m.Total - (double)m.Free; }
            r.VramTotal = vramTotal; if (query == IntPtr.Zero || PdhCollectQueryData(query) != 0) return r;
            r.Cpu = Math.Min(100, Sum(cpu)); r.CpuGHz = baseGHz * Sum(speed) / 100; r.DiskRead = Sum(read); r.DiskWrite = Sum(write); r.Down = Most(down); r.Up = Most(up);
            foreach (KeyValuePair<string, double> v in Values(vram)) if (double.IsNaN(r.Vram) || v.Value > r.Vram) { r.Vram = v.Value; card = v.Key; }         // the busiest card, not the built-in one as well
            Dictionary<string, double> engines = new Dictionary<string, double>(); foreach (KeyValuePair<string, double> v in Values(gpu)) { int i = v.Key.IndexOf("_luid_"); if (i < 0) continue; string k = v.Key.Substring(i); double had; engines.TryGetValue(k, out had); engines[k] = had + v.Value; }
            foreach (double v in engines.Values) r.Gpu = double.IsNaN(r.Gpu) ? Math.Min(100, v) : Math.Max(r.Gpu, Math.Min(100, v));          // Task Manager shows the busiest engine too
            return More(r);
        }
        Reading More(Reading r)
        {
#if DEMO
            if (WantHeat) r.Heat = 54;
#else
            if (WantHeat) r.Heat = heat.Now();
#endif
            bool drives = WantDrives, top = WantTop, apps = top || WantCard || turn++ % 5 == 0; if (!drives && !apps) return r;        // the graphics card's history needs one look in ten seconds, even while nobody is watching
#if DEMO || NOPDH
            double q = Environment.TickCount / 1000.0; r.DriveRead = new Dictionary<string, double> { { "C:", 2e5 }, { "Z:", 2.9e6 } }; r.DriveWrite = new Dictionary<string, double> { { "C:", 9.1e6 + 5e6 * Math.Sin(q / 3) }, { "Z:", 5e5 } }; busy.Take(r, new Dictionary<int, CardUse>(), top);
            r.Card["msedge"] = new CardUse { Real = 760e6 + 60e6 * Math.Sin(q / 9), Listed = 1.9e9 }; r.Card["dwm"] = new CardUse { Real = 640e6 + 1e6 * (q % 600), Listed = 2.3e9 }; r.Card["claude"] = new CardUse { Real = 480e6, Listed = 520e6 }; r.Card["Discord"] = new CardUse { Real = 390e6, Listed = 390e6 }; r.Card["steamwebhelper"] = new CardUse { Real = 330e6, Listed = 410e6 }; return r;
#else
            Dictionary<int, CardUse> graphics = null; if (more != IntPtr.Zero && PdhCollectQueryData(more) == 0)
            {
                if (drives) { r.DriveRead = Letters(eachRead); r.DriveWrite = Letters(eachWrite); }
                if (apps) { graphics = new Dictionary<int, CardUse>(); PerProcess(eachGpu, graphics, false); PerProcess(eachListed, graphics, true); }
            }
            if (apps) busy.Take(r, graphics, top); return r;
#endif
        }
        void PerProcess(IntPtr counter, Dictionary<int, CardUse> to, bool listed)
        {
            foreach (KeyValuePair<string, double> v in Values(counter)) { if (card != null && !v.Key.EndsWith(card, StringComparison.OrdinalIgnoreCase)) continue; string[] p = v.Key.Split('_'); int id; if (p.Length < 2 || !int.TryParse(p[1], out id)) continue; CardUse u; if (!to.TryGetValue(id, out u)) to[id] = u = new CardUse(); if (listed) u.Listed += v.Value; else u.Real += v.Value; }
        }
        static Dictionary<string, double> Letters(IntPtr c) { Dictionary<string, double> o = new Dictionary<string, double>(); foreach (KeyValuePair<string, double> v in Values(c)) if (v.Key.Length == 2 && v.Key[1] == ':') o[v.Key] = v.Value; return o; }
        public void Dispose() { heat.Dispose(); if (more != IntPtr.Zero) { PdhCloseQuery(more); more = IntPtr.Zero; } if (query != IntPtr.Zero) { PdhCloseQuery(query); query = IntPtr.Zero; } }
    }
}
