// Starlit Observatory - reads a file that Windows itself is using. Read-only: the file is never changed, closed or unlocked.
// 1. a normal read  2. straight from where the file sits on the drive  3. a copy made by esentutl, the tool Windows has for this kind of file
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace Observatory
{
    public class Piece { public long From, To, At; }        // clusters From..To of the file sit at cluster At of the drive; At is -1 for an empty stretch

    public static class Reach
    {
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint how, uint flags, IntPtr template);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool DeviceIoControl(SafeFileHandle h, uint code, ref long from, int inSize, byte[] output, int outSize, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool GetFileSizeEx(SafeFileHandle h, out long size);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool SetFilePointerEx(SafeFileHandle h, long to, IntPtr now, uint how);
        [DllImport("kernel32.dll", SetLastError = true)] static extern bool ReadFile(SafeFileHandle h, byte[] to, int count, out int got, IntPtr overlapped);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] static extern bool GetDiskFreeSpace(string root, out uint sectors, out uint bytes, out uint free, out uint all);
        const long Most = 1L << 30;

        public static byte[] Normally(string path)
        {
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                if (f.Length > Most) throw new IOException("the file is too big"); byte[] b = new byte[f.Length]; int at = 0, n; while (at < b.Length && (n = f.Read(b, at, b.Length - at)) > 0) at += n;
                if (at < b.Length) Array.Resize(ref b, at); return b;
            }
        }

        // ---- straight from the drive
        public static long Pieces(byte[] answer, int got, List<Piece> to)        // Windows' list of where a file sits; returns where the next list starts
        {
            if (got < 16) throw new IOException("the drive map was cut short"); int count = BitConverter.ToInt32(answer, 0); long from = BitConverter.ToInt64(answer, 8);
            for (int i = 0; i < count; i++) { int o = 16 + i * 16; if (o + 16 > got) throw new IOException("the drive map was cut short"); long next = BitConverter.ToInt64(answer, o); if (next <= from) throw new IOException("the drive map makes no sense"); to.Add(new Piece { From = from, To = next, At = BitConverter.ToInt64(answer, o + 8) }); from = next; }
            return from;
        }
        public static byte[] Join(List<Piece> pieces, long size, int cluster, Func<long, byte[], int, bool> read)        // read(place on the drive, buffer, count)
        {
            byte[] all = new byte[size]; int chunk = Math.Max(cluster, (1 << 20) / cluster * cluster); byte[] b = new byte[chunk]; long reached = 0;
            foreach (Piece p in pieces)
            {
                if (p.From * cluster != reached) throw new IOException("the drive map has a hole"); long length = (p.To - p.From) * cluster;
                if (p.At >= 0) for (long o = 0; o < length && reached + o < size; o += chunk)
                {
                    int n = (int)Math.Min(chunk, length - o); if (!read(p.At * cluster + o, b, n)) throw new Win32Exception(Marshal.GetLastWin32Error());
                    Array.Copy(b, 0, all, reached + o, Math.Min(n, size - reached - o));
                }
                reached += length;
            }
            if (reached < size) throw new IOException("the drive map ends early"); return all;
        }
        public static byte[] FromDrive(string path)
        {
            string root = Path.GetPathRoot(path); if ((File.GetAttributes(path) & (FileAttributes.Compressed | FileAttributes.Encrypted)) != 0) throw new IOException("the file is compressed or encrypted");
            List<Piece> pieces = new List<Piece>(); long size, from = 0; uint sectors, bytes, x, y; if (!GetDiskFreeSpace(root, out sectors, out bytes, out x, out y)) throw new Win32Exception(); int cluster = checked((int)(sectors * bytes));
            using (SafeFileHandle f = CreateFile(path, 0x80, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))        // 0x80: asks only where the file is and how big, which a lock does not prevent
            {
                if (f.IsInvalid) throw new Win32Exception(); if (!GetFileSizeEx(f, out size)) throw new Win32Exception(); if (size <= 0 || size > Most) throw new IOException("unexpected size " + size);
                byte[] answer = new byte[65536]; while (true) { int got; bool done = DeviceIoControl(f, 0x90073, ref from, 8, answer, answer.Length, out got, IntPtr.Zero); int e = Marshal.GetLastWin32Error(); if (!done && e != 234) throw new Win32Exception(e); from = Pieces(answer, got, pieces); if (done) break; }
            }
            using (SafeFileHandle d = CreateFile(@"\\.\" + root.Substring(0, 2), 0x80000000, 7, IntPtr.Zero, 3, 0, IntPtr.Zero))
            {
                if (d.IsInvalid) throw new Win32Exception();
                return Join(pieces, size, cluster, delegate(long at, byte[] b, int n) { int got; return SetFilePointerEx(d, at, IntPtr.Zero, 0) && ReadFile(d, b, n, out got, IntPtr.Zero) && got == n; });
            }
        }

        // ---- Windows' own tool; it needs a temporary copy, so it comes last
        public static byte[] WithTool(string path)
        {
            string copy = Path.Combine(Path.GetTempPath(), "observatory-" + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                ProcessStartInfo s = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "esentutl.exe"), "/y \"" + path + "\" /vss /d \"" + copy + "\"") { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true };
                using (Process p = Process.Start(s)) { p.StandardOutput.ReadToEnd(); p.WaitForExit(); if (p.ExitCode != 0 || !File.Exists(copy)) throw new IOException("esentutl answered " + p.ExitCode); } return Normally(copy);
            }
            finally { foreach (string f in new string[] { copy, Path.ChangeExtension(copy, ".jfm") }) try { if (File.Exists(f)) File.Delete(f); } catch { } }
        }
    }
}
