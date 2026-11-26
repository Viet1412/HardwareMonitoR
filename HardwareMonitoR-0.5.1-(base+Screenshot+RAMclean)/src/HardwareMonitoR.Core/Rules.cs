using System.Globalization;

namespace HardwareMonitoR.Core;

public static class HeightRules
{
    // The bottom row: time labels at the left, the five buttons at the right.
    public const int AxisHeight = 24;
    public const int HPad = 8;
    // The column right of the charts: the number (right-aligned in NumberPartWidth, or in the whole column when that is narrower), a gap, then the sensor name.
    public const double NumberPartWidth = 60;
    public const double NameGap = 6;
    public const double MaxNameWidth = 150;
    // The column right of the charts can be set by dragging the line between it and the charts (settings key "columnWidth").
    public const double MinColumnWidth = 40;
    public const double MaxColumnWidth = 400;
    // The charts keep at least this much width, so on a narrow widget the column cannot take the whole width.
    public const double MinChartWidth = 60;
    public const double MinWidth = 240;
    public const double MaxWidth = 3000;
    public const double DefaultWidth = 480;
    public const int HistoryCapacity = 3000;

    public static int WidgetHeight(IEnumerable<int> sectionHeights) => sectionHeights.Sum() + AxisHeight;

    // Width of the column right of the charts. widestName is the width in DIP of the longest sensor name at the name
    // font; the names get that much (plus 2) but never more than 150 DIP or 30 percent of the widget. No names: numbers only.
    public static double ColumnWidth(double widestName, double widgetWidth)
    {
        if (!(widestName > 0)) return NumberPartWidth;
        double cap = Math.Min(MaxNameWidth, 0.3 * ClampWidth(widgetWidth));
        double names = Math.Min(widestName + 2, cap);
        return NumberPartWidth + NameGap + names;
    }

    // The part of the column the number may use: NumberPartWidth, or all of a narrower column (the number then shrinks to fit).
    public static double NumberPart(double columnWidth) =>
        columnWidth > 0 ? Math.Min(NumberPartWidth, columnWidth) : 0;

    public static double ClampColumn(double c)
    {
        if (double.IsNaN(c)) return MinColumnWidth;
        return Math.Min(MaxColumnWidth, Math.Max(MinColumnWidth, c));
    }

    // A column width the user chose, held between MinColumnWidth and MaxColumnWidth and, so that the charts keep
    // MinChartWidth, to what the widget has room for (never below MinColumnWidth).
    public static double FitColumn(double column, double widgetWidth)
    {
        double room = ClampWidth(widgetWidth) - HPad - MinChartWidth;
        double max = Math.Min(MaxColumnWidth, Math.Max(MinColumnWidth, room));
        return Math.Min(max, ClampColumn(column));
    }

    // The column width in use: the one the user set (manual), or when there is none the automatic ColumnWidth.
    public static double ColumnWidthFor(double? manual, double widestName, double widgetWidth) =>
        manual.HasValue ? FitColumn(manual.Value, widgetWidth) : ColumnWidth(widestName, widgetWidth);

    // The line between charts and column was dragged by dx DIP (positive = to the right, which makes the column narrower).
    public static double ResizeColumn(double startColumn, double dx, double widgetWidth) =>
        FitColumn(startColumn - dx, widgetWidth);

    public static double ClampWidth(double w)
    {
        if (double.IsNaN(w)) return DefaultWidth;
        return Math.Min(MaxWidth, Math.Max(MinWidth, w));
    }

    // One reading per DIP of chart width (width minus the number column minus the side padding).
    public static int Slots(double width, double columnWidth)
    {
        double chart = width - columnWidth - HPad;
        if (double.IsNaN(chart)) return 1;
        return (int)Math.Floor(Math.Max(1, Math.Min(chart, 100000)));
    }

    // Only the left and right edges resize; the other edges return the start bounds.
    public static RectD ResizeWidth(RectD start, Edge edge, double dx)
    {
        if (edge == Edge.Right)
            return start with { Width = ClampWidth(start.Width + dx) };
        if (edge == Edge.Left)
        {
            double w = ClampWidth(start.Width - dx);
            return start with { Left = start.Right - w, Width = w };
        }
        return start;
    }

