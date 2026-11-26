using System.IO.Compression;
using System.Text;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class SettingsTests
{
    private static readonly RectD Work = new(0, 0, 1920, 1040);

    private const string OneSection = "\"sections\":[{\"scale\":\"auto\",\"unit\":\"auto\",\"lines\":[{\"id\":\"net.down\",\"color\":\"#FF9F43\"}]}]";

    private static AppPaths Fresh(out string root)
    {
        root = TestRoot.Temp();
        var p = new AppPaths(root);
        Directory.CreateDirectory(p.Data);
        return p;
    }

    private static Preset Sample(string id = "net.down")
    {
        var sec = new SectionConfig { FixedScale = 50, Unit = "GB", Height = 100 };
        LayoutRules.AddLine(sec, id);
        LayoutRules.AddLine(sec, "net.ping");
        LayoutRules.SetNumberOnly(sec, "net.ping", true);
        return new Preset(new List<SectionConfig> { sec, new SectionConfig { Height = 45 } });
    }

    private static string Text(Preset p)
    {
        using var ms = new MemoryStream();
        using (var w = new System.Text.Json.Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            LayoutJson.Write(w, p.Sections);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    [Test]
    public void S001_SettingsInvalid()
    {
        string line = "{\"id\":\"a\",\"color\":\"#FF9F43\"}";
        string eleven = "{" + "\"sections\":[" + string.Join(",", Enumerable.Repeat("{\"lines\":[]}", 11)) + "]}";
        string badColor = "{\"sections\":[{\"lines\":[{\"id\":\"a\",\"color\":\"#GG0000\"}]}]}";
        string deep = "{\"x\":[[[[[[[[[1]]]]]]]]]," + OneSection + "}";
        string big = "{\"pad\":\"" + new string('x', 70 * 1024) + "\"," + OneSection + "}";
        Assert.True(line.Length > 0);
        foreach (var (label, content) in new[] { ("11 sections", eleven), ("bad color", badColor), ("depth 9", deep), ("70 KB", big) })
        {
            var p = Fresh(out _);
            File.WriteAllText(p.SettingsFile, content);
            var s = SettingsStore.Load(p, Work);
            Assert.True(s.IsFirstStart, label + ": IsFirstStart");
            Assert.Equal(0, s.Sections.Count);
            Assert.True(File.Exists(p.SettingsBad), label + ": .bad exists");
            Assert.True(!File.Exists(p.SettingsFile), label + ": original moved");
        }
        var ok = Fresh(out _);
        File.WriteAllText(ok.SettingsFile, "{" + OneSection + "}");
        var loaded = SettingsStore.Load(ok, Work);
        Assert.True(!loaded.IsFirstStart);
        Assert.Equal(1, loaded.Sections.Count);
        Assert.True(!File.Exists(ok.SettingsBad));
        var none = Fresh(out _);
        Assert.True(SettingsStore.Load(none, Work).IsFirstStart);
        var noSections = Fresh(out _);
        File.WriteAllText(noSections.SettingsFile, "{\"locked\":true}");
        Assert.True(SettingsStore.Load(noSections, Work).IsFirstStart);
    }

    [Test]
    public void R018_LockedRoundTrip()
    {
        var p = Fresh(out _);
        var s = Settings.Defaults(Work);
        s.Sections = Sample().Sections;
        s.Locked = false;
        SettingsStore.Save(p, s);
        var back = SettingsStore.Load(p, Work);
        Assert.True(!back.Locked);
        Assert.Equal(100, back.Sections[0].Height);
        Assert.Equal(45, back.Sections[1].Height);
        Assert.True(back.Sections[0].Lines[1].NumberOnly);
        Assert.True(!back.Sections[0].Lines[0].NumberOnly);
        s.Locked = true;
        SettingsStore.Save(p, s);
        Assert.True(SettingsStore.Load(p, Work).Locked);
    }

    [Test]
    public void R033_ColumnWidthSetting()
    {
        // not set: not written, and read back as automatic
        var p = Fresh(out _);
        var s = Settings.Defaults(Work);
        s.Sections = Sample().Sections;
        SettingsStore.Save(p, s);
        Assert.True(!File.ReadAllText(p.SettingsFile).Contains("columnWidth"), "automatic is not written");
        Assert.True(SettingsStore.Load(p, Work).ColumnWidth == null, "automatic after load");
        // set: written and read back
        s.ColumnWidth = 250;
        SettingsStore.Save(p, s);
        Assert.True(File.ReadAllText(p.SettingsFile).Contains("\"columnWidth\": 250"));
        var back = SettingsStore.Load(p, Work);
        Assert.True(back.ColumnWidth.HasValue);
        Assert.Near(250, back.ColumnWidth!.Value);
        Assert.True(back.Clone().ColumnWidth.HasValue, "a copy keeps it");
        // a value outside 40 to 400 is held inside it, the file is not refused
        foreach (var (typed, expected) in new[] { ("10", 40.0), ("1000", 400.0), ("40", 40.0), ("80", 80.0), ("400", 400.0), ("123.5", 123.5) })
        {
            var q = Fresh(out _);
            File.WriteAllText(q.SettingsFile, "{\"columnWidth\":" + typed + "," + OneSection + "}");
            var r = SettingsStore.Load(q, Work);
            Assert.True(!r.IsFirstStart, typed + ": file accepted");
            Assert.Near(expected, r.ColumnWidth!.Value);
        }
        // not a number: the file is refused like any other bad value
        var bad = Fresh(out _);
        File.WriteAllText(bad.SettingsFile, "{\"columnWidth\":\"wide\"," + OneSection + "}");
        Assert.True(SettingsStore.Load(bad, Work).IsFirstStart);
        Assert.True(File.Exists(bad.SettingsBad));
        // a file from before the setting existed is automatic
        var old = Fresh(out _);
        File.WriteAllText(old.SettingsFile, "{" + OneSection + "}");
        Assert.True(SettingsStore.Load(old, Work).ColumnWidth == null);
    }

    [Test]
    public void R032_SectionNamesSaved()
    {
        var p = Fresh(out _);
        var s = Settings.Defaults(Work);
        s.Sections = Sample().Sections;
        s.Sections[0].Name = "Network";
        SettingsStore.Save(p, s);
        var back = SettingsStore.Load(p, Work);
        Assert.Equal("Network", back.Sections[0].Name);
        Assert.Equal("", back.Sections[1].Name);
        // a bad name makes the file invalid (renamed to .bad), as every other bad value does
        var bad = Fresh(out _);
        File.WriteAllText(bad.SettingsFile, "{\"sections\":[{\"name\":\"" + new string('x', 31) + "\",\"lines\":[]}]}");
        Assert.True(SettingsStore.Load(bad, Work).IsFirstStart);
        Assert.True(File.Exists(bad.SettingsBad));
        // presets keep names too
        var store = new PresetStore(Fresh(out _));
        var preset = Sample();
        preset.Sections[1].Name = "Second one";
        Assert.Equal(null, store.Save("Named", preset));
        var loaded = store.Load("Named", out string? err);
        Assert.Equal(null, err);
        Assert.Equal("Second one", loaded!.Sections[1].Name);
        Assert.Equal(Text(preset), Text(loaded));
        // a preset section whose name is too long is not saved
        var tooLong = Sample();
        tooLong.Sections[0].Name = new string('x', 31);
        Assert.True(store.Save("Long", tooLong) != null, "31 characters refused");
    }

    [Test]
    public void R016_UnknownIdKept()
    {
        var p = Fresh(out _);
        File.WriteAllText(p.SettingsFile, "{\"sections\":[{\"scale\":\"auto\",\"unit\":\"auto\",\"lines\":[{\"id\":\"hw.gone\",\"color\":\"#FF9F43\"}]}]}");
        var s1 = SettingsStore.Load(p, Work);
        Assert.Equal("hw.gone", s1.Sections[0].Lines[0].Id);
        SettingsStore.Save(p, s1);
        var s2 = SettingsStore.Load(p, Work);
        Assert.Equal(Text(new Preset(s1.Sections)), Text(new Preset(s2.Sections)));
        Assert.Equal("hw.gone", s2.Sections[0].Lines[0].Id);
    }

    [Test]
    public void R005_WidthClamp()
    {
        var p = Fresh(out _);
        File.WriteAllText(p.SettingsFile, "{\"width\":5000," + OneSection + "}");
        Assert.Near(3000, SettingsStore.Load(p, Work).Width);
        File.WriteAllText(p.SettingsFile, "{\"width\":100," + OneSection + "}");
        Assert.Near(240, SettingsStore.Load(p, Work).Width);
        File.WriteAllText(p.SettingsFile, "{" + OneSection + "}");
        Assert.Near(480, SettingsStore.Load(p, Work).Width);
        File.WriteAllText(p.SettingsFile, "{\"ratio\":3,\"height\":50,\"width\":600," + OneSection + "}");
        Assert.Near(600, SettingsStore.Load(p, Work).Width);
    }

    [Test]
    public void R017_PresetRoundTrip()
    {
        var p = Fresh(out _);
        var store = new PresetStore(p);
        var preset = Sample();
        Assert.Equal(null, store.Save("My Preset-1", preset));
        Assert.True(store.Names().Contains("My Preset-1"));
        var loaded = store.Load("My Preset-1", out string? err);
        Assert.Equal(null, err);
        Assert.Equal(Text(preset), Text(loaded!));
        Assert.True(File.Exists(Path.Combine(p.PresetsDir, "My Preset-1.json")));
        Assert.True(store.Delete("My Preset-1"));
        Assert.True(!store.Names().Contains("My Preset-1"));
        Assert.True(!store.Delete("My Preset-1"));

        // export, then import under the file name
        store.Save("Exp", preset);
        string dest = Path.Combine(TestRoot.Temp(), "Moved.json");
        Assert.Equal(null, store.Export("Exp", dest));
        var r = store.Import(dest);
        Assert.Equal(null, r.Error);
        Assert.SeqEqual(new[] { "Moved" }, r.Imported);
        Assert.Equal(Text(preset), Text(store.Load("Moved", out _)!));
    }

    [Test]
    public void R017_PresetNames()
    {
        foreach (string bad in new[] { "", new string('a', 41), "a/b", "a.b", "Ünï", "a\\b", "CON", "nul", "   " })
            Assert.True(!PresetStore.NameOk(bad), "should reject '" + bad + "'");
        Assert.True(PresetStore.NameOk("My Preset_1-x"));
        Assert.True(PresetStore.NameOk(new string('a', 40)));
        var store = new PresetStore(Fresh(out _));
        Assert.Equal("Invalid preset name", store.Save("a/b", Sample()));
        store.Load("../x", out string? err);
        Assert.Equal("Invalid preset name", err);
    }

    [Test]
    public void R017_PresetFileRejected()
    {
        var p = Fresh(out _);
        var store = new PresetStore(p);
        Directory.CreateDirectory(p.PresetsDir);
        string one = "\"sectionHeight\":80," + OneSection;
        File.WriteAllText(Path.Combine(p.PresetsDir, "big.json"), "{\"version\":1,\"pad\":\"" + new string('x', 70 * 1024) + "\"," + one + "}");
        File.WriteAllText(Path.Combine(p.PresetsDir, "eleven.json"), "{\"version\":1,\"sectionHeight\":80,\"sections\":[" + string.Join(",", Enumerable.Repeat("{\"lines\":[]}", 11)) + "]}");
        File.WriteAllText(Path.Combine(p.PresetsDir, "v3.json"), "{\"version\":3," + one + "}");
        File.WriteAllText(Path.Combine(p.PresetsDir, "ok.json"), "{\"version\":1," + one + "}");
        foreach (string n in new[] { "big", "eleven", "v3" })
        {
            Assert.Equal(null, store.Load(n, out string? err));
            Assert.Equal("Invalid preset file", err);
            var r = store.Import(Path.Combine(p.PresetsDir, n + ".json"));
            Assert.Equal("Invalid preset file", r.Error);
        }
        Assert.True(store.Load("ok", out string? e2) != null && e2 == null);
    }

    [Test]
    public void R029_OldFilesKeepWorking()
    {
        // A settings file of the old form: one sectionHeight for all sections, an "extras" key, no per-section height.
        var p = Fresh(out _);
        File.WriteAllText(p.SettingsFile, "{\"left\":10,\"top\":20,\"width\":500,\"extras\":true,\"locked\":true,\"sectionHeight\":100,"
            + "\"sections\":[{\"scale\":\"auto\",\"unit\":\"auto\",\"lines\":[{\"id\":\"net.down\",\"color\":\"#FF9F43\"}]},"
            + "{\"scale\":50,\"unit\":\"GB\",\"height\":60,\"lines\":[]}]}");
        var s = SettingsStore.Load(p, Work);
        Assert.True(!s.IsFirstStart, "the old file is read, not moved aside");
        Assert.True(!File.Exists(p.SettingsBad));
        Assert.Equal(100, s.Sections[0].Height);
        Assert.Equal(60, s.Sections[1].Height);
        Assert.Near(500, s.Width);
        // an old section height that is out of range still marks the file invalid
        var bad = Fresh(out _);
        File.WriteAllText(bad.SettingsFile, "{\"sectionHeight\":10," + OneSection + "}");
        Assert.True(SettingsStore.Load(bad, Work).IsFirstStart);

        // an old preset (version 1, one sectionHeight) loads, and its height goes to every section
        var q = Fresh(out _);
        var store = new PresetStore(q);
        Directory.CreateDirectory(q.PresetsDir);
        File.WriteAllText(Path.Combine(q.PresetsDir, "Old.json"), "{\"version\":1,\"sectionHeight\":120," + OneSection + "}");
        var old = store.Load("Old", out string? err);
        Assert.Equal(null, err);
        Assert.Equal(120, old!.Sections[0].Height);
        // saved again, it becomes the new form and loads the same
        Assert.Equal(null, store.Save("Old", old));
        string saved = File.ReadAllText(Path.Combine(q.PresetsDir, "Old.json"));
        Assert.True(saved.Contains("\"version\": 2"), "new presets are version 2");
        Assert.True(!saved.Contains("sectionHeight"), "no single height in the new form");
        Assert.Equal(120, store.Load("Old", out _)!.Sections[0].Height);
    }

    [Test]
    public void R030_FirstStartUnlocked()
    {
        // A first start (no file, or a file that could not be read) is unlocked, so the widget can be found and placed.
        var none = Fresh(out _);
        var first = SettingsStore.Load(none, Work);
        Assert.True(first.IsFirstStart);
        Assert.True(!first.Locked, "first start is unlocked");
        Assert.True(Settings.Defaults(Work).Sections.Count == 0);
        var bad = Fresh(out _);
        File.WriteAllText(bad.SettingsFile, "{ not json");
        var fromBad = SettingsStore.Load(bad, Work);
        Assert.True(fromBad.IsFirstStart && !fromBad.Locked);
    }

    [Test]
    public void R031_NoExtrasKey()
    {
        var p = Fresh(out _);
        var s = Settings.Defaults(Work);
        s.Sections = Sample().Sections;
        SettingsStore.Save(p, s);
        string text = File.ReadAllText(p.SettingsFile);
        Assert.True(!text.Contains("extras"), "the extra-details setting no longer exists");
        Assert.True(!text.Contains("sectionHeight"), "heights are per section");
        Assert.True(text.Contains("\"height\": 100"));
        Assert.True(text.Contains("\"numberOnly\": true"));
    }

    [Test]
    public void R035_OldUnitsKeyIgnored()
    {
        // Files written before the units setting was removed hold a "units" key (bytes or bits). It is read and ignored, not treated as an error.
        foreach (string old in new[] { "bits", "bytes" })
        {
            var p = Fresh(out _);
            File.WriteAllText(p.SettingsFile, "{\"left\":10,\"top\":20,\"width\":500,\"units\":\"" + old + "\"," + OneSection + "}");
            var s = SettingsStore.Load(p, Work);
            Assert.True(!s.IsFirstStart, "a file with the old units key is read, not moved aside");
            Assert.True(!File.Exists(p.SettingsBad));
            Assert.Near(500, s.Width);
            SettingsStore.Save(p, s);
            Assert.True(!File.ReadAllText(p.SettingsFile).Contains("units"), "the units setting is no longer written");
        }
    }

    [Test]
    public void R036_SettingsWindowSizeSaved()
    {
        // Only the size of the settings window is remembered. It is written once set, and absent otherwise.
        var p = Fresh(out _);
        var s = Settings.Defaults(Work);
        s.Sections = Sample().Sections;
        SettingsStore.Save(p, s);
        string plain = File.ReadAllText(p.SettingsFile);
        Assert.True(!plain.Contains("settingsWidth") && !plain.Contains("settingsHeight"), "an untouched size is not written");
        Assert.Equal<double?>(null, SettingsStore.Load(p, Work).SettingsWidth);

        s.SettingsWidth = 900;
        s.SettingsHeight = 640;
        s.Left = 10;
        s.Locked = true;
        SettingsStore.Save(p, s);
        var back = SettingsStore.Load(p, Work);
        Assert.True(!back.IsFirstStart);
        Assert.Equal<double?>(900, back.SettingsWidth);
        Assert.Equal<double?>(640, back.SettingsHeight);
        Assert.Near(10, back.Left);
        Assert.True(back.Locked, "the other settings are kept");
        Assert.True(!File.ReadAllText(p.SettingsFile).Contains("settingsLeft"), "the position is never written");

        // values out of range are held to the limits
        var big = Fresh(out _);
        File.WriteAllText(big.SettingsFile, "{\"settingsWidth\":100,\"settingsHeight\":99999," + OneSection + "}");
        var held = SettingsStore.Load(big, Work);
        Assert.Equal<double?>(SettingsWindowRules.MinWidth, held.SettingsWidth);
        Assert.Equal<double?>(SettingsWindowRules.MaxSize, held.SettingsHeight);

        // a value that is not a number makes the file invalid, as for the other numbers
        var bad = Fresh(out _);
        File.WriteAllText(bad.SettingsFile, "{\"settingsWidth\":\"wide\"," + OneSection + "}");
        Assert.True(SettingsStore.Load(bad, Work).IsFirstStart);
        Assert.True(File.Exists(bad.SettingsBad));
    }

    [Test]
    public void R037_SettingsWindowFit()
    {
        Assert.Near(1500, SettingsWindowRules.FitTo(2000, 760, 1500));
        Assert.Near(900, SettingsWindowRules.FitTo(900, 760, 1500));
        Assert.Near(760, SettingsWindowRules.FitTo(900, 760, 700));   // a small screen: never below the minimum
        Assert.Near(SettingsWindowRules.DefaultWidth, SettingsWindowRules.ClampWidth(double.NaN));
        Assert.Near(SettingsWindowRules.MinHeight, SettingsWindowRules.ClampHeight(0));
        Assert.True(SettingsWindowRules.DefaultWidth >= SettingsWindowRules.MinWidth && SettingsWindowRules.DefaultHeight >= SettingsWindowRules.MinHeight, "the default size is allowed");
    }

    private static void AddEntry(ZipArchive z, string name, byte[] bytes)
    {
        var e = z.CreateEntry(name);
        using var s = e.Open();
        s.Write(bytes, 0, bytes.Length);
    }

    [Test]
    public void S002_ZipImport()
    {
        string tempRoot = TestRoot.Temp();
        var p = new AppPaths(Path.Combine(tempRoot, "app"));
        var store = new PresetStore(p);
        byte[] good = Encoding.UTF8.GetBytes("{\"version\":1,\"sectionHeight\":80," + OneSection + "}");
        string zipPath = Path.Combine(tempRoot, "backup.zip");
        using (var z = ZipFile.Open(zipPath, ZipArchiveMode.Create))
        {
            AddEntry(z, "presets/Good.json", good);
            AddEntry(z, "settings.json", good);
            AddEntry(z, "..\\x.json", good);
            AddEntry(z, "presets/../y.json", good);
            AddEntry(z, "presets/a/b/c.json", good);
            AddEntry(z, "presets/Big.json", new byte[2 * 1024 * 1024]);
        }
        var r = store.Import(zipPath);
        Assert.Equal(null, r.Error);
        Assert.SeqEqual(new[] { "Good" }, r.Imported);
        Assert.Equal(4, r.Skipped);
        Assert.True(Directory.GetFiles(tempRoot, "x.json", SearchOption.AllDirectories).Length == 0, "x.json written");
        Assert.True(Directory.GetFiles(tempRoot, "y.json", SearchOption.AllDirectories).Length == 0, "y.json written");
        Assert.True(!File.Exists(p.SettingsFile), "settings.json must be ignored");
        Assert.SeqEqual(new[] { "Good" }, store.Names());

        string many = Path.Combine(tempRoot, "many.zip");
        using (var z = ZipFile.Open(many, ZipArchiveMode.Create))
            for (int i = 0; i < 101; i++) AddEntry(z, "presets/p" + i + ".json", good);
        var r2 = store.Import(many);
        Assert.Equal("Invalid zip file", r2.Error);
        Assert.Equal(0, r2.Imported.Count);

        string notZip = Path.Combine(tempRoot, "bad.zip");
        File.WriteAllText(notZip, "this is not a zip");
        Assert.Equal("Invalid zip file", store.Import(notZip).Error);

        // 40 entries of 40 KB each: declared total above 1 MB is refused as a whole
        string heavy = Path.Combine(tempRoot, "heavy.zip");
        string pad = "{\"version\":1,\"pad\":\"" + new string('x', 40 * 1024) + "\",\"sectionHeight\":80," + OneSection + "}";
        using (var z = ZipFile.Open(heavy, ZipArchiveMode.Create))
            for (int i = 0; i < 40; i++) AddEntry(z, "presets/h" + i + ".json", Encoding.UTF8.GetBytes(pad));
        Assert.Equal("Invalid zip file", store.Import(heavy).Error);
    }
}
