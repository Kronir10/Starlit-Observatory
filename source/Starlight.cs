// Starlit Observatory - the night sky look: the horizon, faint stars, comet bars and constellation lines.
// Nebula and Glass have all of it, Void has a gray version without the faint stars, and Light and Dark stay plain.
// Everything here is still. It is drawn once and again only when something about it changes.
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Observatory
{
    // The brushes of the look, made once for each theme. Themes.cs gives them to the windows under the key "Look".
    public sealed class Starlight
    {
        public bool On, Stars;        // Stars: the faint ones in the background
        public Brush Curve, Halo, Line, Knot, Spark, Tip, Glow, Comet, Tab; public Color? Tint; public Color Blue, Purple;
        public static readonly Color[] Dust = { Themes.ParseColor("#C2CCFF"), Themes.ParseColor("#C9A8FF") };

        public static Starlight Plain() { return new Starlight(); }
        public static Starlight Night(string blue, string light, string purple, string tint, string line, string lineEnd, string tab, bool stars)        // tab: behind the name of the page you are on
        {
            Color b = Themes.ParseColor(blue), m = Themes.ParseColor(light), p = Themes.ParseColor(purple); GradientStopCollection curve = new GradientStopCollection { new GradientStop(Clear(b), 0), new GradientStop(b, 0.3), new GradientStop(m, 0.55), new GradientStop(p, 0.75), new GradientStop(Clear(p), 1) };
            return new Starlight
            {
                On = true, Stars = stars, Blue = b, Purple = p, Tint = tint == null ? (Color?)null : Themes.ParseColor(tint), Curve = Across(curve, 1), Halo = Across(curve, 0.25), Line = Across(new GradientStopCollection { new GradientStop(Themes.ParseColor(line), 0), new GradientStop(Themes.ParseColor(lineEnd), 1) }, 1),
                Knot = Themes.MakeBrush(line), Spark = Themes.MakeBrush(light), Tip = Themes.MakeBrush("#FFFFFF"), Glow = Halo0(p), Comet = Trail(b, p), Tab = Themes.MakeBrush(tab)
            };
        }
        public static Color Clear(Color c) { return Fade(c, 0); }
        public static Color Fade(Color c, double share) { c.A = (byte)Math.Round(c.A * share); return c; }
        static Brush Across(GradientStopCollection stops, double opacity) { LinearGradientBrush b = new LinearGradientBrush(stops.Clone(), new Point(0, 0), new Point(1, 0)) { Opacity = opacity }; b.Freeze(); return b; }
        public static Brush Trail(Color from, Color to) { return Across(new GradientStopCollection { new GradientStop(Clear(from), 0), new GradientStop(from, 0.45), new GradientStop(to, 1) }, 1); }
        public static Brush Halo0(Color c) { RadialGradientBrush b = new RadialGradientBrush(new GradientStopCollection { new GradientStop(Fade(c, 0.75), 0), new GradientStop(Fade(c, 0.35), 0.4), new GradientStop(Clear(c), 1) }); b.Freeze(); return b; }

        // A small star with four points.
        public static Geometry Star(double x, double y, double r)
        {
            double n = r * 0.14; StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext c = g.Open()) { c.BeginFigure(new Point(x, y - r), true, true); c.QuadraticBezierTo(new Point(x + n, y - n), new Point(x + r, y), false, false); c.QuadraticBezierTo(new Point(x + n, y + n), new Point(x, y + r), false, false); c.QuadraticBezierTo(new Point(x - n, y + n), new Point(x - r, y), false, false); c.QuadraticBezierTo(new Point(x - n, y - n), new Point(x, y - r), false, false); }
            g.Freeze(); return g;
        }
        public void DrawTip(DrawingContext d, Point at, double r, Brush glow) { d.DrawEllipse(glow ?? Glow, null, at, r * 2.8, r * 2.8); d.DrawEllipse(Tip, null, at, r, r); }
        static double Scale(Visual v) { double one = VisualTreeHelper.GetDpi(v).DpiScaleY; PresentationSource s = PresentationSource.FromVisual(v); if (s == null || s.RootVisual == null || s.RootVisual == v) return one; MatrixTransform t = v.TransformToAncestor(s.RootVisual) as MatrixTransform; return t == null || t.Matrix.M22 <= 0 ? one : one * t.Matrix.M22; }        // Stargazer is also made larger or smaller to fit a new resolution
        // Keeps a straight line sharp, and equally thick everywhere, at any scaling.
        public static void Sharp(Chart on, DrawingContext d, Brush b, Rect r) { double one = Scale(on); r.Height = Math.Max(1, Math.Round(r.Height * one)) / one; GuidelineSet g = new GuidelineSet(new double[] { r.Left, r.Right }, new double[] { r.Top, r.Bottom }); g.Freeze(); d.PushGuidelineSet(g); d.DrawRectangle(b, null, r); d.Pop(); }
    }

    // The faint stars. Each has its own place, so they stay put when Stargazer gets longer or the window wider.
    public class FaintStars : Chart
    {
        public double Tile = 870; public int Each = 46; public bool Wide;        // Wide: the header, which fills up from left to right instead of from top to bottom, and has the horizon below it
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (Look == null || !Look.Stars || w < 10 || h < 10) return; double along = Wide ? w : h, across = Wide ? h : w;
            for (int t = 0; t * Tile < along; t++)
            {
                Random r = new Random(41 + t); for (int i = 0; i < Each; i++)
                {
                    double a = (t + (i + r.NextDouble()) / Each) * Tile, c = r.NextDouble() * across, size = 0.4 + 0.7 * r.NextDouble(), seen = 0.18 + 0.4 * r.NextDouble(); Color color = Starlight.Dust[r.Next(2)]; Point p = Wide ? new Point(a, c) : new Point(c, a);
                    if (a > along - 2 || Wide && p.Y > Horizon.At(p.X / w, h) - 4) continue; SolidColorBrush b = new SolidColorBrush(Starlight.Fade(color, seen)); b.Freeze(); d.DrawEllipse(b, null, p, size, size);
                }
            }
        }
    }

    // A glowing curve like the edge of a planet, highest in the middle. On Stargazer it runs along the top, in the main window it is the lower edge of the header.
    public class Horizon : Chart
    {
        public bool Header; const double Rise = 22, Depth = 78;
        public static double At(double share, double foot) { return foot - 4 * Rise * share * (1 - share); }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (Look == null || !Look.On || w < 10) return; double k = Header ? 1 : w / 340, foot = Header ? h : 30 * k, rise = Rise * k; Point from = new Point(0, foot), bend = new Point(w / 2, foot - 2 * rise), to = new Point(w, foot);
            if (Header) d.DrawGeometry(Ink("Header"), null, Under(from, bend, to, 0));
            if (Look.Tint != null) { double top = foot - rise, end = top + Depth * k; LinearGradientBrush b = new LinearGradientBrush(Starlight.Fade(Look.Tint.Value, 0.34), Starlight.Clear(Look.Tint.Value), new Point(0, top), new Point(0, end)) { MappingMode = BrushMappingMode.Absolute }; b.Freeze(); d.DrawGeometry(b, null, Under(from, bend, to, end)); }
            StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext c = g.Open()) { c.BeginFigure(from, false, false); c.QuadraticBezierTo(bend, to, true, false); } g.Freeze(); d.DrawGeometry(null, new Pen(Look.Halo, 5), g); d.DrawGeometry(null, new Pen(Look.Curve, 1.6), g);
        }
        static Geometry Under(Point from, Point bend, Point to, double y) { StreamGeometry g = new StreamGeometry(); using (StreamGeometryContext c = g.Open()) { c.BeginFigure(from, true, true); c.QuadraticBezierTo(bend, to, false, false); c.LineTo(new Point(to.X, y), false, false); c.LineTo(new Point(from.X, y), false, false); } g.Freeze(); return g; }        // the space between the curve and a straight line at y
    }

    // The star before a heading, or the line after it.
    public class Constellation : Chart
    {
        public bool Mark;
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (Look == null || !Look.On) return; if (Mark) { d.DrawGeometry(Look.Spark, null, Starlight.Star(w / 2, h / 2, Math.Min(w, h) / 2)); return; }
            if (w < 14) return; double y = Math.Floor(h / 2); Starlight.Sharp(this, d, Look.Line, new Rect(0, y, w - 3, 1)); d.DrawEllipse(Look.Knot, null, new Point(w - 1.5, y + 0.5), 1.5, 1.5);
        }
    }

    // A bar that shows a share of something: a comet with a glowing tip, or a plain bar in Light and Dark.
    public class CometBar : Chart
    {
        public double Round; public bool Worn; double share = double.NaN;        // Worn: in the color for warnings
        public double Share { get { return share; } set { double v = double.IsNaN(value) ? value : Math.Max(0, Math.Min(1, value)); if (v.Equals(share)) return; bool same = !double.IsNaN(v) && !double.IsNaN(share) && Math.Round(v * ActualWidth) == Math.Round(share * ActualWidth) && ActualWidth > 0; share = v; if (!same) InvalidateVisual(); } }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 6) return; Brush color = Ink(Worn ? "Note" : "BarFill");
            if (Look == null || !Look.On)
            {
                double full = double.IsNaN(share) ? 0 : Math.Round(share * w); if (Round > 0) { d.DrawRoundedRectangle(Ink("Edge"), null, new Rect(0, 0, w, h), Round, Round); full = Math.Max(0.004 * w, full); d.DrawRoundedRectangle(color, null, new Rect(0, 0, full, h), Round, Round); return; }
                double one = VisualTreeHelper.GetDpi(this).DpiScaleX; full = Math.Round(full * one) / one; d.DrawRectangle(Ink("Edge"), null, new Rect(0, 0, w, h)); if (full > 0) d.DrawRectangle(color, null, new Rect(0, 0, full, h)); return;
            }
            double y = Math.Floor((h - 2) / 2); Starlight.Sharp(this, d, Ink("Edge"), new Rect(0, y, w, 2)); if (double.IsNaN(share)) return; double x = Math.Max(2.5, Math.Min(w - 2.5, Math.Round(share * w)));
            SolidColorBrush note = Worn ? color as SolidColorBrush : null; Starlight.Sharp(this, d, note != null ? Starlight.Trail(note.Color, note.Color) : Look.Comet, new Rect(0, y, x, 2)); Look.DrawTip(d, new Point(x, y + 1), 2.5, note != null ? Starlight.Halo0(note.Color) : null);
        }
    }
}