    // Keeps at least 100 DIP of the widget on the screen it overlaps most; the height never changes.
    public static RectD ClampToScreen(RectD b, IReadOnlyList<RectD> workAreas, RectD primary)
    {
        RectD area = primary;
        double best = 0;
        foreach (var a in workAreas)
        {
            double iw = Math.Min(b.Right, a.Right) - Math.Max(b.Left, a.Left);
            double ih = Math.Min(b.Bottom, a.Bottom) - Math.Max(b.Top, a.Top);
            if (iw > 0 && ih > 0 && iw * ih > best)
            {
                best = iw * ih;
                area = a;
            }
        }
        double minLeft = area.Left - (b.Width - 100);
        double maxLeft = area.Right - 100;
        double left = double.IsFinite(b.Left) ? Math.Max(minLeft, Math.Min(b.Left, maxLeft)) : area.Left;
        double top;
        if (b.Height >= area.Height) top = area.Top;
        else top = double.IsFinite(b.Top) ? Math.Max(area.Top, Math.Min(b.Top, area.Bottom - b.Height)) : area.Top;
        return new RectD(left, top, b.Width, b.Height);
    }
}

public static class ScaleRules
{
    // The smallest m x 10^k (m = 1, 2 or 5; k from -3 to 12) that is at least x. x <= 0 gives 1.
    public static double Nice(double x)
    {
        if (!(x > 0)) return 1;
        double last = 5 * Math.Pow(10, 12);
        for (int k = -3; k <= 12; k++)
        {
            double p = Math.Pow(10, k);
            foreach (int m in new[] { 1, 2, 5 })
            {
                double c = m * p;
                if (c >= x) return c;
            }
        }
        return last;
    }

    // 100 for percent or Celsius lines, 10000 for bytes-per-second lines, else 1; the largest floor wins.
    public static double Floor(IEnumerable<SensorKind> kinds)
    {
        double f = 1;
        foreach (var k in kinds)
        {
            double v = k switch
            {
                SensorKind.Percent or SensorKind.Celsius => 100,
                SensorKind.BytesPerSec => 10000,
                _ => 1,
            };
            if (v > f) f = v;
        }
        return f;
    }

    // A fixed scale is typed in the section's unit, but readings are in the sensor's own unit (Megabytes for memory).
    // GB means 1000 MB, the same as Format.Value. The unit only matters when a charted line is Megabytes.
    public static double FixedFactor(IEnumerable<SensorKind> kinds, string unit) =>
        unit == "GB" && kinds.Contains(SensorKind.Megabytes) ? 1000 : 1;

    public static double Max(double? fixedScale, IEnumerable<SensorKind> kinds, double largest, string unit = "auto")
    {
        if (fixedScale.HasValue) return fixedScale.Value * FixedFactor(kinds, unit);
        double big = double.IsFinite(largest) ? largest : 0;
        return Math.Max(Floor(kinds), Nice(1.1 * big));
    }

    public readonly record struct SeriesInfo(SensorKind Kind, bool NumberOnly, double Largest);

    // The scale of a section. Number-only lines have no line in the chart, so they take no part in it:
    // a ping beside download and upload cannot squash their lines.
    public static double SectionMax(double? fixedScale, IEnumerable<SeriesInfo> lines, string unit = "auto")
    {
        var charted = lines.Where(l => !l.NumberOnly).ToList();
        double largest = 0;
        foreach (var l in charted)
            if (double.IsFinite(l.Largest) && l.Largest > largest) largest = l.Largest;
        return Max(fixedScale, charted.Select(l => l.Kind), largest, unit);
    }
}

public static class NumberLayout
{
    public record Row(int Index, double Top, double Height);
    public record Placed(int Index, double? Value, double Y);

    // Sections with 4 or fewer lines: equal rows, one per line, in line order.
    public static IReadOnlyList<Row> Fixed(int lines, double sectionHeight)
    {
        var rows = new List<Row>();
        if (lines <= 0) return rows;
        double h = sectionHeight / lines;
        for (int i = 0; i < lines; i++) rows.Add(new Row(i, i * h, h));
        return rows;
    }

