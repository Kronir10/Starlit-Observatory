// Starlit Observatory - which apps use the most processor time and memory. One question to Windows for all of them; no admin rights needed.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;

namespace Observatory
{
    public class Use { public string App; public double Amount; }

    public class Busy
    {
        [DllImport("ntdll.dll")] static extern int NtQuerySystemInformation(int what, IntPtr to, int size, out int needed);
        class One { public int Id; public string App; public long Time, Memory; }
        Dictionary<int, One> before; readonly Stopwatch clock = new Stopwatch(); int room = 1 << 20;

        List<One> Read()
        {
            for (int tries = 0; tries < 6; tries++)
            {
                IntPtr p = Marshal.AllocHGlobal(room);
                try
                {
                    int needed, e = NtQuerySystemInformation(5, p, room, out needed); if (e == unchecked((int)0xC0000004)) { room = Math.Max(room * 2, needed + 65536); continue; } if (e != 0) return null;
                    List<One> o = new List<One>(); int at = 0;
                    while (true)
                    {
                        IntPtr r = new IntPtr(p.ToInt64() + at); int next = Marshal.ReadInt32(r), length = (ushort)Marshal.ReadInt16(r, 56), id = (int)Marshal.ReadInt64(r, 80); IntPtr name = Marshal.ReadIntPtr(r, 64);
                        if (id != 0) { long mine = Marshal.ReadInt64(r, 8); string n = length > 0 && name != IntPtr.Zero ? Marshal.PtrToStringUni(name, length / 2) : "Windows"; o.Add(new One { Id = id, App = id == 4 ? "Windows" : n.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) ? n.Substring(0, n.Length - 4) : n, Time = Marshal.ReadInt64(r, 40) + Marshal.ReadInt64(r, 48), Memory = mine > 0 ? mine : Marshal.ReadInt64(r, 144) }); }
                        if (next == 0) return o; at += next;
                    }
                }
                finally { Marshal.FreeHGlobal(p); }
            }
            return null;
        }
        // The names of the programs that are running, or of those among them that are asked for, such as "game.exe".
        public HashSet<string> Names() { return Names(null); }
        public HashSet<string> Names(HashSet<int> only) { List<One> all = Read(); return new HashSet<string>(all == null ? new string[0] : all.Where(o => only == null || only.Contains(o.Id)).Select(o => o.App + ".exe"), StringComparer.OrdinalIgnoreCase); }
        static List<Use> Most(IEnumerable<Use> all) { return all.GroupBy(u => u.App, StringComparer.OrdinalIgnoreCase).Select(g => new Use { App = g.Key, Amount = g.Sum(u => u.Amount) }).Where(u => u.Amount > 0).OrderByDescending(u => u.Amount).Take(3).ToList(); }

        // graphics: memory on the graphics card, by process
        public void Take(Reading r, Dictionary<int, CardUse> graphics, bool top)
        {
            List<One> now = Read(); if (now == null) return; double ticks = clock.IsRunning ? clock.Elapsed.TotalSeconds * 1e7 * Environment.ProcessorCount : 0; clock.Restart(); One was;
            if (top) r.TopMemory = Most(now.Select(o => new Use { App = o.App, Amount = o.Memory }));
            if (top && before != null && ticks > 0) r.TopCpu = Most(now.Select(o => new Use { App = o.App, Amount = before.TryGetValue(o.Id, out was) && was.App == o.App && o.Time >= was.Time ? (o.Time - was.Time) / ticks * 100 : 0 }));
            before = now.ToDictionary(o => o.Id); if (graphics == null) return; r.Card = new Dictionary<string, CardUse>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<int, CardUse> g in graphics) { if (!before.TryGetValue(g.Key, out was)) continue; CardUse u; if (!r.Card.TryGetValue(was.App, out u)) r.Card[was.App] = u = new CardUse(); u.Real += g.Value.Real; u.Listed += g.Value.Listed; }
            if (top) r.TopGraphics = Most(r.Card.Select(c => new Use { App = c.Key, Amount = c.Value.Real }));
        }
    }
}
