using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class RulesTests
{
    [Test]
    public void R004_Heights()
    {
        // the bottom row (time labels and the five buttons) is 24 DIP
        Assert.Equal(424, HeightRules.WidgetHeight(new[] { 80, 80, 80, 80, 80 }));
        Assert.Equal(1624, HeightRules.WidgetHeight(Enumerable.Repeat(160, 10)));
        Assert.Equal(64, HeightRules.WidgetHeight(new[] { 40 }));
        // sections can have different heights
        Assert.Equal(80 + 40 + 200 + 24, HeightRules.WidgetHeight(new[] { 80, 40, 200 }));
        Assert.Equal(40, LayoutRules.MinHeight);
        Assert.Equal(80, LayoutRules.DefaultHeight);
        Assert.Equal(80, new SectionConfig().Height);
        Assert.Equal(40, LayoutRules.ClampHeight(5));
        Assert.Equal(40, LayoutRules.ClampHeight(-100));
        Assert.Equal(123, LayoutRules.ClampHeight(123));
        Assert.Equal(400, LayoutRules.ClampHeight(100000));
    }

    [Test]
    public void R023_ColumnWidth()
    {
        // no names: the number part only
        Assert.Near(60, HeightRules.ColumnWidth(0, 480));
        Assert.Near(60, HeightRules.ColumnWidth(double.NaN, 480));
        // a short name is measured plus 2, after a 6 DIP gap
        Assert.Near(60 + 6 + 52, HeightRules.ColumnWidth(50, 480));
        // a long name is held to 150 DIP, or to 30 percent of a narrow widget
        Assert.Near(60 + 6 + 144, HeightRules.ColumnWidth(400, 480));
        Assert.Near(60 + 6 + 150, HeightRules.ColumnWidth(400, 1000));
        Assert.Near(60 + 6 + 72, HeightRules.ColumnWidth(400, 240));
        // the chart keeps room even in the narrowest widget with the longest name
        Assert.True(HeightRules.Slots(240, HeightRules.ColumnWidth(400, 240)) >= 90);
    }

    [Test]
    public void R005_Slots()
    {
        Assert.Equal(392, HeightRules.Slots(480, 80));
        Assert.Equal(172, HeightRules.Slots(240.9, 60));
        Assert.Equal(1, HeightRules.Slots(50, 160));
        Assert.Equal(1, HeightRules.Slots(double.NaN, 60));
        Assert.Near(240, HeightRules.ClampWidth(100));
        Assert.Near(3000, HeightRules.ClampWidth(5000));
        Assert.Near(480, HeightRules.ClampWidth(double.NaN));
    }

    [Test]
    public void R005_ResizeAndClamp()
    {
        var start = new RectD(100, 10, 480, 424);
        Assert.Near(530, HeightRules.ResizeWidth(start, Edge.Right, 50).Width);
        var l = HeightRules.ResizeWidth(start, Edge.Left, -100);
        Assert.Near(0, l.Left);
        Assert.Near(580, l.Width);
        var l2 = HeightRules.ResizeWidth(start, Edge.Left, 1000);
        Assert.Near(240, l2.Width);
        Assert.Near(340, l2.Left);
        Assert.Equal(start, HeightRules.ResizeWidth(start, Edge.Top, 40));
        Assert.Equal(start, HeightRules.ResizeWidth(start, Edge.BottomRight, 40));

        var area = new RectD(0, 0, 1920, 1040);
        var areas = new List<RectD> { area };
        // CD-002: the plan lists (1800,...) -> 1820, but its own rule allows Left up to area.Right-100 = 1820, so 1800 stays.
        // The input is 1900 here so the right-hand clamp is exercised; 1800 is checked as "unchanged".
        Assert.Near(1820, HeightRules.ClampToScreen(new RectD(1900, 10, 480, 424), areas, area).Left);
        Assert.Near(1800, HeightRules.ClampToScreen(new RectD(1800, 10, 480, 424), areas, area).Left);
        Assert.Near(-380, HeightRules.ClampToScreen(new RectD(-1000, 10, 480, 424), areas, area).Left);
        var low = HeightRules.ClampToScreen(new RectD(100, 900, 480, 424), areas, area);
        Assert.Near(616, low.Top);
        Assert.Near(424, low.Height);
    }

    [Test]
    public void R007_Step()
    {
        Assert.Equal(1, TimeAxis.Step(300));
        Assert.Equal(1, TimeAxis.Step(500));
        Assert.Equal(2, TimeAxis.Step(2000));
        Assert.Equal(2, TimeAxis.Step(3000));
        Assert.Equal(5, TimeAxis.Step(4000));
    }

    private static DateTime T(int h, int m, int s, int ms = 0) => new(2026, 1, 2, h, m, s, ms);

    [Test]
    public void R007_Labels()
    {
        var a = TimeAxis.Labels(new[] { T(10, 0, 59), T(10, 0, 59, 500), T(10, 1, 0) }, 500);
        Assert.Equal(1, a.Count);
        Assert.Equal(2, a[0].Index);
        Assert.Equal("10:01", a[0].Text);
        var b = TimeAxis.Labels(new[] { T(10, 4, 56), T(10, 5, 0) }, 4000);
        Assert.Equal(1, b.Count);
        Assert.Equal(1, b[0].Index);
        Assert.Equal("10:05", b[0].Text);
        Assert.Equal(0, TimeAxis.Labels(new[] { T(10, 0, 58), T(10, 1, 2) }, 4000).Count);
        var c = TimeAxis.Labels(new[] { T(23, 59, 59), new DateTime(2026, 1, 3, 0, 0, 1) }, 4000);
        Assert.Equal(1, c.Count);
        Assert.Equal("00:00", c[0].Text);
    }

    [Test]
    public void R009_FixedRows()
    {
        var rows = NumberLayout.Fixed(4, 80);
        Assert.Equal(4, rows.Count);
        for (int i = 0; i < 4; i++)
        {
            Assert.Equal(i, rows[i].Index);
            Assert.Near(i * 20, rows[i].Top);
            Assert.Near(20, rows[i].Height);
        }
        Assert.Near(16, NumberLayout.FixedFont(80, 4));
        Assert.Near(32, NumberLayout.FixedFont(160, 4));
        Assert.Near(12, NumberLayout.FixedFont(60, 4));
        Assert.Near(11.2, NumberLayout.MovingFont(80), 1e-9);
        Assert.Near(9, NumberLayout.MovingFont(60));
        Assert.Near(12, NumberLayout.NameFont(16));
        Assert.Near(8, NumberLayout.NameFont(9));
    }

    [Test]
    public void R024_NumberOnlyPlacement()
    {
        // two number-only lines are stacked from the top in rows of 1.25 x font; the other numbers ride as before
        var values = new double?[] { 50, 24, null, 100, 7 };
        var flags = new[] { false, true, false, false, true };
        var p = NumberMix.Place(values, flags, 100, 80, 12);
        Assert.Equal(5, p.Count);
        var top = p.Where(x => x.Index == 1 || x.Index == 4).OrderBy(x => x.Index).ToList();
        Assert.Near(7.5, top[0].Y);
        Assert.Near(22.5, top[1].Y);
        var riding = p.Where(x => flags[x.Index] == false).ToList();
        Assert.SeqEqual(new[] { 2, 0, 3 }, riding.Select(x => x.Index));
        // with no number-only line the result is exactly NumberLayout.Moving
        var plain = NumberMix.Place(new double?[] { 50, null, 100 }, new[] { false, false, false }, 100, 80, 12);
        Assert.SeqEqual(new[] { 1, 0, 2 }, plain.Select(x => x.Index));
        Assert.SeqEqual(new[] { 74.0, 40.0, 6.0 }, plain.Select(x => x.Y));
        // many number-only lines in a short section share the height
        var many = NumberMix.Place(new double?[] { 1, 2, 3, 4, 5, 6 }, new[] { true, true, true, true, true, true }, 100, 40, 12);
        Assert.Near(40.0 / 6 / 2, many.OrderBy(x => x.Index).First().Y);
        Assert.True(many.All(x => x.Y < 40));
    }

    [Test]
    public void R010_Moving()
    {
        var p = NumberLayout.Moving(new double?[] { 50, null, 100 }, 100, 80, 12);
        Assert.SeqEqual(new[] { 1, 0, 2 }, p.Select(x => x.Index));
        Assert.SeqEqual(new[] { 74.0, 40.0, 6.0 }, p.Select(x => x.Y));
        Assert.Equal(null, p[0].Value);
        var q = NumberLayout.Moving(new double?[] { 30, 30 }, 100, 80, 12);
        Assert.SeqEqual(new[] { 0, 1 }, q.Select(x => x.Index));
    }

    [Test]
    public void R011_Scale()
    {
        Assert.Near(100, ScaleRules.Max(null, new[] { SensorKind.Percent }, 80));
        Assert.Near(10000, ScaleRules.Max(null, new[] { SensorKind.Megabytes }, 8786));
        Assert.Near(50, ScaleRules.Max(50, new[] { SensorKind.Percent }, 80));
        Assert.Near(10000, ScaleRules.Max(null, new[] { SensorKind.BytesPerSec, SensorKind.Percent }, 5));
        Assert.Near(2, ScaleRules.Max(null, new[] { SensorKind.Volts }, 1.05));
        Assert.Near(50, ScaleRules.Max(null, new[] { SensorKind.Milliseconds }, 24));
        Assert.Near(2000, ScaleRules.Max(null, new[] { SensorKind.Rpm }, 1200));
        Assert.Near(100, ScaleRules.Max(null, new[] { SensorKind.Percent }, 0));
        Assert.Near(1, ScaleRules.Max(null, new[] { SensorKind.Watts }, 0.4));
        Assert.Near(0.5, ScaleRules.Nice(0.4));
        Assert.Near(1, ScaleRules.Nice(-3));
    }

    [Test]
    public void R011b_FixedScaleFollowsUnit()
    {
        var mem = new[] { SensorKind.Megabytes };
        // memory readings are in MB: a fixed scale typed in MB is used as is
        Assert.Near(160, ScaleRules.Max(160, mem, 9274, "MB"));
        Assert.Near(160, ScaleRules.Max(160, mem, 9274, "auto"));
        Assert.Near(160, ScaleRules.Max(160, mem, 9274));
        // typed in GB it is 1000 times larger in MB (the old bug: it stayed 160 MB and was labelled 0.2 GB)
        Assert.Near(160000, ScaleRules.Max(160, mem, 9274, "GB"));
        Assert.Near(16000, ScaleRules.Max(16, mem, 9274, "GB"));
        // the unit does not touch other kinds, and does not touch an automatic scale
        Assert.Near(50, ScaleRules.Max(50, new[] { SensorKind.Percent }, 80, "GB"));
        Assert.Near(10000, ScaleRules.Max(null, mem, 8786, "GB"));
        // the same through SectionMax; a number-only memory line is not charted, so it does not trigger the factor
        var memLine = new ScaleRules.SeriesInfo(SensorKind.Megabytes, false, 9274);
        var memNumber = new ScaleRules.SeriesInfo(SensorKind.Megabytes, true, 9274);
        var pct = new ScaleRules.SeriesInfo(SensorKind.Percent, false, 57);
        Assert.Near(160000, ScaleRules.SectionMax(160, new[] { memLine, pct }, "GB"));
        Assert.Near(160, ScaleRules.SectionMax(160, new[] { memNumber, pct }, "GB"));
        Assert.Near(160, ScaleRules.SectionMax(160, new[] { memLine }, "MB"));
        // what the label shows now matches what was typed
        Assert.Equal("160.0 GB", Format.Value(SensorKind.Megabytes, ScaleRules.Max(160, mem, 0, "GB"), "GB"));
        Assert.Equal("160 MB", Format.Value(SensorKind.Megabytes, ScaleRules.Max(160, mem, 0, "MB"), "MB"));
    }

    [Test]
    public void R026_ColumnWidthSetByDragging()
    {
        // no width set: the automatic width, as before
        Assert.Near(HeightRules.ColumnWidth(100, 600), HeightRules.ColumnWidthFor(null, 100, 600));
        Assert.Near(HeightRules.NumberPartWidth, HeightRules.ColumnWidthFor(null, 0, 600));
        // a width set by the user is used as it is between 40 and 400 and ignores the names
        Assert.Near(300, HeightRules.ColumnWidthFor(300, 20, 800));
        Assert.Near(300, HeightRules.ColumnWidthFor(300, 900, 800));
        Assert.Near(80, HeightRules.ColumnWidthFor(80, 0, 800));
        Assert.Near(400, HeightRules.ColumnWidthFor(400, 0, 800));
        // held between 40 and 400
        Assert.Near(40, HeightRules.ClampColumn(10));
        Assert.Near(40, HeightRules.ClampColumn(-5));
        Assert.Near(400, HeightRules.ClampColumn(999));
        Assert.Near(40, HeightRules.ClampColumn(double.NaN));
        Assert.Near(40, HeightRules.ColumnWidthFor(10, 0, 800));
        Assert.Near(40, HeightRules.ColumnWidthFor(40, 0, 800));
        Assert.Near(50, HeightRules.ColumnWidthFor(50, 0, 800));
        Assert.Near(400, HeightRules.ColumnWidthFor(999, 0, 3000));
        // a narrow widget keeps 60 DIP for the charts: the column cannot take it, but never goes under 40
        Assert.Near(HeightRules.MinWidth - HeightRules.HPad - HeightRules.MinChartWidth, HeightRules.ColumnWidthFor(400, 0, 240));
        Assert.True(HeightRules.Slots(240, HeightRules.ColumnWidthFor(400, 0, 240)) >= 60, "charts keep room");
        Assert.Near(50, HeightRules.ColumnWidthFor(50, 0, 240));
        Assert.Near(40, HeightRules.ColumnWidthFor(30, 0, 240));
        Assert.Near(HeightRules.MinWidth - HeightRules.HPad - HeightRules.MinChartWidth, HeightRules.ColumnWidthFor(400, 0, 100), 1e-9);
        // dragging the line to the right makes the column narrower, to the left wider
        Assert.Near(150, HeightRules.ResizeColumn(200, 50, 800));
        Assert.Near(260, HeightRules.ResizeColumn(200, -60, 800));
        Assert.Near(400, HeightRules.ResizeColumn(200, -500, 800));
        Assert.Near(40, HeightRules.ResizeColumn(200, 500, 800));
        Assert.Near(200, HeightRules.ResizeColumn(200, 0, 800));
    }

    [Test]
    public void R025_NumberOnlyKeepsOutOfScale()
    {
        // download and upload charted, ping a number only: the ping cannot change the scale
        var net = new[]
        {
            new ScaleRules.SeriesInfo(SensorKind.BytesPerSec, false, 50000),
            new ScaleRules.SeriesInfo(SensorKind.BytesPerSec, false, 20000),
        };
        double without = ScaleRules.SectionMax(null, net);
        var withPing = net.Append(new ScaleRules.SeriesInfo(SensorKind.Milliseconds, true, 400)).ToList();
        Assert.Near(without, ScaleRules.SectionMax(null, withPing));
        Assert.Near(100000, without);
        // the same ping as a charted line would be drawn flat on that bytes scale: that is why number-only exists
        var charted = net.Append(new ScaleRules.SeriesInfo(SensorKind.Milliseconds, false, 400)).ToList();
        Assert.Near(without, ScaleRules.SectionMax(null, charted));
        // only number-only lines: nothing to chart, the smallest scale
        Assert.Near(1, ScaleRules.SectionMax(null, new[] { new ScaleRules.SeriesInfo(SensorKind.Milliseconds, true, 400) }));
        // a fixed scale still wins
        Assert.Near(50, ScaleRules.SectionMax(50, withPing));
        // ping alone, charted: milliseconds scale
        Assert.Near(500, ScaleRules.SectionMax(null, new[] { new ScaleRules.SeriesInfo(SensorKind.Milliseconds, false, 400) }));
    }

    [Test]
    public void R012_Format()
    {
        Assert.Equal("55%", Format.Value(SensorKind.Percent, 55.4, "auto"));
        Assert.Equal("76°C", Format.Value(SensorKind.Celsius, 76, "auto"));
        Assert.Equal("3306 MHz", Format.Value(SensorKind.Megahertz, 3306, "auto"));
        Assert.Equal("999 MB", Format.Value(SensorKind.Megabytes, 999, "auto"));
        Assert.Equal("1.0 GB", Format.Value(SensorKind.Megabytes, 1000, "auto"));
        Assert.Equal("6.8 GB", Format.Value(SensorKind.Megabytes, 6779, "auto"));
        Assert.Equal("6779 MB", Format.Value(SensorKind.Megabytes, 6779, "MB"));
        Assert.Equal("0.5 GB", Format.Value(SensorKind.Megabytes, 500, "GB"));
        Assert.Equal("1.50K", Format.Value(SensorKind.BytesPerSec, 1500, "auto"));
        Assert.Equal("24 ms", Format.Value(SensorKind.Milliseconds, 24.4, "auto"));
        Assert.Equal("35 W", Format.Value(SensorKind.Watts, 35.2, "auto"));
        Assert.Equal("1200 RPM", Format.Value(SensorKind.Rpm, 1200, "auto"));
        Assert.Equal("1.05 V", Format.Value(SensorKind.Volts, 1.05, "auto"));
        Assert.Equal("--", Format.Value(SensorKind.Percent, null, "auto"));
        Assert.Equal("--", Format.Value(SensorKind.Percent, double.NaN, "auto"));
        Assert.Equal("0%", Format.Value(SensorKind.Percent, -0.2, "auto"));
    }
}