    public static double FixedFont(double sectionHeight, int lines)
    {
        double row = sectionHeight / Math.Max(1, lines);
        return Math.Min(0.2 * sectionHeight, 0.8 * row);
    }

    public static double MovingFont(double sectionHeight) => Math.Max(9, 0.14 * sectionHeight);

    // The sensor name beside a number is a little smaller than the number.
    public static double NameFont(double numberFont) => Math.Max(8, 0.75 * numberFont);

    // Sections with more than 4 lines: each number at the height of its newest point, drawn from the
    // lowest value to the highest (so the highest is in front); no value goes first, at the bottom.
    public static IReadOnlyList<Placed> Moving(IReadOnlyList<double?> values, double max, double sectionHeight, double font)
    {
        double lo = font / 2, hi = sectionHeight - font / 2;
        var list = new List<Placed>();
        for (int i = 0; i < values.Count; i++)
        {
            double? v = values[i];
            double y;
            if (v == null || !double.IsFinite(v.Value)) { v = null; y = hi; }
            else
            {
                double ratio = max > 0 ? Math.Min(1, Math.Max(0, v.Value / max)) : 0;
                y = Math.Max(lo, Math.Min(hi, sectionHeight * (1 - ratio)));
            }
            list.Add(new Placed(i, v, y));
        }
        return list
            .OrderBy(p => p.Value.HasValue ? 1 : 0)
            .ThenBy(p => p.Value ?? 0)
            .ThenBy(p => p.Index)
            .ToList();
    }
}

public static class NumberMix
{
    // Sections with more than 4 lines when some are number-only (no point on the chart to ride): the number-only
    // ones are stacked from the top in fixed rows, the others ride at the height of their newest point as in
    // NumberLayout.Moving. Index in the result is the index in values.
    public static IReadOnlyList<NumberLayout.Placed> Place(IReadOnlyList<double?> values, IReadOnlyList<bool> numberOnly,
        double max, double sectionHeight, double font)
    {
        var result = new List<NumberLayout.Placed>();
        var pinned = new List<int>();
        var riding = new List<int>();
        for (int i = 0; i < values.Count; i++)
        {
            if (i < numberOnly.Count && numberOnly[i]) pinned.Add(i); else riding.Add(i);
        }
        if (pinned.Count > 0)
        {
            double row = Math.Min(font * 1.25, sectionHeight / pinned.Count);
            for (int k = 0; k < pinned.Count; k++)
            {
                double? v = values[pinned[k]];
                result.Add(new NumberLayout.Placed(pinned[k], v.HasValue && double.IsFinite(v.Value) ? v : null, row * (k + 0.5)));
            }
        }
        var rideValues = riding.Select(i => values[i]).ToList();
        foreach (var p in NumberLayout.Moving(rideValues, max, sectionHeight, font))
            result.Add(new NumberLayout.Placed(riding[p.Index], p.Value, p.Y));
        return result;
    }
}

public static class TimeAxis
{
    private static readonly int[] Steps = { 1, 2, 5, 10, 15, 30, 60 };

    // Smallest label step (minutes) that keeps labels at least 40 DIP apart.
    public static int Step(int pollMs)
    {
        if (pollMs <= 0) pollMs = 500;
        double perMinute = 60000.0 / pollMs;
        foreach (int s in Steps)
            if (s * perMinute >= 40) return s;
        return 60;
    }

    public static IReadOnlyList<(int Index, string Text)> Labels(IReadOnlyList<DateTime> times, int pollMs)
    {
        int step = Step(pollMs);
        var result = new List<(int Index, string Text)>();
        for (int i = 1; i < times.Count; i++)
        {
            if (times[i].Ticks / TimeSpan.TicksPerMinute == times[i - 1].Ticks / TimeSpan.TicksPerMinute) continue;
            int minute = times[i].Minute;
            bool hit = step == 60 ? minute == 0 : minute % step == 0;
            if (hit) result.Add((i, times[i].ToString("HH:mm", CultureInfo.InvariantCulture)));
        }
        return result;
    }
}
