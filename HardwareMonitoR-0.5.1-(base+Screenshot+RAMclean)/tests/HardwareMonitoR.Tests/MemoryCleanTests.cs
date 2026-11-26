using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class MemoryCleanTests
{
    [Test]
    public void R050_TrimSkipsSystemSelfAndForeground()
    {
        Assert.True(!MemoryCleanRules.ShouldTrim(0, 100, 200), "System Idle");
        Assert.True(!MemoryCleanRules.ShouldTrim(4, 100, 200), "System");
        Assert.True(!MemoryCleanRules.ShouldTrim(-1, 100, 200), "negative id");
        Assert.True(!MemoryCleanRules.ShouldTrim(100, 100, 200), "this app");
        Assert.True(!MemoryCleanRules.ShouldTrim(200, 100, 200), "the program in front");
        Assert.True(MemoryCleanRules.ShouldTrim(300, 100, 200), "any other program");
        Assert.True(MemoryCleanRules.ShouldTrim(300, 100, 0), "no foreground window");
    }

    [Test]
    public void R051_MessageText()
    {
        Assert.Equal("Freed 1.2 GB", MemoryCleanRules.Message(true, 3000, 1766, true));
        Assert.Equal("Freed 340 MB", MemoryCleanRules.Message(true, 5000, 4660, true));
        Assert.Equal("Nothing to free", MemoryCleanRules.Message(true, 5000, 4999.6, true));
        Assert.Equal("Nothing to free", MemoryCleanRules.Message(true, 5000, 5200, true));
        Assert.Equal("Nothing to free", MemoryCleanRules.Message(true, double.NaN, 5000, true));
        Assert.Equal("Clean failed", MemoryCleanRules.Message(false, 5000, 4000, true));
        string partial = MemoryCleanRules.Message(true, 5000, 4660, false);
        Assert.True(partial.StartsWith("Freed 340 MB\n"), "the amount comes first");
        Assert.True(partial.Contains("administrator"), "without the privilege the text says so");
    }

    [Test]
    public void R052_NativeCallsOnlyInMemoryCleaner()
    {
        string[] calls = { "K32EmptyWorkingSet", "NtSetSystemInformation", "AdjustTokenPrivileges" };
        foreach (string f in StaticScanTests.Files("src"))
        {
            if (!f.EndsWith(".cs")) continue;
            string rel = StaticScanTests.Rel(f);
            string text = File.ReadAllText(f);
            bool owner = rel.EndsWith("Platform/MemoryCleaner.cs");
            foreach (string c in calls)
                Assert.True(owner || !text.Contains(c), rel + " uses " + c);
        }
        string cleaner = StaticScanTests.Read("src/HardwareMonitoR.App/Platform/MemoryCleaner.cs");
        foreach (string c in calls) Assert.True(cleaner.Contains(c), "MemoryCleaner.cs must use " + c);
        foreach (string bad in new[] { ".Kill(", "CloseMainWindow", "ProcessStartInfo" })
            Assert.True(!cleaner.Contains(bad), "the RAM clean never closes a program or starts one (" + bad + ")");
    }

    [Test]
    public void R053_RocketBlinksAndBalloonLasts4Seconds()
    {
        Assert.Equal(4000, MemoryCleanRules.BalloonMs);
        Assert.True(MemoryCleanRules.MinBusyMs > 0, "the rocket blinks at least a moment");
        string strip = StaticScanTests.Read("src/HardwareMonitoR.App/Ui/ButtonStrip.cs");
        Assert.True(strip.Contains("public const int Count = 5;"), "five buttons");
        Assert.True(strip.Contains("SetBusy") && strip.Contains("DispatcherTimer") && strip.Contains("RamCleanClicked"), "the rocket blinks while busy");
        string balloon = StaticScanTests.Read("src/HardwareMonitoR.App/Ui/RamBalloon.cs");
        Assert.True(balloon.Contains("MemoryCleanRules.BalloonMs"), "the balloon uses the 4 second rule");
        string program = StaticScanTests.Read("src/HardwareMonitoR.App/Program.cs");
        Assert.True(program.Contains("SetBusy(true)") && program.Contains("SetBusy(false)") && program.Contains("RamBalloon.ShowFor"),
            "Program.cs starts and ends the blinking and shows the balloon");
    }
}
