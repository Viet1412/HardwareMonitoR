using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class ColumnLabelTests
{
    [Test]
    public void R054_NumberPartFollowsNarrowColumn()
    {
        Assert.Near(HeightRules.NumberPartWidth, HeightRules.NumberPart(60));
        Assert.Near(HeightRules.NumberPartWidth, HeightRules.NumberPart(200));
        Assert.Near(HeightRules.NumberPartWidth, HeightRules.NumberPart(HeightRules.MaxColumnWidth));
        Assert.Near(40, HeightRules.NumberPart(40));
        Assert.Near(HeightRules.MinColumnWidth, HeightRules.NumberPart(HeightRules.MinColumnWidth));
        Assert.Near(0, HeightRules.NumberPart(0));
        Assert.Near(0, HeightRules.NumberPart(-5));
        Assert.Near(0, HeightRules.NumberPart(double.NaN));
        Assert.Near(40, HeightRules.MinColumnWidth);
        // at the smallest widget the charts still get more than the old 80 DIP column left them
        Assert.True(HeightRules.Slots(HeightRules.MinWidth, HeightRules.MinColumnWidth) > HeightRules.Slots(HeightRules.MinWidth, 80));
    }

    [Test]
    public void R055_ScaleLabelNotTiedToWidth()
    {
        string chart = StaticScanTests.Read("src/HardwareMonitoR.App/Ui/SectionChart.cs");
        Assert.True(!chart.Contains("ShowLabel"), "SectionView has no show-label switch");
        Assert.True(chart.Contains("if (_view.MaxLabel.Length > 0) DrawLabel(dc, _view.MaxLabel);"), "the label is drawn whenever there is one");
        string widget = StaticScanTests.Read("src/HardwareMonitoR.App/Ui/WidgetWindow.cs");
        Assert.True(!widget.Contains("_widthDip >= 400"), "no width threshold for the scale label");
        Assert.True(widget.Contains("new SectionView(lineViews, max, maxLabel, slots)"), "SectionView is built without a label flag");
        string numbers = StaticScanTests.Read("src/HardwareMonitoR.App/Ui/NumbersColumn.cs");
        Assert.True(numbers.Contains("HeightRules.NumberPart(ActualWidth)"), "the number follows a narrow column");
    }
}
