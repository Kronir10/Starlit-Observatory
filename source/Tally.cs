// Starlit Observatory - turns Windows' raw file and disk events into totals by app, drive and file.
// Has no Windows calls of its own, so it can be tested with made-up events.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace Observatory
{
    public class FileUse
    {
        public string Name; public long Asked, OnDisk; public int Disk = -1; public double ClosedAt;
        public Dictionary<string, long> Apps, Savers;
        public bool Any { get { return Asked > 0 || OnDisk > 0; } }
    }
    public class Total { public string App, Drive; public double Asked, OnDisk; }
    public class FileTotal { public string Path, App; public double Asked, OnDisk; }

    public class Tally
    {
        public static readonly Guid FileIo = new Guid("90cbdc39-4a3e-11d1-84f4-0000f80464e3"), DiskIo = new Guid("3d6fa8d4-fe05-11d0-9dda-00c04fd7ba7c"),
            ProcessGuid = new Guid("3d6fa8d0-fe05-11d0-9dda-00c04fd7ba7c"), ThreadGuid = new Guid("3d6fa8d1-fe05-11d0-9dda-00c04fd7ba7c");
        public const string Unknown = "(closed app)";
        const double Keep = 120, RenameWindow = 60; const int FilesKept = 400;

        readonly Dictionary<ulong, FileUse> open = new Dictionary<ulong, FileUse>(), recent = new Dictionary<ulong, FileUse>();
        class Handle { public string Name, App; } readonly Dictionary<ulong, Handle> byObject = new Dictionary<ulong, Handle>();        // files being opened, and who opened them
        readonly Dictionary<int, int> threads = new Dictionary<int, int>(); readonly Dictionary<int, string> names = new Dictionary<int, string>();
        readonly Dictionary<string, Total> totals = new Dictionary<string, Total>(); readonly Dictionary<string, FileTotal> files = new Dictionary<string, FileTotal>(StringComparer.OrdinalIgnoreCase);
        readonly Func<string, string> friendly; readonly Func<int, string> letter;
        public double Clock;                    // seconds, moved on by whoever feeds the events

        public Tally(Func<string, string> friendlyPath, Func<int, string> driveOfDisk) { friendly = friendlyPath; letter = driveOfDisk; }

        static int I32(IntPtr p, int o) { return Marshal.ReadInt32(p, o); }
        static ulong Ptr(IntPtr p, int o) { return (ulong)Marshal.ReadInt64(p, o); }
        static string Wide(IntPtr p, int o, int length) { string s = Marshal.PtrToStringUni(new IntPtr(p.ToInt64() + o), Math.Max(0, (length - o) / 2)); int z = s.IndexOf('\0'); return z < 0 ? s : s.Substring(0, z); }

        public void NameProcess(int id, string name) { if (!names.ContainsKey(id)) names[id] = name; }
        string AppOf(int pid) { string s; return pid == 0 || pid == 4 ? "System" : names.TryGetValue(pid, out s) ? s : Unknown; }
        FileUse Use(ulong key)
        {
            FileUse f; if (open.TryGetValue(key, out f)) return f; if (recent.TryGetValue(key, out f) && Clock - f.ClosedAt < Keep) return f;     // Windows often saves a file just after its app closed it
            open[key] = f = new FileUse(); return f;
        }

        public void Add(Guid kind, int op, int version, int pid, int tid, IntPtr d, int length)
        {
            if (kind == FileIo)
            {
                if (op == 68) FileWrite(version, pid, d, length);
                else if (op == 0 || op == 32) { if (length >= 10) Named(Ptr(d, 0), Wide(d, 8, length)); }
                else if (op == 35) { if (length >= 8) Close(Ptr(d, 0)); }
                else if (op == 36) { if (length >= 10 && Wants(Ptr(d, 0))) Found(Ptr(d, 0), Wide(d, 8, length)); }
                else if (op == 64) { int at = version <= 2 ? 36 : 32, obj = version <= 2 ? 16 : 8; if (length > at + 2) { int who = pid, p; if (who <= 0 && !threads.TryGetValue(version <= 2 ? I32(d, 8) : I32(d, 16), out p)) who = -1; else if (who <= 0) who = threads[version <= 2 ? I32(d, 8) : I32(d, 16)]; byObject[Ptr(d, obj)] = new Handle { Name = Wide(d, at, length), App = AppOf(who) }; } }
                else if (op == 66) { int obj = version <= 2 ? 16 : 8; if (length >= obj + 8) byObject.Remove(Ptr(d, obj)); }
            }
            else if (kind == DiskIo)
            {
                if (op != 11) return; if (length < 48) return;
                int thread = length >= 52 ? I32(d, 48) : tid, p; FileUse f = Use(Ptr(d, 24)); f.OnDisk += (uint)I32(d, 8); f.Disk = I32(d, 0);
                string who = threads.TryGetValue(thread, out p) ? AppOf(p) : "System"; long had; if (f.Savers == null) f.Savers = new Dictionary<string, long>(1); f.Savers.TryGetValue(who, out had); f.Savers[who] = had + (uint)I32(d, 8);
            }
            else if (kind == ThreadGuid) { if (length >= 8 && (op == 1 || op == 3)) threads[I32(d, 4)] = I32(d, 0); }
            else if (kind == ProcessGuid)
            {
                if (op != 1 && op != 3 || length < 36) return;
                int o = version >= 4 ? 36 : version == 3 ? 32 : 24; if (o + 4 > length) return;
                if (I32(d, o) == 0) o += 4; else { if (o + 18 > length) return; o += 24 + 4 * Marshal.ReadByte(d, o + 17); }
                StringBuilder s = new StringBuilder(); while (o < length) { byte b = Marshal.ReadByte(d, o++); if (b == 0) break; s.Append((char)b); }
                if (s.Length > 0) names[I32(d, 8)] = s.ToString();
            }
        }
        void FileWrite(int version, int pid, IntPtr d, int length)
        {
            bool old = version <= 2; if (length < (old ? 48 : 44)) return;
            if ((I32(d, old ? 44 : 40) & 0x42) != 0) return;          // Windows saving its cache; the app's own write was counted earlier
            if (pid <= 0 && !threads.TryGetValue(old ? I32(d, 16) : I32(d, 32), out pid)) pid = -1;
            FileUse f = Use(Ptr(d, old ? 32 : 24)); Handle h; byObject.TryGetValue(Ptr(d, old ? 24 : 16), out h); if (f.Name == null && h != null && h.Name.Length > 0) f.Name = h.Name;
            long size = (uint)I32(d, old ? 40 : 36), was; string app = AppOf(pid); if (app == "System" && h != null && h.App != Unknown) app = h.App;        // Windows 11 copies files by itself when an app asks; the app that opened the file is the one behind it
            if (f.Apps == null) f.Apps = new Dictionary<string, long>(2);
            f.Apps.TryGetValue(app, out was); f.Apps[app] = was + size; f.Asked += size;
        }

        // ---- names: files get one when they are opened, lose it when Windows lets go of them, and can be renamed in between
        static bool Renamed(string a, string b)        // "movie.zip.part" and "movie.zip", in the same folder
        {
            if (a == null || b == null) return false; int x = a.LastIndexOf('\\'), y = b.LastIndexOf('\\');
            return x > 0 && x == y && Math.Min(a.Length, b.Length) - x > 3 && (a.StartsWith(b, StringComparison.OrdinalIgnoreCase) || b.StartsWith(a, StringComparison.OrdinalIgnoreCase));
        }
        void Named(ulong key, string name)
        {
            if (name.Length == 0) return; FileUse f;
            if (open.TryGetValue(key, out f)) { if (f.Name == null || f.Name == name || Renamed(f.Name, name)) { f.Name = name; return; } Close(key); }
            else if (recent.TryGetValue(key, out f) && Clock - f.ClosedAt < RenameWindow && Renamed(f.Name, name)) { recent.Remove(key); f.Name = name; open[key] = f; return; }
            FileUse old; if (recent.TryGetValue(key, out old)) { recent.Remove(key); Fold(old); }
            open[key] = new FileUse { Name = name };
        }
        void Close(ulong key)
        {
            FileUse f, old; if (!open.TryGetValue(key, out f)) return; open.Remove(key);
            if (!f.Any) return; if (recent.TryGetValue(key, out old)) Fold(old); f.ClosedAt = Clock; recent[key] = f;
        }
        public bool Wants(ulong key) { FileUse f; return open.TryGetValue(key, out f) && f.Name == null; }
        public void Found(ulong key, string name) { FileUse f; if (name.Length > 0 && open.TryGetValue(key, out f) && f.Name == null) f.Name = name; }
        public double Nameless() { double n = 0; foreach (FileUse f in open.Values) if (f.Name == null) n += Math.Max(f.OnDisk, f.Asked); return n; }

        // ---- totals
        public static string Label(string app, string path)       // Windows' own writes, in plain words
        {
            if (app != "System" && app != "Registry") return app; string p = path ?? "";
            if (app == "Registry") return "Windows: registry";
            if (p.IndexOf("\\System Volume Information\\", StringComparison.OrdinalIgnoreCase) >= 0) return "Windows: restore points";
            if (p.IndexOf("\\$") >= 0 && p.IndexOf("\\$Recycle", StringComparison.OrdinalIgnoreCase) < 0) return "Windows: file records";
            if (p.EndsWith("\\pagefile.sys", StringComparison.OrdinalIgnoreCase) || p.EndsWith("\\swapfile.sys", StringComparison.OrdinalIgnoreCase) || p.EndsWith("\\hiberfil.sys", StringComparison.OrdinalIgnoreCase)) return "Windows: page file";
            return "Windows";
        }
        // Files that belong to Windows or to the drive itself. Whichever app happens to be running can be the one that saves them, so the app gets no credit.
        static readonly string[] Folders = { "$Recycle", "$Win", "$SysReset", "$GetCurrent" };
        public static bool Shared(string path)
        {
            if (path == null) return false; if (path.IndexOf("\\System Volume Information\\", StringComparison.OrdinalIgnoreCase) >= 0) return true; int root = path.Length > 2 && path[1] == ':' ? 2 : path.StartsWith("\\Device\\", StringComparison.OrdinalIgnoreCase) ? path.IndexOf('\\', 8) : -1;
            if (root < 0 || root + 2 >= path.Length || path[root] != '\\') return false; string rest = path.Substring(root + 1);
            if (rest[0] == '$') { foreach (string s in Folders) if (rest.StartsWith(s, StringComparison.OrdinalIgnoreCase)) return false; return true; }
            return rest.Equals("pagefile.sys", StringComparison.OrdinalIgnoreCase) || rest.Equals("swapfile.sys", StringComparison.OrdinalIgnoreCase) || rest.Equals("hiberfil.sys", StringComparison.OrdinalIgnoreCase);
        }
        void Share(FileUse f, Dictionary<string, Total> to, Dictionary<string, FileTotal> toFiles)
        {
            string path = f.Name == null ? null : friendly(f.Name), drive = path != null && path.Length > 1 && path[1] == ':' ? path.Substring(0, 2).ToUpperInvariant() : f.Disk >= 0 ? letter(f.Disk) : "Other", most = null; long top = -1;
            if (f.Apps != null && f.Asked > 0) foreach (KeyValuePair<string, long> a in f.Apps) { string who = Label(a.Key, path); Put(to, who, drive, a.Value, (double)f.OnDisk * a.Value / f.Asked); if (a.Value > top) { top = a.Value; most = who; } }
            else if (f.Savers == null || Shared(path)) { most = Label("System", path); Put(to, most, drive, 0, f.OnDisk); }
            else foreach (KeyValuePair<string, long> a in f.Savers) { string who = Label(a.Key, path); Put(to, who, drive, 0, a.Value); if (a.Value > top) { top = a.Value; most = who; } }
            FileTotal t; string shown = path ?? "(name not given)"; if (!toFiles.TryGetValue(shown, out t)) toFiles[shown] = t = new FileTotal { Path = shown, App = most }; t.Asked += f.Asked; t.OnDisk += f.OnDisk;
        }
        static void Put(Dictionary<string, Total> to, string app, string drive, double asked, double disk) { string k = app + "\t" + drive; Total t; if (!to.TryGetValue(k, out t)) to[k] = t = new Total { App = app, Drive = drive }; t.Asked += asked; t.OnDisk += disk; }
        void Fold(FileUse f)
        {
            if (!f.Any) return; Share(f, totals, files);
            if (files.Count > FilesKept * 5) foreach (string k in files.OrderBy(x => Math.Max(x.Value.OnDisk, x.Value.Asked / 4)).Take(files.Count - FilesKept).Select(x => x.Key).ToList()) files.Remove(k);
        }
        public void Snapshot(out List<Total> byApp, out List<FileTotal> byFile, int most)
        {
            foreach (KeyValuePair<ulong, FileUse> r in recent.Where(r => Clock - r.Value.ClosedAt >= Keep).ToList()) { recent.Remove(r.Key); Fold(r.Value); }
            Dictionary<string, Total> t = new Dictionary<string, Total>(); foreach (Total x in totals.Values) Put(t, x.App, x.Drive, x.Asked, x.OnDisk);
            Dictionary<string, FileTotal> n = new Dictionary<string, FileTotal>(StringComparer.OrdinalIgnoreCase); foreach (FileTotal x in files.Values) n[x.Path] = new FileTotal { Path = x.Path, App = x.App, Asked = x.Asked, OnDisk = x.OnDisk };
            foreach (FileUse f in open.Values) if (f.Any) Share(f, t, n); foreach (FileUse f in recent.Values) Share(f, t, n);
            byApp = t.Values.ToList(); List<FileTotal> ranked = n.Values.OrderByDescending(x => x.OnDisk).ThenByDescending(x => x.Asked).ToList(); byFile = ranked.Take(most).Concat(ranked.Skip(most).OrderByDescending(x => x.Asked).Take(most / 3).Where(x => x.Asked > 0)).ToList();       // and files with many writes that never reached the drive
        }
        public string Sizes() { return open.Count + " open, " + recent.Count + " recent, " + byObject.Count + " handles, " + files.Count + " files"; }        // for the tests: nothing may pile up
    }
}
