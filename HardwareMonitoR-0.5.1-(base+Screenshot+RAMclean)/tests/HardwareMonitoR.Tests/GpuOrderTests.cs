using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class GpuOrderTests
{
    private static GpuOrder.Adapter A(string luid, string? name) => new(luid, name);

    [Test]
    public void R039_GpuOrderIgnoresLuid()
    {
        // The same three adapters with the LUIDs of two different starts: the order of the adapters is the same.
        var start1 = new[]
        {
            A("0x00000000_0x0000AAAA", "NVIDIA GeForce GTX 1050"),
            A("0x00000000_0x0000BBBB", "Intel(R) UHD Graphics 630"),
            A("0x00000000_0x0000CCCC", "Microsoft Basic Render Driver"),
        };
        var start2 = new[]
        {
            A("0x00000000_0x00001111", "Microsoft Basic Render Driver"),
            A("0x00000000_0x00002222", "NVIDIA GeForce GTX 1050"),
            A("0x00000000_0x00003333", "Intel(R) UHD Graphics 630"),
        };
        var want = new[] { "Intel(R) UHD Graphics 630", "Microsoft Basic Render Driver", "NVIDIA GeForce GTX 1050" };
        Assert.SeqEqual(want, GpuOrder.Sort(start1).Select(a => a.Name!));
        Assert.SeqEqual(want, GpuOrder.Sort(start2).Select(a => a.Name!));
    }

    [Test]
    public void R039_GpuOrderUnnamedLastAndTies()
    {
        var sorted = GpuOrder.Sort(new[]
        {
            A("0x0_0x3", null),
            A("0x0_0x2", "b card"),
            A("0x0_0x1", ""),
            A("0x0_0x4", "B CARD"),
            A("0x0_0x5", "A card"),
        });
        // named by name (case does not matter), equal names by LUID, unnamed last by LUID
        Assert.SeqEqual(new[] { "0x0_0x5", "0x0_0x2", "0x0_0x4", "0x0_0x1", "0x0_0x3" }, sorted.Select(a => a.Luid));
    }

    [Test]
    public void R039_GpuOrderNoNamesKeepsLuidOrder()
    {
        var sorted = GpuOrder.Sort(new[] { A("0x0_0x9", null), A("0x0_0x1", null), A("0x0_0x5", null) });
        Assert.SeqEqual(new[] { "0x0_0x1", "0x0_0x5", "0x0_0x9" }, sorted.Select(a => a.Luid));
        Assert.Equal(0, GpuOrder.Sort(new List<GpuOrder.Adapter>()).Count);
    }

    [Test]
    public void R039_GpuNameClean()
    {
        Assert.Equal("", GpuOrder.CleanName(null));
        Assert.Equal("", GpuOrder.CleanName("  \t "));
        Assert.Equal("NVIDIA GTX", GpuOrder.CleanName("  NVIDIA\u0000 GTX\n "));
        Assert.Equal(GpuOrder.MaxNameLength, GpuOrder.CleanName(new string('x', 100)).Length);
    }
}
