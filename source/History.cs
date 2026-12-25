// Starlit Observatory - reads Windows' own usage history (SRUDB.dat). Works on bytes already in memory: no database engine, and nothing is written.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace Observatory
{
public class HistoryRow { public DateTime Utc; public string App; public long Written; public long Read; public long Writes; }

public class HistoryFile : IDisposable
{
    class Column { public string Name; public int Id, Type, Size, Offset; }
    class Table { public string Name; public int Root; public List<Column> Columns = new List<Column>(); }
    class Node { public byte[] Page; public int Start, Length; }

    const string AppTable = "{D10CA2FE-6FCF-4F6D-848E-B2E99266FA89}";
    readonly Stream file; readonly int pageSize; readonly bool small; readonly long pages;
    readonly Dictionary<int, Table> tables = new Dictionary<int, Table>();
    public int BadPages;

    public HistoryFile(Stream from)
    {
        file = from;
        byte[] head = new byte[512];
        if (file.Read(head, 0, 512) < 512 || BitConverter.ToUInt32(head, 4) != 0x89ABCDEF) throw new InvalidDataException("not a Windows history database");
        pageSize = BitConverter.ToInt32(head, 236); if (pageSize == 0) pageSize = 4096;
        if (pageSize != 4096 && pageSize != 8192 && pageSize != 16384 && pageSize != 32768) throw new InvalidDataException("unknown page size " + pageSize);
        small = pageSize <= 8192; pages = file.Length / pageSize;
        ReadCatalog();
    }
    public void Dispose() { file.Dispose(); }

    byte[] ReadPage(int number)
    {
        if (number <= 0 || number + 2 > pages) return null;
        byte[] b = new byte[pageSize]; file.Position = (long)(number + 1) * pageSize;
        int got = 0; while (got < pageSize) { int n = file.Read(b, got, pageSize - got); if (n <= 0) return null; got += n; }
        return b;
    }
    static int U16(byte[] b, int o) { return b[o] | b[o + 1] << 8; }

    IEnumerable<Node> Leaves(int root)
    {
        Stack<int> todo = new Stack<int>(); HashSet<int> seen = new HashSet<int>(); todo.Push(root);
        while (todo.Count > 0)
        {
            int number = todo.Pop(); if (!seen.Add(number)) continue;
            byte[] p = ReadPage(number); if (p == null) { BadPages++; continue; }
            int flags = BitConverter.ToInt32(p, 36), count = U16(p, 34) & 0x0FFF, start = small ? 40 : 80, mask = small ? 0x1FFF : 0x7FFF;
            bool leaf = (flags & 2) != 0; if ((flags & 8) != 0) continue;
            List<int> children = new List<int>();
            for (int t = 1; t < count; t++)
            {
                int at = pageSize - 4 * (t + 1); if (at < start) { BadPages++; break; }
                int size = U16(p, at) & mask, raw = U16(p, at + 2), o = start + (raw & mask);
                if (size < 2 || o + size > pageSize) continue;
                int tag = small ? raw >> 13 : p[o + 1] >> 5, end = o + size;
                if ((tag & 2) != 0) continue;                 // deleted
                if ((tag & 4) != 0) o += 2;                   // shares the start of its key with the page
                if (o + 2 > end) continue;
                o += 2 + (U16(p, o) & 0x1FFF); if (o > end) continue;
                if (leaf) yield return new Node { Page = p, Start = o, Length = end - o };
                else if (end - o >= 4) children.Add(BitConverter.ToInt32(p, o));
            }
            for (int i = children.Count - 1; i >= 0; i--) todo.Push(children[i]);
        }
    }
    static int SizeOf(int type, int space)
    {
        switch (type) { case 1: case 2: return 1; case 3: case 17: return 2; case 4: case 6: case 14: return 4; case 5: case 7: case 8: case 15: case 18: return 8; case 16: return 16; default: return space; }
    }
    void ReadCatalog()
    {
        foreach (Node n in Leaves(4))
        {
            if (n.Length < 22) continue;
            byte[] p = n.Page; int d = n.Start, lastVar = p[d + 1], fixedEnd = U16(p, d + 2), vars = lastVar - 127;
            if (vars < 1 || fixedEnd + vars * 2 > n.Length) continue;
            int obj = BitConverter.ToInt32(p, d + 4), kind = U16(p, d + 8), id = BitConverter.ToInt32(p, d + 10), typeOrRoot = BitConverter.ToInt32(p, d + 14), space = BitConverter.ToInt32(p, d + 18);
            int nameLength = U16(p, d + fixedEnd) & 0x7FFF, nameAt = d + fixedEnd + vars * 2;
            if (nameAt + nameLength > d + n.Length) continue;
            string name = Encoding.ASCII.GetString(p, nameAt, nameLength);
            if (kind == 1) { Table t = Get(obj); t.Name = name; t.Root = typeOrRoot; }
            else if (kind == 2) Get(obj).Columns.Add(new Column { Name = name, Id = id, Type = typeOrRoot, Size = SizeOf(typeOrRoot, space) });
        }
        foreach (Table t in tables.Values)
        {
            t.Columns.Sort(delegate(Column a, Column b) { return a.Id.CompareTo(b.Id); });
            int o = 0; foreach (Column c in t.Columns) if (c.Id < 128) { c.Offset = o; o += c.Size; }
        }
    }
    Table Get(int id) { Table t; if (!tables.TryGetValue(id, out t)) tables[id] = t = new Table(); return t; }
    Table Find(string name) { foreach (Table t in tables.Values) if (string.Equals(t.Name, name, StringComparison.OrdinalIgnoreCase)) return t; throw new InvalidDataException("table not found: " + name); }
    static Column Col(Table t, string name) { foreach (Column c in t.Columns) if (c.Name == name) return c; throw new InvalidDataException("column not found: " + name); }

    static bool Fixed(Node n, Column c, out int at)
    {
        at = 0; byte[] p = n.Page; int d = n.Start, last = p[d]; if (n.Length < 4 || c.Id > last) return false;
        int map = d + U16(p, d + 2) - (last + 7) / 8, bit = c.Id - 1;
        at = d + 4 + c.Offset; if (at + c.Size > d + n.Length) return false;
        return (p[map + bit / 8] & 1 << bit % 8) == 0;
    }
    byte[] Tagged(Node n, int id)
    {
        byte[] p = n.Page; int d = n.Start, vars = Math.Max(0, p[d + 1] - 127), offsets = d + U16(p, d + 2), start = offsets + vars * 2, end = d + n.Length;
        if (vars > 0) start += U16(p, offsets + vars * 2 - 2) & 0x7FFF;
        if (start + 4 > end) return null;
        int mask = small ? 0x1FFF : 0x7FFF, count = (U16(p, start + 2) & mask) / 4;
        for (int i = 0; i < count && start + i * 4 + 4 <= end; i++)
        {
            if (U16(p, start + i * 4) != id) continue;
            int raw = U16(p, start + i * 4 + 2), a = start + (raw & mask), z = i + 1 < count ? start + (U16(p, start + i * 4 + 6) & mask) : end, flags = 0;
            if (a > end || z > end || z < a || small && (raw & 0x2000) != 0) return null;
            if ((!small || (raw & 0x4000) != 0) && a < z) flags = p[a++];
            if ((flags & 0x20) != 0) return null;
            if ((flags & 0x0C) != 0) return null;   // kept in a separate part of the file
            byte[] v = new byte[z - a]; Array.Copy(p, a, v, 0, v.Length);
            return (flags & 2) != 0 ? Unpack(v) : v;
        }
        return null;
    }
    static byte[] Unpack(byte[] v)       // 7 bits per character
    {
        int scheme = v[0] >> 3; if (scheme != 1 && scheme != 2) return v;
        List<byte> o = new List<byte>(); int bits = 0, held = 0, total = ((v[0] & 7) + 1 + (v.Length - 2) * 8) / 7;
        for (int i = 1; i < v.Length && total > 0; i++) { held |= v[i] << bits; bits += 8; while (bits >= 7 && total > 0) { o.Add((byte)(held & 127)); if (scheme == 2) o.Add(0); held >>= 7; bits -= 7; total--; } }
        return o.ToArray();
    }

    public List<HistoryRow> Rows()
    {
        Table ids = Find("SruDbIdMapTable"), apps = Find(AppTable);
        Column idType = Col(ids, "IdType"), idIndex = Col(ids, "IdIndex"), idBlob = Col(ids, "IdBlob");
        Dictionary<int, string> names = new Dictionary<int, string>(); int at;
        foreach (Node n in Leaves(ids.Root))
        {
            if (!Fixed(n, idIndex, out at)) continue; int index = BitConverter.ToInt32(n.Page, at);
            if (!Fixed(n, idType, out at)) continue; int type = n.Page[at];
            byte[] blob = Tagged(n, idBlob.Id);
            names[index] = blob == null ? "(unnamed)" : type == 3 ? "(user)" : Encoding.Unicode.GetString(blob).TrimEnd('\0');
        }
        Column time = Col(apps, "TimeStamp"), app = Col(apps, "AppId"), fw = Col(apps, "ForegroundBytesWritten"), bw = Col(apps, "BackgroundBytesWritten"), fr = Col(apps, "ForegroundBytesRead"), br = Col(apps, "BackgroundBytesRead"), fo = Col(apps, "ForegroundNumWriteOperations"), bo = Col(apps, "BackgroundNumWriteOperations");
        List<HistoryRow> rows = new List<HistoryRow>();
        foreach (Node n in Leaves(apps.Root))
        {
            if (!Fixed(n, time, out at)) continue; double when = BitConverter.ToDouble(n.Page, at); if (!(when > 30000 && when < 80000)) continue;
            HistoryRow r = new HistoryRow { Utc = DateTime.FromOADate(when), App = "(unknown)" }; string s;
            if (Fixed(n, app, out at) && names.TryGetValue(BitConverter.ToInt32(n.Page, at), out s)) r.App = s;
            r.Written = Long(n, fw) + Long(n, bw); r.Read = Long(n, fr) + Long(n, br); r.Writes = Long(n, fo) + Long(n, bo);
            rows.Add(r);
        }
        return rows;
    }
    static long Long(Node n, Column c) { int at; if (!Fixed(n, c, out at)) return 0; return c.Size == 8 ? BitConverter.ToInt64(n.Page, at) : c.Size == 4 ? BitConverter.ToUInt32(n.Page, at) : 0; }
}
}
