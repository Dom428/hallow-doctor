// Hallow Doctor 1.5 - Reliability Monitor history: Windows' own stability index (Win32_ReliabilityStabilityMetrics, 1-10, read only,
// no admin) over time as a small chart next to the crash timeline, with the blue screens and hard shutdowns marked on the same time
// axis. Windows' Reliability Analysis task writes the values (about once an hour while it runs); when it has none, the page says so.
// StabilityHistory / StabilityChart are pure (made-up points in the tests); StabilityChartView only draws what StabilityChart laid out.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace HallowDoctor
{
    public class StabilityPoint
    {
        public DateTime Time; public double Value;
        public StabilityPoint() { }
        public StabilityPoint(DateTime t, double v) { Time = t; Value = v; }
    }

    // a crash on the chart's time axis
    public class ChartMark { public DateTime Time; public bool BlueScreen; }

    public class ChartXY { public double X, Y; public ChartXY(double x, double y) { X = x; Y = y; } }
    public class ChartTick { public double Pos; public string Text; public ChartTick(double p, string t) { Pos = p; Text = t; } }
    public class ChartMarkPos { public double X; public bool BlueScreen, Shutdown; public int Count = 1; }   // Shutdown: a hard shutdown is (also) in this mark

    public class ChartLayout
    {
        public double Width, Height, Left, Top, Right, Bottom;   // the plot area inside Width x Height
        public List<List<ChartXY>> Segments = new List<List<ChartXY>>();   // the line, broken where Windows recorded nothing for days
        public List<ChartMarkPos> Marks = new List<ChartMarkPos>();
        public List<ChartTick> XTicks = new List<ChartTick>(), YTicks = new List<ChartTick>();
        public List<ChartMarkPos> Changes = new List<ChartMarkPos>();   // 1.6: the changes you logged (Count = how many share one mark)
        public int Points { get { return Segments.Sum(s => s.Count); } }
    }

    public static class StabilityHistory
    {
        // the rows Win32_ReliabilityStabilityMetrics returned -> time-ordered points (bad values and repeats dropped)
        public static List<StabilityPoint> Parse(IEnumerable<KeyValuePair<DateTime?, string>> rows)
        {
            var list = new List<StabilityPoint>();
            if (rows == null) return list;
            foreach (var r in rows)
            {
                double v;
                if (!r.Key.HasValue || r.Value == null || !double.TryParse(r.Value.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) continue;
                if (double.IsNaN(v) || double.IsInfinity(v) || v < 0 || v > 10.0001) continue;
                list.Add(new StabilityPoint(r.Key.Value, Math.Min(10, v)));
            }
            return list.GroupBy(p => p.Time).Select(g => g.Last()).OrderBy(p => p.Time).ToList();
        }

        // one point per day: the day's lowest value (so the day of a crash shows its dip), at noon of that day
        public static List<StabilityPoint> Daily(List<StabilityPoint> points, DateTime from, DateTime to)
        {
            if (points == null) return new List<StabilityPoint>();
            return points.Where(p => p.Time >= from && p.Time <= to).GroupBy(p => p.Time.Date).OrderBy(g => g.Key)
                .Select(g => new StabilityPoint(g.Key.AddHours(12), g.Min(p => p.Value))).ToList();
        }

        public static List<ChartMark> Marks(IEnumerable<Incident> incidents)
        {
            if (incidents == null) return new List<ChartMark>();
            return incidents.Where(i => i != null).Select(i => new ChartMark { Time = i.Time, BlueScreen = i.BlueScreen }).OrderBy(m => m.Time).ToList();
        }

        // the words under the chart (and in the report). read = the query worked; points = everything it returned
        public static string Words(bool read, List<StabilityPoint> points, List<ChartMark> marks, DateTime from, DateTime to)
        {
            if (!read) return "Couldn't read Reliability Monitor's data on this PC.";
            if (points == null || points.Count == 0)
                return "No stability history: Windows' Reliability Analysis task has no data on this PC, so Reliability Monitor would be empty too. Windows collects it by itself - nothing to switch on in Hallow Doctor.";
            var inRange = points.Where(p => p.Time >= from && p.Time <= to).ToList();
            if (inRange.Count == 0) return "No stability data in this period - Windows' newest value is from " + Fmt.Date(points.Last().Time) + ".";
            var now = inRange.Last(); var low = inRange.OrderBy(p => p.Value).ThenBy(p => p.Time).First();
            var s = "Now " + V(now.Value) + " / 10";
            if (low.Value < now.Value - 0.05) s += ", lowest " + V(low.Value) + " on " + Fmt.Date(low.Time);
            else if (inRange.Any(p => p.Value > now.Value + 0.05)) s += " - the lowest in this period";
            s += ".";
            var bs = (marks ?? new List<ChartMark>()).Where(m => m.Time >= from && m.Time <= to).ToList();
            int dropped = bs.Count(m => DroppedAfter(inRange, m.Time));
            if (bs.Count > 0) s += " " + (dropped == bs.Count ? (bs.Count == 1 ? "It dropped after the crash." : "It dropped after each of the " + bs.Count + " crashes.") : dropped > 0 ? "It dropped after " + dropped + " of the " + bs.Count + " crashes." : "It didn't move much around the crashes.");
            var first = inRange.First();
            if (first.Time > from.AddDays(3)) s += " Windows' data starts on " + Fmt.Date(first.Time) + ".";
            return s;
        }
        public static string V(double v) { return v.ToString("0.0", CultureInfo.InvariantCulture); }

        // did the index go down within a day after `t` (compared with the last value before it)?
        public static bool DroppedAfter(List<StabilityPoint> points, DateTime t)
        {
            var before = points.LastOrDefault(p => p.Time <= t); if (before == null) return false;
            var after = points.Where(p => p.Time > t && p.Time <= t.AddDays(1)).ToList();
            return after.Count > 0 && after.Min(p => p.Value) < before.Value - 0.05;
        }
    }

    // where everything goes, in pixels (pure - the tests check it with made-up points)
    public static class StabilityChart
    {
        public const double LeftPad = 24, RightPad = 6, TopPad = 8, BottomPad = 18;
        public static ChartLayout Layout(List<StabilityPoint> daily, List<ChartMark> marks, DateTime from, DateTime to, double width, double height) { return Layout(daily, marks, null, from, to, width, height); }
        public static ChartLayout Layout(List<StabilityPoint> daily, List<ChartMark> marks, List<DateTime> changes, DateTime from, DateTime to, double width, double height)
        {
            var L = new ChartLayout { Width = width, Height = height, Left = LeftPad, Top = TopPad, Right = Math.Max(LeftPad + 1, width - RightPad), Bottom = Math.Max(TopPad + 1, height - BottomPad) };
            if (to <= from) to = from.AddDays(1);
            double span = (to - from).TotalSeconds;
            Func<DateTime, double> X = t => L.Left + (L.Right - L.Left) * Math.Max(0, Math.Min(1, (t - from).TotalSeconds / span));
            Func<double, double> Y = v => L.Bottom - (L.Bottom - L.Top) * (Math.Max(1, Math.Min(10, v)) - 1) / 9.0;   // the index runs 1 - 10
            foreach (var v in new[] { 10, 5, 1 }) L.YTicks.Add(new ChartTick(Y(v), v.ToString(CultureInfo.InvariantCulture)));
            // the line; a gap of more than 2 days without data breaks it
            List<ChartXY> seg = null; DateTime? last = null;
            foreach (var p in (daily ?? new List<StabilityPoint>()).Where(p => p.Time >= from.Date && p.Time <= to.Date.AddDays(1)).OrderBy(p => p.Time))
            {
                if (seg == null || (last.HasValue && (p.Time - last.Value).TotalDays > 2.5)) { seg = new List<ChartXY>(); L.Segments.Add(seg); }
                seg.Add(new ChartXY(X(p.Time), Y(p.Value))); last = p.Time;
            }
            // crashes: one mark per crash; marks closer than 3 px share one (with a count) - a blue screen wins over a hard shutdown
            foreach (var m in (marks ?? new List<ChartMark>()).Where(m => m.Time >= from && m.Time <= to).OrderBy(m => m.Time))
            {
                var x = X(m.Time); var near = L.Marks.LastOrDefault(k => Math.Abs(k.X - x) < 3);
                if (near != null) { near.Count++; near.BlueScreen |= m.BlueScreen; near.Shutdown |= !m.BlueScreen; continue; }
                L.Marks.Add(new ChartMarkPos { X = x, BlueScreen = m.BlueScreen, Shutdown = !m.BlueScreen });
            }
            // 1.6: the changes you logged, on the same axis; closer than 9 px (their diamonds would overlap) = one mark
            foreach (var t in (changes ?? new List<DateTime>()).Where(c => c >= from && c <= to).OrderBy(c => c))
            {
                var x = X(t); var near = L.Changes.LastOrDefault(k => Math.Abs(k.X - x) < 9);
                if (near != null) near.Count++; else L.Changes.Add(new ChartMarkPos { X = x });
            }
            // dates along the bottom: about one per 110 px, on whole days, the first and last inside the plot
            int n = Math.Max(2, Math.Min(8, (int)((L.Right - L.Left) / 110) + 1));
            for (int i = 0; i < n; i++)
            {
                var t = from.AddSeconds(span * i / (n - 1)).Date; if (t < from.Date) t = from.Date;
                var text = t.ToString(span > 300 * 86400.0 ? "MMM yyyy" : "d MMM", CultureInfo.InvariantCulture);
                if (L.XTicks.Any(k => k.Text == text)) continue;
                L.XTicks.Add(new ChartTick(X(t < from ? from : t), text));
            }
            return L;
        }
    }

    // the chart itself: draws a ChartLayout with the page's colours, at whatever width the card gives it
    public class StabilityChartView : FrameworkElement
    {
        readonly List<StabilityPoint> daily; readonly List<ChartMark> marks; readonly DateTime from, to;
        readonly List<DateTime> changes;
        readonly Brush line, grid, text, red, amber, fill, ink, back;
        public ChartLayout Last;   // the layout drawn most recently (tests / snaps)
        public StabilityChartView(List<StabilityPoint> daily, List<ChartMark> marks, DateTime from, DateTime to) : this(daily, marks, null, from, to) { }
        public StabilityChartView(List<StabilityPoint> daily, List<ChartMark> marks, List<DateTime> changes, DateTime from, DateTime to)
        {
            this.changes = changes; ink = Ui.Res("Text"); back = Ui.Res("Panel");
            this.daily = daily; this.marks = marks; this.from = from; this.to = to;
            Height = 120; HorizontalAlignment = HorizontalAlignment.Stretch; SnapsToDevicePixels = true;
            line = Accent.Brush; grid = Ui.Res("Line"); text = Ui.Res("Muted"); red = Pal.B("#E05A64"); amber = Pal.B("#E0A030");
            var a = Accent.Color; fill = new SolidColorBrush(Color.FromArgb(0x26, a.R, a.G, a.B));
        }
        protected override Size MeasureOverride(Size available) { return new Size(double.IsInfinity(available.Width) ? 400 : available.Width, Height); }
        protected override void OnRender(DrawingContext dc)
        {
            var w = ActualWidth; var h = ActualHeight; if (w < 40 || h < 40) return;
            var L = StabilityChart.Layout(daily, marks, changes, from, to, w, h); Last = L;
            double dip = 1; try { dip = VisualTreeHelper.GetDpi(this).PixelsPerDip; } catch { }
            var gp = new Pen(grid, 1); gp.Freeze();
            foreach (var t in L.YTicks)
            {
                dc.DrawLine(gp, new Point(L.Left, Math.Round(t.Pos) + 0.5), new Point(L.Right, Math.Round(t.Pos) + 0.5));
                var ft = Txt(t.Text, dip); dc.DrawText(ft, new Point(L.Left - 6 - ft.Width, t.Pos - ft.Height / 2));
            }
            for (int i = 0; i < L.XTicks.Count; i++)
            {
                var t = L.XTicks[i]; var ft = Txt(t.Text, dip);
                var x = t.Pos - ft.Width / 2; x = Math.Max(L.Left - 4, Math.Min(L.Right - ft.Width, x));
                dc.DrawText(ft, new Point(x, L.Bottom + 3));
            }
            // crash marks: a thin line from top to bottom and a dot at the top (red = blue screen, amber = hard shutdown)
            foreach (var m in L.Marks)
            {
                var b = m.BlueScreen ? red : amber; var p = new Pen(b, 1.2) { DashStyle = new DashStyle(new double[] { 2, 2 }, 0) }; p.Freeze();
                dc.DrawLine(p, new Point(m.X, L.Top + 4), new Point(m.X, L.Bottom));
                var r = m.Count > 1 ? 4.2 : 3.4;
                if (m.BlueScreen && m.Shutdown) { var ring = new Pen(amber, 1.6); ring.Freeze(); dc.DrawEllipse(red, ring, new Point(m.X, L.Top + 3), r + 0.8, r + 0.8); }   // both kinds in one mark: red with an amber ring
                else dc.DrawEllipse(b, null, new Point(m.X, L.Top + 3), r, r);
            }
            var lp = new Pen(line, 2) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round }; lp.Freeze();
            foreach (var seg in L.Segments)
            {
                if (seg.Count == 1) { dc.DrawEllipse(line, null, new Point(seg[0].X, seg[0].Y), 2.5, 2.5); continue; }
                var area = new StreamGeometry();
                using (var g = area.Open())
                {
                    g.BeginFigure(new Point(seg[0].X, L.Bottom), true, true);
                    foreach (var q in seg) g.LineTo(new Point(q.X, q.Y), false, false);
                    g.LineTo(new Point(seg[seg.Count - 1].X, L.Bottom), false, false);
                }
                area.Freeze(); dc.DrawGeometry(fill, null, area);
                var path = new StreamGeometry();
                using (var g = path.Open())
                {
                    g.BeginFigure(new Point(seg[0].X, seg[0].Y), false, false);
                    for (int i = 1; i < seg.Count; i++) g.LineTo(new Point(seg[i].X, seg[i].Y), true, true);
                }
                path.Freeze(); dc.DrawGeometry(null, lp, path);
            }
            // 1.6: your changes: a solid thin line and a diamond at the bottom, on top of the line so they stay readable
            foreach (var m in L.Changes)
            {
                var p = new Pen(ink, 1.2); p.Freeze(); dc.DrawLine(p, new Point(m.X, L.Top + 12), new Point(m.X, L.Bottom));
                dc.DrawGeometry(ink, new Pen(back, 1.5), Diamond(m.X, L.Bottom - 5, m.Count > 1 ? 6 : 5));
            }
        }
        public static Geometry Diamond(double x, double y, double r)
        {
            var d = new StreamGeometry(); using (var g = d.Open()) { g.BeginFigure(new Point(x, y - r), true, true); g.LineTo(new Point(x + r, y), true, false); g.LineTo(new Point(x, y + r), true, false); g.LineTo(new Point(x - r, y), true, false); }
            d.Freeze(); return d;
        }
        FormattedText Txt(string s, double dip) { return new FormattedText(s, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 10.5, text, dip); }
    }
}
