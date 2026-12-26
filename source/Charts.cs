// Starlit Observatory - the two charts.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Observatory
{
    public abstract class Chart : FrameworkElement
    {
        public static readonly DependencyProperty LookProperty = DependencyProperty.Register("Look", typeof(Starlight), typeof(Chart), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        protected Starlight Look { get { return (Starlight)GetValue(LookProperty); } }
        protected Chart() { SetResourceReference(LookProperty, "Look"); }        // so everything is drawn again when the theme changes
        protected Brush Ink(string key) { return TryFindResource(key) as Brush ?? Brushes.Gray; }
        protected FormattedText Words(string s, double size, string color)
        {
            FontFamily f = TryFindResource("UiFont") as FontFamily ?? new FontFamily("Segoe UI");
            return new FormattedText(s, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(f, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, Ink(color));
        }
        protected void Grid(DrawingContext d, double w, double h) { Pen p = new Pen(Ink("Edge"), 1); for (int i = 1; i <= 3; i++) { double y = Math.Round(h * i / 4) + 0.5; d.DrawLine(p, new Point(0, y), new Point(w, y)); } }
    }

    public class LineGraph : Chart
    {
        public IList<double> Values = new List<double>(); public int Slots = 1800; public double Top = 100;
        // A comet: faint where the graph begins and clear by the time it reaches now. In fixed places, because a brush that fits itself to a level line would not show at all.
        Brush FadeIn(string key, double from, double to)
        {
            SolidColorBrush ink = Ink(key) as SolidColorBrush; if (ink == null || to - from < 1) return Ink(key); Color c = ink.Color; LinearGradientBrush b = new LinearGradientBrush(new GradientStopCollection { new GradientStop(Starlight.Fade(c, 0.12), 0), new GradientStop(Starlight.Fade(c, 0.75), 0.5), new GradientStop(c, 1) }, new Point(from, 0), new Point(to, 0)) { MappingMode = BrushMappingMode.Absolute }; b.Freeze(); return b;
        }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight; if (w < 10 || h < 10) return; Grid(d, w, h); int n = Values.Count, columns = Math.Max(2, (int)(w / 2)); double[] peak = new double[columns]; for (int i = 0; i < columns; i++) peak[i] = double.NaN;
            for (int i = 0; i < n; i++) { double v = Values[i]; if (double.IsNaN(v)) continue; int c = (int)((double)(Slots - n + i) / Math.Max(1, Slots - 1) * (columns - 1)); if (c < 0 || c >= columns) continue; if (double.IsNaN(peak[c]) || v > peak[c]) peak[c] = v; }
            StreamGeometry line = new StreamGeometry(), area = new StreamGeometry(); int first = -1, last = -1;
            using (StreamGeometryContext l = line.Open()) using (StreamGeometryContext a = area.Open())
            {
                for (int c = 0; c < columns; c++)
                {
                    if (double.IsNaN(peak[c])) continue; Point p = new Point(c * w / (columns - 1), h - Math.Max(0, Math.Min(1, peak[c] / Top)) * (h - 2) - 1);
                    if (first < 0) { first = c; l.BeginFigure(p, false, false); a.BeginFigure(new Point(p.X, h), true, true); a.LineTo(p, false, false); } else { l.LineTo(p, true, true); a.LineTo(p, false, false); } last = c;
                }
                if (first >= 0) a.LineTo(new Point(last * w / (columns - 1), h), false, false);
            }
            if (first < 0) return; double left = first * w / (columns - 1), right = last * w / (columns - 1); bool night = Look != null && Look.On;
            d.DrawGeometry(night ? FadeIn("PlotFill", left, right) : Ink("PlotFill"), null, area); Pen pen = new Pen(night ? FadeIn("Plot", left, right) : Ink("Plot"), 2) { LineJoin = PenLineJoin.Round }; d.DrawGeometry(null, pen, line);
            if (night && last >= columns - 3) Look.DrawTip(d, new Point(right, h - Math.Max(0, Math.Min(1, peak[last] / Top)) * (h - 2) - 1), 3, null);
        }
    }

    // Stargazer's small network graph: the last four minutes, two lines, scaled to the busiest moment in view.
    public class TwoLines : Chart
    {
        public const int Slots = 122; readonly List<double> one = new List<double>(), two = new List<double>();
        public bool Still; public void Add(double a, double b) { one.Add(a); two.Add(b); if (one.Count > Slots) { one.RemoveAt(0); two.RemoveAt(0); } if (!Still) InvalidateVisual(); }        // Still: nobody can see it now
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight, top = 20000; if (w < 10 || h < 10) return; foreach (double v in one) if (v > top) top = v; foreach (double v in two) if (v > top) top = v;
            d.DrawRectangle(Ink("Edge"), null, new Rect(0, h - 1, w, 1)); Draw(d, two, "NetUp", w, h, top); Draw(d, one, "NetDown", w, h, top);
        }
        void Draw(DrawingContext d, List<double> v, string color, double w, double h, double top)
        {
            StreamGeometry g = new StreamGeometry(); bool pen = false; using (StreamGeometryContext c = g.Open()) for (int i = 0; i < v.Count; i++) { if (double.IsNaN(v[i])) { pen = false; continue; } Point p = new Point((double)(Slots - v.Count + i) / (Slots - 1) * w, h - 1 - Math.Max(0, v[i]) / top * (h - 3)); if (pen) c.LineTo(p, true, true); else c.BeginFigure(p, false, false); pen = true; }
            g.Freeze(); d.DrawGeometry(null, new Pen(Ink(color), 1.5) { LineJoin = PenLineJoin.Round }, g);
        }
    }

    public class DayBar { public DateTime Day; public double Value; public bool Missing, Odd; public string Tip; }

    public class DayChart : Chart
    {
        public List<DayBar> Bars = new List<DayBar>(); public DateTime? Selected; public event Action<DateTime> Picked; int hover = -1; bool keys; readonly ToolTip tip = new ToolTip(); const double Foot = 22;
        public DayChart() { Focusable = true; FocusVisualStyle = null; ToolTip = tip; tip.Visibility = Visibility.Collapsed; ToolTipService.SetInitialShowDelay(this, 0); ToolTipService.SetShowDuration(this, 60000); Cursor = Cursors.Hand; }
        public double Top() { double m = 1; foreach (DayBar b in Bars) m = Math.Max(m, b.Value); return m; }
        int At(Point p) { if (Bars.Count == 0 || ActualWidth < 1) return -1; int i = (int)(p.X / (ActualWidth / Bars.Count)); return i < 0 || i >= Bars.Count ? -1 : i; }
        protected override void OnMouseMove(MouseEventArgs e) { int i = At(e.GetPosition(this)); if (i != hover) { hover = i; tip.Content = i < 0 ? null : Bars[i].Tip; tip.Visibility = i < 0 ? Visibility.Collapsed : Visibility.Visible; tip.IsOpen = false; if (i >= 0) tip.IsOpen = true; InvalidateVisual(); } base.OnMouseMove(e); }
        protected override void OnMouseLeave(MouseEventArgs e) { hover = -1; tip.IsOpen = false; tip.Visibility = Visibility.Collapsed; InvalidateVisual(); base.OnMouseLeave(e); }
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) { keys = false; Focus(); int i = At(e.GetPosition(this)); if (i >= 0 && !Bars[i].Missing && Picked != null) Picked(Bars[i].Day); e.Handled = true; }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            int step = e.Key == Key.Left ? -1 : e.Key == Key.Right ? 1 : 0; if (step == 0 || Bars.Count == 0) { base.OnKeyDown(e); return; } e.Handled = true; keys = true;
            int i = Selected == null ? Bars.Count - 1 : Bars.FindIndex(delegate(DayBar b) { return b.Day == Selected; }); if (Selected == null && step > 0) return; for (i += Selected == null ? 0 : step; i >= 0 && i < Bars.Count; i += step) if (!Bars[i].Missing) { if (Picked != null) Picked(Bars[i].Day); return; }
        }
        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e) { keys = Mouse.LeftButton != MouseButtonState.Pressed; InvalidateVisual(); base.OnGotKeyboardFocus(e); }
        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e) { InvalidateVisual(); base.OnLostKeyboardFocus(e); }
        protected override void OnRender(DrawingContext d)
        {
            double w = ActualWidth, h = ActualHeight - Foot; if (w < 20 || h < 20) return; d.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, ActualHeight)); Grid(d, w, h); d.DrawLine(new Pen(Ink("TextDim"), 1), new Point(0, Math.Round(h) + 0.5), new Point(w, Math.Round(h) + 0.5)); if (Bars.Count == 0) return;
            bool night = Look != null && Look.On; double slot = w / Bars.Count, top = Top(), next = 0, room = night && Bars.Exists(delegate(DayBar b) { return b.Odd && !b.Missing; }) ? 16 : 4;        // room above the bars, for the stars
            for (int i = 0; i < Bars.Count; i++)
            {
                DayBar b = Bars[i]; double x = i * slot, gap = Math.Min(3, slot * 0.2); bool on = Selected == b.Day;
                if (i == hover && !b.Missing) d.DrawRectangle(Ink("Hover"), null, new Rect(x, 0, slot, h));
                if (b.Missing) d.DrawRectangle(Ink("Edge"), null, new Rect(x + gap / 2, h - 3, Math.Max(1, slot - gap), 3));
                else if (b.Value > 0) { double t = Math.Max(2, b.Value / top * (h - room)); if (night && b.Odd) d.DrawGeometry(Look.Tip, null, Starlight.Star(x + slot / 2, h - t - 7, Math.Min(5, slot / 2))); d.DrawRoundedRectangle(Ink(on ? "Plot" : b.Odd ? "Note" : "Older"), null, new Rect(x + gap / 2, h - t, Math.Max(1, slot - gap), t), 2, 2); }
                if (on) d.DrawRectangle(Ink("Plot"), null, new Rect(x + gap / 2, h + 1, Math.Max(1, slot - gap), 3));
                bool last = i == Bars.Count - 1; if (last || i % 7 == 0) { FormattedText f = Words(last ? "Today" : b.Day.ToString("MMM d", CultureInfo.CurrentUICulture), 12, on ? "Text" : "TextDim"); double tx = last ? w - f.Width : Math.Max(0, x); if (last && tx < next) continue; if (!last && (tx < next || tx + f.Width > w - 50)) continue; d.DrawText(f, new Point(tx, h + 6)); next = tx + f.Width + 12; }
            }
            if (IsKeyboardFocused && keys) d.DrawRoundedRectangle(null, new Pen(Ink("Focus"), 1), new Rect(0.5, 0.5, w - 1, ActualHeight - 1), 3, 3);
        }
    }
}
