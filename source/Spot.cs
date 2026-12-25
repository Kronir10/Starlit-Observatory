// Starlit Observatory - where Stargazer belongs. Its place is remembered together with the screen it was put on,
// so that after a change of resolution it takes up the same part of the screen, and coming back is exact.
using System;
using System.Globalization;
using System.Linq;
using System.Windows;

namespace Observatory
{
    public class Spot        // all in real pixels
    {
        public string Screen; public Rect Area; public double X, Y, Wide, Scaling; public string Edges = "";        // Area: that screen at the time. Scaling: Windows' own scaling at the time, 1.25 for 125%. Edges: the sides of the screen it was snapped to, from L R T B

        public static Spot Read(string s)
        {
            string[] p = (s ?? "").Split(','); double[] v = new double[8]; if (p.Length != 9 && p.Length != 10) return null; for (int i = 0; i < 8; i++) if (!double.TryParse(p[i + 1], NumberStyles.Float, CultureInfo.InvariantCulture, out v[i])) return null;
            if (v[2] < 40 || v[5] < 100 || v[6] < 100 || v[7] < 0.5) return null; return new Spot { Screen = p[0], X = v[0], Y = v[1], Wide = v[2], Area = new Rect(v[3], v[4], v[5], v[6]), Scaling = v[7], Edges = p.Length == 10 ? p[9] : "" };
        }
        public override string ToString() { return (Screen ?? "").Replace(',', ' ') + "," + string.Join(",", new double[] { X, Y, Wide, Area.X, Area.Y, Area.Width, Area.Height, Scaling }.Select(d => d.ToString("0.###", CultureInfo.InvariantCulture)).ToArray()) + (Edges.Length > 0 ? "," + Edges : ""); }

        // The same place on the same screen as it is now, or on another one.
        public Rect On(Rect now)        // the height is not used
        {
            double grow = Math.Min(now.Width / Area.Width, now.Height / Area.Height), wide = Wide * grow, left = X - Area.Left, right = Area.Right - X - Wide;
            double x = left <= right ? now.Left + left * grow : now.Right - right * grow - wide, y = now.Top + (Y - Area.Top) * grow;        // measured from the nearer side
            x = Math.Max(now.Left - wide / 2, Math.Min(now.Right - wide / 2, x)); y = Math.Max(now.Top, Math.Min(now.Bottom - 60, y)); return new Rect(Math.Round(x), Math.Round(y), wide, 1);
        }
        // Snapping. "free" is the part of the screen the taskbar leaves, "walls" the sides (L R T B) with no other screen behind them: those can't be passed.
        public static Rect Snap(Rect at, Rect free, double reach, string walls)
        {
            double l = Math.Abs(at.Left - free.Left), r = Math.Abs(at.Right - free.Right), t = Math.Abs(at.Top - free.Top), b = Math.Abs(at.Bottom - free.Bottom);
            if (at.Left < free.Left && walls.Contains("L")) l = 0; else if (at.Right > free.Right && walls.Contains("R")) r = 0; if (at.Top < free.Top && walls.Contains("T")) t = 0; else if (at.Bottom > free.Bottom && walls.Contains("B")) b = 0;
            if (Math.Min(l, r) <= reach) at.X = l <= r ? free.Left : free.Right - at.Width; if (Math.Min(t, b) <= reach) at.Y = t <= b ? free.Top : free.Bottom - at.Height; return at;
        }
        public static string EdgesOf(Rect at, Rect free) { return (Math.Abs(at.Left - free.Left) < 1.5 ? "L" : Math.Abs(at.Right - free.Right) < 1.5 ? "R" : "") + (Math.Abs(at.Top - free.Top) < 1.5 ? "T" : Math.Abs(at.Bottom - free.Bottom) < 1.5 ? "B" : ""); }
        public Rect Held(Rect to, Rect free, double wide, double high)        // stays at its edge when its own size, the taskbar or the resolution changes
        {
            if (Edges.Contains("L")) to.X = free.Left; else if (Edges.Contains("R")) to.X = free.Right - wide; if (Edges.Contains("T")) to.Y = free.Top; else if (Edges.Contains("B")) to.Y = Math.Max(free.Top, free.Bottom - high); return to;
        }
        public bool SameSize(Rect now) { return Math.Abs(now.Width - Area.Width) < 1 && Math.Abs(now.Height - Area.Height) < 1; }
    }
}
