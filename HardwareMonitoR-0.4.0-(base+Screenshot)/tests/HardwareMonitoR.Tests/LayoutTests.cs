using System.Text;
using System.Text.Json;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class LayoutTests
{
    private static SensorInfo S(string id, string cat, SensorKind kind = SensorKind.Percent, string? name = null, bool ok = true, string? reason = null) =>
        new(id, cat, name ?? id, kind, ok, reason);

    public static JsonElement Parse(string json) =>
        JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 8 }).RootElement.Clone();

    private static string SectionsJson(int sections, int lines, string color = "#FF9F43", string id = "net.down", string scale = "\"auto\"", string unit = "auto")
    {
        var sb = new StringBuilder("[");
        for (int i = 0; i < sections; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append("{\"scale\":" + scale + ",\"unit\":\"" + unit + "\",\"lines\":[");
            for (int k = 0; k < lines; k++)
            {
                if (k > 0) sb.Append(',');
                sb.Append("{\"id\":\"" + id + "\",\"color\":\"" + color + "\"}");
            }
            sb.Append("]}");
        }
        return sb.Append(']').ToString();
    }

    [Test]
    public void R001_GroupAndReason()
    {
        var cat = new List<SensorInfo>
        {
            S("cpu.total", "CPU"),
            S("hw.cpu.temperature", "Temperatures", SensorKind.Celsius, ok: false, reason: "Not running as administrator"),
            S("net.down", "Network", SensorKind.BytesPerSec),
            S("ram.used.mb", "Memory", SensorKind.Megabytes),
        };
        var g = Catalog.Group(cat);
        Assert.SeqEqual(new[] { "CPU", "Memory", "Network", "Temperatures" }, g.Select(x => x.Key));
        Assert.Equal("Not running as administrator", Catalog.StatusText(cat));
        Assert.Equal("", Catalog.StatusText(new[] { S("cpu.total", "CPU") }));
        Assert.True(!g[3].Value[0].Available);
        Assert.True(Catalog.IdOk("hw._intelcpu_0_temperature_0"));
        Assert.True(!Catalog.IdOk("bad id") && !Catalog.IdOk("") && !Catalog.IdOk(new string('a', 81)));
    }

    [Test]
    public void R008_Colors()
    {
        foreach (string sw in Palette.Swatches) Assert.True(Palette.IsLineColor(sw), sw);
        Assert.Equal(12, Palette.Swatches.Length);
        // no color is refused for being dark or light; only the form matters
        Assert.True(Palette.IsLineColor("#202020"));
        Assert.True(Palette.IsLineColor("#111861"));
        Assert.True(Palette.IsLineColor("#000000"));
        Assert.True(Palette.IsLineColor("#FFFFFF"));
        Assert.True(!Palette.IsLineColor("#12345"));
        Assert.True(!Palette.IsLineColor("#1234567"));
        Assert.True(!Palette.IsLineColor("red"));
        Assert.True(!Palette.IsLineColor(null));
        Assert.True(Palette.IsLineColor("#4fc3f7"));
    }

    [Test]
    public void R019_ColorNormalize()
    {
        Assert.Equal("#111861", Palette.Normalize("#111861"));
        Assert.Equal("#111861", Palette.Normalize("111861"));
        Assert.Equal("#111861", Palette.Normalize("  #111861  "));
        Assert.Equal("#AABBCC", Palette.Normalize("abc"));
        Assert.Equal("#AABBCC", Palette.Normalize("#aBc"));
        Assert.Equal("#FF9F43", Palette.Normalize("ff9f43"));
        Assert.Equal(null, Palette.Normalize(null));
        Assert.Equal(null, Palette.Normalize(""));
        Assert.Equal(null, Palette.Normalize("#"));
        Assert.Equal(null, Palette.Normalize("12345"));
        Assert.Equal(null, Palette.Normalize("#GG0000"));
        Assert.Equal(null, Palette.Normalize("red"));
        Assert.Equal(null, Palette.Normalize("#1234567"));
    }

    [Test]
    public void R019_ColorHsv()
    {
        // primary colors
        Assert.Equal("#FF0000", Palette.FromHsv(0, 1, 1));
        Assert.Equal("#00FF00", Palette.FromHsv(120, 1, 1));
        Assert.Equal("#0000FF", Palette.FromHsv(240, 1, 1));
        Assert.Equal("#FFFFFF", Palette.FromHsv(0, 0, 1));
        Assert.Equal("#000000", Palette.FromHsv(200, 1, 0));
        Assert.Equal("#808080", Palette.FromHsv(0, 0, 0.5));
        // out of range input is held in range, never an exception
        Assert.Equal("#FF0000", Palette.FromHsv(360, 1, 1));
        Assert.Equal("#FF0000", Palette.FromHsv(-360, 2, 5));
        Assert.Equal("#000000", Palette.FromHsv(double.NaN, double.NaN, double.NaN));
        var (h, s, v) = Palette.ToHsv("#00FF00");
        Assert.Near(120, h);
        Assert.Near(1, s);
        Assert.Near(1, v);
        var (h2, s2, v2) = Palette.ToHsv("#000000");
        Assert.Near(0, h2);
        Assert.Near(0, s2);
        Assert.Near(0, v2);
        // a round trip gives back the same color for every swatch and for a dark one
        foreach (string hex in Palette.Swatches.Append("#111861").Append("#010203").Append("#FEFEFE"))
        {
            var (hh, ss, vv) = Palette.ToHsv(hex);
            Assert.Equal(hex, Palette.FromHsv(hh, ss, vv));
        }
        // every color the picker can build is a stored color
        for (int hue = 0; hue < 360; hue += 17)
            for (double sat = 0; sat <= 1; sat += 0.25)
                for (double val = 0; val <= 1; val += 0.25)
                    Assert.True(Palette.IsLineColor(Palette.FromHsv(hue, sat, val)));
    }

    [Test]
    public void R014_AddLine()
    {
        var sec = new SectionConfig();
        Assert.Equal(null, LayoutRules.AddLine(sec, "a"));
        Assert.Equal(null, LayoutRules.AddLine(sec, "b"));
        Assert.Equal(Palette.Swatches[0], sec.Lines[0].Color);
        Assert.Equal(Palette.Swatches[1], sec.Lines[1].Color);
        Assert.Equal(null, LayoutRules.AddLine(sec, "a"));
        Assert.Equal(2, sec.Lines.Count);
        for (int i = 2; i < 8; i++) Assert.Equal(null, LayoutRules.AddLine(sec, "s" + i));
        Assert.Equal(8, sec.Lines.Count);
        Assert.Equal("A section holds at most 8 lines", LayoutRules.AddLine(sec, "ninth"));
        Assert.Equal(8, sec.Lines.Count);
        LayoutRules.RemoveLine(sec, "a");
        Assert.Equal(7, sec.Lines.Count);
        Assert.Equal(null, LayoutRules.AddLine(sec, "again"));
        Assert.Equal(Palette.Swatches[0], sec.Lines[^1].Color);
    }

    [Test]
    public void R013_Caps()
    {
        var list = new List<SectionConfig> { new() };
        for (int i = 1; i < 10; i++) Assert.Equal(null, LayoutRules.AddSection(list));
        Assert.Equal(10, list.Count);
        Assert.Equal("At most 10 sections", LayoutRules.AddSection(list));
        Assert.Equal(10, list.Count);

        var one = new List<SectionConfig> { new() };
        Assert.Equal("At least one section", LayoutRules.RemoveSection(one, 0));
        Assert.Equal(1, one.Count);
        Assert.Equal(null, LayoutRules.RemoveSection(list, 9));
        Assert.Equal(9, list.Count);
    }

    [Test]
    public void R026_DragDropOrder()
    {
        var a = new SectionConfig { Unit = "MB" };
        var b = new SectionConfig { Unit = "GB" };
        var c = new SectionConfig { Unit = "auto" };
        var d = new SectionConfig { Height = 120 };
        var list = new List<SectionConfig> { a, b, c, d };
        // drag the first section to the third place: the ones between shift up
        LayoutRules.MoveSection(list, 0, 2);
        Assert.True(list[0] == b && list[1] == c && list[2] == a && list[3] == d);
        // drag the last section to the top
        LayoutRules.MoveSection(list, 3, 0);
        Assert.True(list[0] == d && list[1] == b && list[2] == c && list[3] == a);
        // dropped where it was, or outside the list: nothing changes
        LayoutRules.MoveSection(list, 1, 1);
        LayoutRules.MoveSection(list, -1, 2);
        LayoutRules.MoveSection(list, 2, 9);
        LayoutRules.MoveSection(list, 9, 0);
        Assert.True(list[0] == d && list[1] == b && list[2] == c && list[3] == a);
        Assert.Equal(4, list.Count);
        Assert.Equal(120, list[0].Height);

        var sec = new SectionConfig();
        LayoutRules.AddLine(sec, "x");
        LayoutRules.AddLine(sec, "y");
        LayoutRules.AddLine(sec, "z");
        LayoutRules.MoveLine(sec, 2, 0);
        Assert.SeqEqual(new[] { "z", "x", "y" }, sec.Lines.Select(l => l.Id));
        LayoutRules.MoveLine(sec, 0, 1);
        Assert.SeqEqual(new[] { "x", "z", "y" }, sec.Lines.Select(l => l.Id));
        LayoutRules.MoveLine(sec, 0, 5);
        Assert.SeqEqual(new[] { "x", "z", "y" }, sec.Lines.Select(l => l.Id));
    }

    [Test]
    public void R026_SelectionFollows()
    {
        // four sections A B C D with B selected (1)
        Assert.Equal(0, LayoutRules.SelectionAfterMove(1, 1, 0));   // B dragged to the top
        Assert.Equal(3, LayoutRules.SelectionAfterMove(1, 1, 3));   // B dragged to the bottom
        Assert.Equal(0, LayoutRules.SelectionAfterMove(1, 0, 2));   // A dragged below B: B moves up
        Assert.Equal(2, LayoutRules.SelectionAfterMove(1, 3, 0));   // D dragged above B: B moves down
        Assert.Equal(1, LayoutRules.SelectionAfterMove(1, 3, 2));   // D dragged between C and D positions: B stays
        Assert.Equal(1, LayoutRules.SelectionAfterMove(1, 2, 3));
        // the selection and the list agree
        var list = new List<SectionConfig> { new() { Unit = "auto" }, new() { Unit = "MB" }, new() { Unit = "GB" }, new() { Height = 150 } };
        var chosen = list[1];
        LayoutRules.MoveSection(list, 0, 2);
        Assert.True(ReferenceEquals(list[LayoutRules.SelectionAfterMove(1, 0, 2)], chosen));
        LayoutRules.MoveSection(list, 3, 0);
        Assert.True(ReferenceEquals(list[LayoutRules.SelectionAfterMove(0, 3, 0)], chosen));

        // after a delete
        Assert.Equal(1, LayoutRules.SelectionAfterRemove(2, 0, 3)); // an earlier section removed: still the same section
        Assert.Equal(2, LayoutRules.SelectionAfterRemove(2, 2, 3)); // the selected one removed: the next one takes its place
        Assert.Equal(2, LayoutRules.SelectionAfterRemove(3, 3, 3)); // the last one removed: the new last one
        Assert.Equal(0, LayoutRules.SelectionAfterRemove(0, 0, 1));
        Assert.Equal(1, LayoutRules.SelectionAfterRemove(1, 3, 3)); // a later section removed: unchanged
    }

    [Test]
    public void R027_NumberOnlyLine()
    {
        var sec = new SectionConfig();
        LayoutRules.AddLine(sec, "net.down");
        LayoutRules.AddLine(sec, "net.ping");
        Assert.True(!sec.Lines[1].NumberOnly, "new lines are charted");
        LayoutRules.SetNumberOnly(sec, "net.ping", true);
        Assert.True(sec.Lines[1].NumberOnly);
        Assert.True(!sec.Lines[0].NumberOnly);
        Assert.Equal(Palette.Swatches[1], sec.Lines[1].Color);
        LayoutRules.SetNumberOnly(sec, "net.ping", false);
        Assert.True(!sec.Lines[1].NumberOnly);
        LayoutRules.SetNumberOnly(sec, "nothing", true);
        Assert.Equal(2, sec.Lines.Count);
        // a copy keeps it
        LayoutRules.SetNumberOnly(sec, "net.ping", true);
        var copy = sec.Clone();
        Assert.True(copy.Lines[1].NumberOnly);
        LayoutRules.SetNumberOnly(copy, "net.ping", false);
        Assert.True(sec.Lines[1].NumberOnly, "the original is not changed by the copy");
    }

    [Test]
    public void R027_NumberOnlyAndHeightJson()
    {
        string text = "{\"sections\":[{\"scale\":\"auto\",\"unit\":\"auto\",\"height\":55,\"lines\":[{\"id\":\"net.down\",\"color\":\"#FF9F43\"},"
            + "{\"id\":\"net.ping\",\"color\":\"#60A5FA\",\"numberOnly\":true}]},"
            + "{\"scale\":50,\"unit\":\"GB\",\"height\":200,\"lines\":[]}]}";
        var root = Parse(text);
        Assert.True(LayoutJson.ReadSections(root.GetProperty("sections"), 80, out var secs));
        Assert.Equal(55, secs[0].Height);
        Assert.Equal(200, secs[1].Height);
        Assert.True(!secs[0].Lines[0].NumberOnly);
        Assert.True(secs[0].Lines[1].NumberOnly);
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            LayoutJson.Write(w, secs);
            w.WriteEndObject();
        }
        Assert.Equal(text, Encoding.UTF8.GetString(ms.ToArray()));
    }

    [Test]
    public void R028_HeightJson()
    {
        // a section with no height of its own takes the one passed in (the single height of older files)
        var noHeight = Parse("[{\"lines\":[]},{\"height\":60,\"lines\":[]}]");
        Assert.True(LayoutJson.ReadSections(noHeight, 100, out var secs));
        Assert.Equal(100, secs[0].Height);
        Assert.Equal(60, secs[1].Height);
        Assert.True(LayoutJson.ReadHeight(Parse("40"), out int lo) && lo == 40);
        Assert.True(LayoutJson.ReadHeight(Parse("400"), out int hi) && hi == 400);
        Assert.True(!LayoutJson.ReadHeight(Parse("39"), out _));
        Assert.True(!LayoutJson.ReadHeight(Parse("401"), out _));
        Assert.True(!LayoutJson.ReadHeight(Parse("80.5"), out _));
        Assert.True(!LayoutJson.ReadHeight(Parse("\"80\""), out _));
        Assert.True(!Reads("[{\"height\":39,\"lines\":[]}]"), "height below the minimum");
        Assert.True(!Reads("[{\"height\":\"big\",\"lines\":[]}]"), "height is not a number");
        Assert.True(!Reads("[{\"lines\":[{\"id\":\"a\",\"color\":\"#FF9F43\",\"numberOnly\":1}]}]"), "numberOnly must be true or false");
    }

    [Test]
    public void R015_DefaultFull()
    {
        var cat = new List<SensorInfo>
        {
            S("net.down", "Network", SensorKind.BytesPerSec), S("net.up", "Network", SensorKind.BytesPerSec),
            S("net.ping", "Network", SensorKind.Milliseconds), S("cpu.total", "CPU"),
            S("hw._intelcpu_0_temperature_0", "Temperatures", SensorKind.Celsius, "CPU Package"),
            S("ram.used.mb", "Memory", SensorKind.Megabytes),
            S("gpu.0.usage", "GPU"), S("gpu.1.usage", "GPU"), S("gpu.2.usage", "GPU"),
        };
        var d = LayoutRules.DefaultLayout(cat);
        Assert.Equal(5, d.Count);
        Assert.SeqEqual(new[] { "net.down", "net.up" }, d[0].Lines.Select(l => l.Id));
        Assert.Equal(Palette.Download, d[0].Lines[0].Color);
        Assert.Equal(Palette.Upload, d[0].Lines[1].Color);
        Assert.SeqEqual(new[] { "net.ping" }, d[1].Lines.Select(l => l.Id));
        Assert.Equal(Palette.PingText, d[1].Lines[0].Color);
        Assert.SeqEqual(new[] { "cpu.total", "hw._intelcpu_0_temperature_0" }, d[2].Lines.Select(l => l.Id));
        Assert.SeqEqual(new[] { "ram.used.mb" }, d[3].Lines.Select(l => l.Id));
        Assert.SeqEqual(new[] { "gpu.0.usage", "gpu.1.usage" }, d[4].Lines.Select(l => l.Id));
    }

    [Test]
    public void R015_DefaultMissing()
    {
        var cat = new List<SensorInfo>
        {
            S("net.down", "Network", SensorKind.BytesPerSec), S("net.up", "Network", SensorKind.BytesPerSec),
            S("net.ping", "Network", SensorKind.Milliseconds), S("cpu.total", "CPU"), S("ram.used.mb", "Memory", SensorKind.Megabytes),
            S("hw.cpu.temperature", "Temperatures", SensorKind.Celsius, ok: false, reason: "Not running as administrator"),
        };
        var d = LayoutRules.DefaultLayout(cat);
        Assert.Equal(4, d.Count);
        Assert.SeqEqual(new[] { "net.down", "net.up" }, d[0].Lines.Select(l => l.Id));
        Assert.SeqEqual(new[] { "net.ping" }, d[1].Lines.Select(l => l.Id));
        Assert.SeqEqual(new[] { "cpu.total" }, d[2].Lines.Select(l => l.Id));
        Assert.SeqEqual(new[] { "ram.used.mb" }, d[3].Lines.Select(l => l.Id));
        var empty = LayoutRules.DefaultLayout(new List<SensorInfo>());
        Assert.Equal(1, empty.Count);
        Assert.Equal(0, empty[0].Lines.Count);
    }

    [Test]
    public void R016_UnknownIdKept()
    {
        string text = "{\"sections\":[{\"scale\":\"auto\",\"unit\":\"auto\",\"height\":80,\"lines\":[{\"id\":\"hw.gone\",\"color\":\"#FF9F43\"}]},"
            + "{\"scale\":50,\"unit\":\"GB\",\"height\":80,\"lines\":[]}]}";
        var root = Parse(text);
        Assert.True(LayoutJson.ReadSections(root.GetProperty("sections"), 80, out var secs));
        Assert.Equal("hw.gone", secs[0].Lines[0].Id);
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            LayoutJson.Write(w, secs);
            w.WriteEndObject();
        }
        Assert.Equal(text, Encoding.UTF8.GetString(ms.ToArray()));
    }

    private static bool Reads(string sections) => LayoutJson.ReadSections(Parse(sections), 80, out _);

    private static string Written(IReadOnlyList<SectionConfig> sections)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            LayoutJson.Write(w, sections);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    [Test]
    public void R032_SectionName()
    {
        // typed text: control characters dropped, outer spaces cut, at most 30 characters
        Assert.Equal("CPU", LayoutRules.CleanName("  CPU  "));
        Assert.Equal("ab", LayoutRules.CleanName("a\tb\r\n"));
        Assert.Equal("", LayoutRules.CleanName("   "));
        Assert.Equal("", LayoutRules.CleanName(null));
        Assert.Equal(new string('x', 30), LayoutRules.CleanName(new string('x', 45)));
        // cut at 30, then the end is trimmed
        Assert.Equal(new string('x', 29), LayoutRules.CleanName(new string('x', 29) + " " + new string('y', 10)));
        // a cut never leaves half of a surrogate pair
        string pair = "\uD83D\uDE00";
        string cut = LayoutRules.CleanName(new string('x', 29) + pair);
        Assert.Equal(new string('x', 29), cut);
        // the label: the name, or Section N with N counted from 1
        var plain = new SectionConfig();
        var named = new SectionConfig { Name = "Memory" };
        Assert.Equal("Section 1", LayoutRules.SectionLabel(plain, 0));
        Assert.Equal("Section 3", LayoutRules.SectionLabel(plain, 2));
        Assert.Equal("Memory", LayoutRules.SectionLabel(named, 2));
        // a copy keeps the name
        Assert.Equal("Memory", named.Clone().Name);
        // stored names
        Assert.True(LayoutRules.SectionNameOk(""));
        Assert.True(LayoutRules.SectionNameOk(new string('x', 30)));
        Assert.True(!LayoutRules.SectionNameOk(new string('x', 31)));
        Assert.True(!LayoutRules.SectionNameOk("a\nb"));
        Assert.True(!LayoutRules.SectionNameOk(null));
    }

    [Test]
    public void R032_SectionNameInFiles()
    {
        // written only when there is one, and read back
        var sections = new List<SectionConfig> { new SectionConfig { Name = "Network", Height = 90 }, new SectionConfig() };
        string text = Written(sections);
        Assert.True(text.Contains("\"name\":\"Network\""), "name written");
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(text, "\"name\"").Count);
        Assert.True(LayoutJson.ReadSections(Parse(text).GetProperty("sections"), 80, out var back));
        Assert.Equal("Network", back[0].Name);
        Assert.Equal("", back[1].Name);
        Assert.Equal(text, Written(back));
        // a name with a quote or a non-ASCII letter survives
        var odd = new List<SectionConfig> { new SectionConfig { Name = "\"Q\" \u00E9" } };
        Assert.True(LayoutJson.ReadSections(Parse(Written(odd)).GetProperty("sections"), 80, out var oddBack));
        Assert.Equal("\"Q\" \u00E9", oddBack[0].Name);
        // files from before names existed still read, with no name
        Assert.True(Reads(SectionsJson(1, 1)), "no name key");
        Assert.True(LayoutJson.ReadSections(Parse(SectionsJson(1, 1)), 80, out var old));
        Assert.Equal("", old[0].Name);
        // bad names are refused
        Assert.True(!Reads("[{\"name\":5,\"lines\":[]}]"), "name not a string");
        Assert.True(!Reads("[{\"name\":null,\"lines\":[]}]"), "name null");
        Assert.True(!Reads("[{\"name\":\"" + new string('x', 31) + "\",\"lines\":[]}]"), "31 characters");
        Assert.True(!Reads("[{\"name\":\"a\\nb\",\"lines\":[]}]"), "control character");
        Assert.True(Reads("[{\"name\":\"" + new string('x', 30) + "\",\"lines\":[]}]"), "30 characters");
        Assert.True(LayoutJson.ReadSections(Parse("[{\"name\":\"  pad  \",\"lines\":[]}]"), 80, out var padded));
        Assert.Equal("pad", padded[0].Name);
    }

    [Test]
    public void S001_LayoutJsonRejects()
    {
        Assert.True(!Reads(SectionsJson(11, 0)), "11 sections");
        Assert.True(!Reads(SectionsJson(1, 9)), "9 lines");
        Assert.True(!Reads(SectionsJson(1, 1, color: "#GG0000")), "bad hex");
        Assert.True(!Reads(SectionsJson(1, 1, id: "bad id")), "bad id");
        Assert.True(!Reads(SectionsJson(1, 1, id: new string('a', 81))), "long id");
        Assert.True(!Reads(SectionsJson(1, 1, scale: "0")), "scale 0");
        Assert.True(!Reads(SectionsJson(1, 1, scale: "-5")), "scale -5");
        Assert.True(!Reads(SectionsJson(1, 1, unit: "KB")), "unit KB");
        Assert.True(!Reads("[]"), "empty array");
        Assert.True(Reads(SectionsJson(1, 1, color: "#202020")), "a dark color is allowed");
        Assert.True(Reads(SectionsJson(10, 8)), "10 x 8 ok");
        Assert.True(Reads(SectionsJson(1, 1, scale: "50")), "scale 50 ok");
        Assert.True(!LayoutJson.ReadHeight(Parse("39"), out _));
        Assert.True(LayoutJson.ReadHeight(Parse("160"), out int h) && h == 160);
        Assert.True(LayoutJson.ReadHeight(Parse("75"), out int h75) && h75 == 75, "any height from 40 to 400");
    }
}
