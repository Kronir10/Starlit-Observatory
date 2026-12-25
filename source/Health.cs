// Starlit Observatory - what each drive says about its own condition. Only questions are asked; nothing is ever written to a drive.
// Name, size and letters need no rights. Wear and the totals come from the drive's own health record, which Windows only passes on to administrators.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace Observatory
{
    public class Drive
    {
        public string Name = "", Letters = "", Kind = "", Trouble = "", Note = "";
        public double Size = double.NaN, Wear = double.NaN, Written = double.NaN, Hours = double.NaN, Heat = double.NaN, Spare = double.NaN;        // Wear: percent used up, by the maker's own estimate
        public bool Answered;        // the health record could be read
        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.###", CultureInfo.InvariantCulture); }
        static double V(string s) { double v; return double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v) ? v : double.NaN; }
        static string T(string s) { return (s ?? "").Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '); }
        public string Line() { return string.Join("\t", new string[] { "DRIVE", T(Name), Letters, Kind, T(Trouble), T(Note), Answered ? "1" : "0", N(Size), N(Wear), N(Written), N(Hours), N(Heat), N(Spare) }); }
        public static Drive Read(string line) { string[] p = line.Split('\t'); return p.Length != 13 || p[0] != "DRIVE" ? null : new Drive { Name = p[1], Letters = p[2], Kind = p[3], Trouble = p[4], Note = p[5], Answered = p[6] == "1", Size = V(p[7]), Wear = V(p[8]), Written = V(p[9]), Hours = V(p[10]), Heat = V(p[11]), Spare = V(p[12]) }; }
    }

    public static class Health
    {
        // ---- what the records mean
        static double Big(byte[] b, int o) { return BitConverter.ToUInt64(b, o) + BitConverter.ToUInt64(b, o + 8) * 18446744073709551616.0; }
        public static bool Nvme(byte[] b, Drive d)        // the health page of the NVMe standard, 512 bytes
        {
            if (b == null || b.Length < 512 || b.All(x => x == 0)) return false; int kelvin = BitConverter.ToUInt16(b, 1); if (kelvin > 200 && kelvin < 420) d.Heat = kelvin - 273;
            d.Spare = b[3]; d.Wear = b[5]; d.Written = Big(b, 48) * 512000; d.Hours = Big(b, 128); d.Answered = true; int w = b[0];
            d.Trouble = (w & 8) != 0 ? "The drive has made itself read-only" : (w & 4) != 0 ? "The drive reports that it has become unreliable" : (w & 1) != 0 ? "The drive has almost used up its reserve" : (w & 16) != 0 ? "The drive's backup power for unsaved data has failed" : (w & 2) != 0 ? "The drive is too hot or too cold" : ""; return true;
        }
        // SATA drives keep a list of numbered figures. Which number means what differs by maker, so only the known ones are shown.
        class Figure { public int Value, Limit; public bool Vital; public ulong Raw; }
        static bool Sound(byte[] b) { if (b == null || b.Length < 512) return false; int s = 0; for (int i = 0; i < 512; i++) s += b[i]; return (s & 255) == 0 && b.Take(362).Any(x => x != 0); }
        public static bool Sata(byte[] b, byte[] limits, Drive d)
        {
            if (!Sound(b)) return false; Dictionary<int, Figure> f = new Dictionary<int, Figure>();
            for (int i = 0; i < 30; i++) { int o = 2 + i * 12; if (b[o] == 0) continue; f[b[o]] = new Figure { Vital = (b[o + 1] & 1) != 0, Value = b[o + 3], Raw = BitConverter.ToUInt32(b, o + 5) | (ulong)BitConverter.ToUInt16(b, o + 9) << 32 }; }
            if (Sound(limits)) for (int i = 0; i < 30; i++) { Figure x; int o = 2 + i * 12; if (limits[o] != 0 && f.TryGetValue(limits[o], out x)) x.Limit = limits[o + 1]; }
            Figure g; string n = d.Name.ToUpperInvariant(); bool disk = d.Kind == "Hard drive"; d.Answered = true;
            if (f.TryGetValue(9, out g)) { double h = (uint)g.Raw; if (h < 300000) d.Hours = h; } if (f.TryGetValue(194, out g) || f.TryGetValue(190, out g)) { int c = (int)(g.Raw & 255); if (c > 0 && c < 110) d.Heat = c; }
            if (!disk)
            {
                bool samsung = n.Contains("SAMSUNG"), crucial = n.StartsWith("CT") || n.Contains("CRUCIAL") || n.Contains("MICRON"), intel = n.Contains("INTEL"), inGiB = n.Contains("KINGSTON") || n.StartsWith("WD") || n.Contains("SANDISK");
                int left = samsung ? 177 : crucial ? 202 : intel ? 233 : 231; if (f.TryGetValue(left, out g) && g.Value >= 1 && g.Value <= 100) d.Wear = 100 - g.Value;
                double unit = samsung || crucial ? 512 : intel ? 33554432 : inGiB ? 1073741824 : 0; if (unit > 0 && f.TryGetValue(crucial ? 246 : 241, out g)) d.Written = g.Raw * unit;
            }
            Figure lost; double waiting = f.TryGetValue(197, out lost) ? (uint)lost.Raw : 0, replaced = f.TryGetValue(5, out lost) ? (uint)lost.Raw : 0;
            d.Trouble = f.Values.Any(x => x.Vital && x.Limit > 0 && x.Value > 0 && x.Value <= x.Limit) ? "The drive reports that it is failing" : disk && waiting > 0 ? waiting.ToString("N0") + (waiting == 1 ? " spot" : " spots") + " on the disk could not be read" : disk && replaced > 0 ? replaced.ToString("N0") + (replaced == 1 ? " damaged spot has" : " damaged spots have") + " been replaced" : ""; return true;
        }

        // ---- asking Windows
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, byte[] input, int inSize, byte[] output, int outSize, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll")] static extern bool GetDevicePowerState(SafeFileHandle h, out bool on);
        const uint Query = 0x2D1400;
        static SafeFileHandle Open(string what, uint access) { return CreateFile(@"\\.\" + what, access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero); }
        static byte[] Property(SafeFileHandle h, int id) { byte[] q = new byte[12], o = new byte[1024]; BitConverter.GetBytes(id).CopyTo(q, 0); int got; return DeviceIoControl(h, Query, q, 12, o, 1024, out got, IntPtr.Zero) && got >= 9 ? o : null; }
        static string Words(byte[] b, int at) { int o = BitConverter.ToInt32(b, at), e = o; if (o <= 0 || o >= b.Length) return ""; while (e < b.Length && b[e] != 0) e++; return Encoding.ASCII.GetString(b, o, e - o).Trim(); }
        static byte[] NvmePage(SafeFileHandle h)
        {
            byte[] b = new byte[8 + 40 + 512]; int[] ask = { 50, 0, 3, 2, 2, 0, 40, 512 }; for (int i = 0; i < ask.Length; i++) BitConverter.GetBytes(ask[i]).CopyTo(b, i * 4);        // device, standard question, NVMe, log page, page 2: health
            byte[] o = new byte[b.Length]; int got; if (!DeviceIoControl(h, Query, b, b.Length, o, o.Length, out got, IntPtr.Zero) || got < 48 + 512) return null; int at = 8 + BitConverter.ToInt32(o, 24); if (at < 48 || at + 512 > o.Length) return null; byte[] page = new byte[512]; Array.Copy(o, at, page, 0, 512); return page;
        }
        static byte[] SmartPage(SafeFileHandle h, int number, byte which)        // 0xD0: the figures, 0xD1: their limits
        {
            byte[] q = new byte[33], o = new byte[16 + 512 + 16]; BitConverter.GetBytes(512).CopyTo(q, 0); q[4] = which; q[5] = 1; q[6] = 1; q[7] = 0x4F; q[8] = 0xC2; q[9] = 0xA0; q[10] = 0xB0; q[12] = (byte)number; int got;
            if (!DeviceIoControl(h, 0x7C088, q, q.Length, o, o.Length, out got, IntPtr.Zero) || got < 16 + 512) return null; byte[] page = new byte[512]; Array.Copy(o, 16, page, 0, 512); return page;
        }
        static Dictionary<int, string> LettersByDisk()
        {
            Dictionary<int, string> d = new Dictionary<int, string>(); for (char c = 'A'; c <= 'Z'; c++) using (SafeFileHandle h = Open(c + ":", 0)) { if (h.IsInvalid) continue; byte[] o = new byte[8 + 24 * 32]; int got; if (!DeviceIoControl(h, 0x560000, null, 0, o, o.Length, out got, IntPtr.Zero) || got < 32) continue; int n = Math.Min(32, BitConverter.ToInt32(o, 0)); for (int i = 0; i < n; i++) { int disk = BitConverter.ToInt32(o, 8 + i * 24); string had; d.TryGetValue(disk, out had); if (had == null || !had.Contains(c + ":")) d[disk] = had == null ? c + ":" : had + " " + c + ":"; } } return d;
        }
        public static List<Drive> All()
        {
            List<Drive> o = new List<Drive>(); Dictionary<int, string> letters = LettersByDisk();
            for (int i = 0; i < 32; i++) using (SafeFileHandle h = Open("PhysicalDrive" + i, 0))
            {
                if (h.IsInvalid) continue; byte[] p = Property(h, 0); if (p == null) continue; int bus = BitConverter.ToInt32(p, 28); if (bus == 14 || bus == 15) continue;        // virtual disks
                string maker = Words(p, 12), model = Words(p, 16); Drive d = new Drive { Name = (maker.Length > 0 && maker != "ATA" && maker != "NVMe" && !model.StartsWith(maker, StringComparison.OrdinalIgnoreCase) ? maker + " " : "") + model }; if (d.Name.Length == 0) d.Name = "Drive " + i; string l; if (letters.TryGetValue(i, out l)) d.Letters = l;
                byte[] seek = Property(h, 7); d.Kind = bus == 17 ? "NVMe SSD" : bus == 7 ? "USB drive" : seek != null && seek[8] == 0 ? "SSD" : seek != null ? "Hard drive" : "Drive"; byte[] g = new byte[256]; int got; if (DeviceIoControl(h, 0x700A0, null, 0, g, 256, out got, IntPtr.Zero) && got >= 32) d.Size = BitConverter.ToInt64(g, 24);
                o.Add(d); if (bus == 7) { d.Note = "USB drives don't pass their health record on."; continue; } bool awake; if (GetDevicePowerState(h, out awake) && !awake) { d.Note = "This drive is asleep, and it isn't woken up just to ask."; continue; }
                bool refused = false; foreach (uint access in new uint[] { 0, 0xC0000000 }) using (SafeFileHandle a = Open("PhysicalDrive" + i, access)) { if (a.IsInvalid) { refused = Marshal.GetLastWin32Error() == 5; continue; } if (Nvme(NvmePage(a), d)) break; if (access != 0 && bus != 17 && Sata(SmartPage(a, i, 0xD0), SmartPage(a, i, 0xD1), d)) break; }
                if (!d.Answered) d.Note = refused ? "ADMIN" : "This drive, or its driver, doesn't pass its health record on.";
            }
            return o.OrderBy(d => d.Letters.Length == 0 ? "~" : d.Letters, StringComparer.Ordinal).ToList();
        }
        // SATA records only come from the tracker, once an hour. In between, a drive that won't answer this window keeps the record it gave the tracker.
        public static List<Drive> Merge(List<Drive> had, List<Drive> now) { return had == null ? now : now.Select(d => d.Answered || d.Note != "ADMIN" ? d : had.FirstOrDefault(h => h.Answered && h.Name == d.Name && h.Letters == d.Letters) ?? d).ToList(); }
        public static List<string> Lines() { List<string> o; try { o = All().Select(d => d.Line()).ToList(); } catch (Exception e) { o = new List<string> { "NOTE\t" + e.Message.Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' ') }; } o.Add("DEND"); return o; }
    }
}
