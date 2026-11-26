using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class ScreenshotTests
{
    private static readonly RectD Work = new(0, 0, 1920, 1040);

    private const string OneSection = "\"sections\":[{\"scale\":\"auto\",\"unit\":\"auto\",\"lines\":[{\"id\":\"net.down\",\"color\":\"#FF9F43\"}]}]";

    private static AppPaths Fresh()
    {
        var p = new AppPaths(TestRoot.Temp());
        Directory.CreateDirectory(p.Data);
        return p;
    }

    [Test]
    public void R040_FileNameAndUniquePath()
    {
        Assert.Equal("screenshot_20261112_093507.png", ScreenshotRules.FileName(new DateTime(2026, 11, 12, 9, 35, 7)));
        Assert.Equal("screenshot_20260102_235959.png", ScreenshotRules.FileName(new DateTime(2026, 1, 2, 23, 59, 59)));

        string folder = Path.Combine("x", "y");
        var taken = new HashSet<string>(StringComparer.Ordinal);
        string first = ScreenshotRules.UniquePath(folder, "a.png", taken.Contains);
        Assert.Equal(Path.Combine(folder, "a.png"), first);
        taken.Add(first);
        string second = ScreenshotRules.UniquePath(folder, "a.png", taken.Contains);
        Assert.Equal(Path.Combine(folder, "a_2.png"), second);
        taken.Add(second);
        Assert.Equal(Path.Combine(folder, "a_3.png"), ScreenshotRules.UniquePath(folder, "a.png", taken.Contains));
        // an existing name is never handed out
        Assert.Throws<IOException>(() => ScreenshotRules.UniquePath(folder, "a.png", _ => true));
    }

    [Test]
    public void R041_EnsurePngAndFolderText()
    {
        Assert.Equal("a.png", ScreenshotRules.EnsurePng("a"));
        Assert.Equal("a.PNG", ScreenshotRules.EnsurePng("a.PNG"));
        Assert.Equal("a.jpg.png", ScreenshotRules.EnsurePng("a.jpg"));
        Assert.Equal(Path.Combine("d", "shot.png"), ScreenshotRules.EnsurePng(Path.Combine("d", "shot.png")));

        Assert.True(ScreenshotRules.IsFolderText(""));
        Assert.True(ScreenshotRules.IsFolderText("C:\\Users\\me\\Pictures"));
        Assert.True(!ScreenshotRules.IsFolderText(null));
        Assert.True(!ScreenshotRules.IsFolderText("a|b"));
        Assert.True(!ScreenshotRules.IsFolderText("a?b"));
        Assert.True(!ScreenshotRules.IsFolderText("a*b"));
        Assert.True(!ScreenshotRules.IsFolderText("a\tb"));
        Assert.True(ScreenshotRules.IsFolderText(new string('x', ScreenshotRules.MaxFolderLength)));
        Assert.True(!ScreenshotRules.IsFolderText(new string('x', ScreenshotRules.MaxFolderLength + 1)));
    }

    [Test]
    public void R042_NormalizeClipUsable()
    {
        Assert.Equal(new RectD(5, 8, 5, 12), ScreenshotRules.Normalize(10, 20, 5, 8));
        Assert.Equal(new RectD(5, 8, 5, 12), ScreenshotRules.Normalize(5, 8, 10, 20));

        var bounds = new RectD(0, 0, 100, 100);
        Assert.Equal<RectD?>(new RectD(0, 0, 20, 20), ScreenshotRules.Clip(new RectD(-10, -10, 30, 30), bounds));
        Assert.Equal<RectD?>(new RectD(50, 50, 50, 50), ScreenshotRules.Clip(new RectD(50, 50, 500, 500), bounds));
        Assert.True(ScreenshotRules.Clip(new RectD(200, 0, 10, 10), bounds) == null);
        Assert.True(ScreenshotRules.Clip(new RectD(100, 0, 10, 10), bounds) == null, "touching edges leave nothing");

        Assert.True(!ScreenshotRules.IsUsable(new RectD(0, 0, 3, 50)));
        Assert.True(!ScreenshotRules.IsUsable(new RectD(0, 0, 50, 3)));
        Assert.True(ScreenshotRules.IsUsable(new RectD(0, 0, 4, 4)));
    }

    [Test]
    public void R043_IndexAtAndHitEdge()
    {
        var rects = new[] { new RectD(0, 0, 50, 50), new RectD(0, 0, 100, 100) };
        Assert.Equal(0, ScreenshotRules.IndexAt(10, 10, rects));   // the front window wins
        Assert.Equal(1, ScreenshotRules.IndexAt(60, 60, rects));
        Assert.Equal(-1, ScreenshotRules.IndexAt(100, 100, rects)); // right and bottom edges are outside
        Assert.Equal(-1, ScreenshotRules.IndexAt(-1, 5, rects));
        Assert.Equal(-1, ScreenshotRules.IndexAt(5, 5, new List<RectD>()));

        var r = new RectD(100, 100, 200, 100);
        Assert.Equal<Edge?>(Edge.TopLeft, ScreenshotRules.HitEdge(r, 100, 100, 6));
        Assert.Equal<Edge?>(Edge.BottomRight, ScreenshotRules.HitEdge(r, 300, 200, 6));
        Assert.Equal<Edge?>(Edge.TopRight, ScreenshotRules.HitEdge(r, 302, 98, 6));
        Assert.Equal<Edge?>(Edge.BottomLeft, ScreenshotRules.HitEdge(r, 100, 200, 6));
        Assert.Equal<Edge?>(Edge.Left, ScreenshotRules.HitEdge(r, 100, 150, 6));
        Assert.Equal<Edge?>(Edge.Left, ScreenshotRules.HitEdge(r, 95, 150, 6));    // just outside still counts
        Assert.Equal<Edge?>(Edge.Right, ScreenshotRules.HitEdge(r, 304, 150, 6));
        Assert.Equal<Edge?>(Edge.Top, ScreenshotRules.HitEdge(r, 200, 100, 6));
        Assert.Equal<Edge?>(Edge.Bottom, ScreenshotRules.HitEdge(r, 200, 203, 6));
        Assert.True(ScreenshotRules.HitEdge(r, 200, 150, 6) == null, "the middle is not a handle");
        Assert.True(ScreenshotRules.HitEdge(r, 90, 150, 6) == null, "too far outside");
    }

    [Test]
    public void R044_ResizeMoveToPixels()
    {
        var bounds = new RectD(0, 0, 1000, 800);
        var r = new RectD(100, 100, 200, 100);
        Assert.Equal(new RectD(100, 100, 400, 100), ScreenshotRules.Resize(r, Edge.Right, 500, 0, bounds));
        Assert.Equal(new RectD(100, 100, 4, 100), ScreenshotRules.Resize(r, Edge.Right, 90, 0, bounds));    // never under the minimum
        Assert.Equal(new RectD(0, 0, 300, 200), ScreenshotRules.Resize(r, Edge.TopLeft, -50, -50, bounds));  // never outside
        Assert.Equal(new RectD(100, 100, 200, 700), ScreenshotRules.Resize(r, Edge.Bottom, 5000, 5000, bounds));
        Assert.Equal(new RectD(296, 100, 4, 100), ScreenshotRules.Resize(r, Edge.Left, 999, 0, bounds));

        Assert.Equal(new RectD(150, 130, 200, 100), ScreenshotRules.Move(r, 50, 30, bounds));
        Assert.Equal(new RectD(800, 0, 200, 100), ScreenshotRules.Move(r, 5000, -5000, bounds));
        Assert.Equal(new RectD(0, 700, 200, 100), ScreenshotRules.Move(r, -5000, 5000, bounds));

        Assert.Equal((10, 21, 101, 50), ScreenshotRules.ToPixels(new RectD(10.4, 20.6, 100.2, 50.3), 1000, 800));
        Assert.Equal((0, 0, 100, 80), ScreenshotRules.ToPixels(new RectD(-5, -5, 2000, 2000), 100, 80));
        Assert.Equal((100, 80, 0, 0), ScreenshotRules.ToPixels(new RectD(500, 500, 10, 10), 100, 80));
    }

    [Test]
    public void R045_HotkeyParse()
    {
        Hotkey? hk;
        Assert.True(Hotkey.TryParse("Alt+S", out hk));
        Assert.True(hk.HasValue);
        Assert.True(hk!.Value.Alt && !hk.Value.Ctrl && !hk.Value.Shift);
        Assert.Equal("S", hk.Value.Key);
        Assert.Equal(1u, hk.Value.Modifiers);
        Assert.Equal((uint)'S', hk.Value.VirtualKey);
        Assert.Equal("Alt+S", hk.Value.ToString());

        Assert.True(Hotkey.TryParse(" ctrl + alt + f5 ", out hk));
        Assert.Equal("Ctrl+Alt+F5", hk!.Value.ToString());
        Assert.Equal(3u, hk.Value.Modifiers);
        Assert.Equal(0x74u, hk.Value.VirtualKey);

        Assert.Equal("Ctrl+Alt+Shift+9", Hotkey.Normalize("shift+ctrl+alt+9"));
        Assert.Equal(0x39u, new Hotkey(false, true, false, "9").VirtualKey);
        Assert.Equal(7u, new Hotkey(true, true, true, "A").Modifiers);
        Assert.Equal(0x7Bu, new Hotkey(false, true, false, "F12").VirtualKey);

        Assert.True(Hotkey.TryParse("Off", out hk));
        Assert.True(!hk.HasValue);
        Assert.True(Hotkey.TryParse(" off ", out hk));
        Assert.Equal("Off", Hotkey.Normalize("OFF"));
        Assert.Equal("Alt+S", Hotkey.Normalize("alt+s"));

        foreach (string bad in new[] { "S", "F5", "Alt", "Alt+", "+S", "Alt+Alt+S", "Win+S", "Alt+F13", "Alt+F0", "Alt+F01", "Alt+SS", "Alt+;", "Alt+S+D", "", "  ", "Ctrl++" })
            Assert.True(!Hotkey.TryParse(bad, out _), "must be refused: \"" + bad + "\"");
        Assert.True(!Hotkey.TryParse(null, out _));
        Assert.True(Hotkey.Normalize("Alt+?") == null);
    }

    [Test]
    public void R046_ScreenshotSettingsRoundTrip()
    {
        var defaults = Settings.Defaults(Work);
        Assert.Equal("Alt+S", defaults.ScreenshotHotkey);
        Assert.Equal("", defaults.ScreenshotFolder);
        Assert.Equal("", defaults.ScreenshotLastFolder);

        var sec = new SectionConfig { Height = 100 };
        LayoutRules.AddLine(sec, "net.down");
        var p = Fresh();
        var s = Settings.Defaults(Work);
        s.Sections = new List<SectionConfig> { sec };
        SettingsStore.Save(p, s);
        string plain = File.ReadAllText(p.SettingsFile);
        Assert.True(plain.Contains("screenshotHotkey"), "the hotkey is always written");
        Assert.True(!plain.Contains("screenshotFolder"), "an empty folder is not written");
        Assert.True(!plain.Contains("screenshotLastFolder"), "no last folder, nothing written");
        Assert.True(!plain.Contains("HideWidget"), "the screen is always copied as it is: no such setting");
        Assert.Equal("Alt+S", SettingsStore.Load(p, Work).ScreenshotHotkey);

        s.ScreenshotHotkey = "Ctrl+Shift+F9";
        s.ScreenshotFolder = "D:\\Shots";
        s.ScreenshotLastFolder = "E:\\Last";
        SettingsStore.Save(p, s);
        var back = SettingsStore.Load(p, Work);
        Assert.True(!back.IsFirstStart);
        Assert.Equal("Ctrl+Shift+F9", back.ScreenshotHotkey);
        Assert.Equal("D:\\Shots", back.ScreenshotFolder);
        Assert.Equal("E:\\Last", back.ScreenshotLastFolder);

        s.ScreenshotHotkey = "Off";
        SettingsStore.Save(p, s);
        Assert.Equal("Off", SettingsStore.Load(p, Work).ScreenshotHotkey);
    }

    [Test]
    public void R047_ScreenshotSettingsOldAndInvalidFiles()
    {
        // A file from before the feature has none of the keys: the defaults apply and nothing is rejected.
        var old = Fresh();
        File.WriteAllText(old.SettingsFile, "{" + OneSection + "}");
        var loaded = SettingsStore.Load(old, Work);
        Assert.True(!loaded.IsFirstStart);
        Assert.Equal("Alt+S", loaded.ScreenshotHotkey);
        Assert.Equal("", loaded.ScreenshotFolder);

        // A typed hotkey is read in any case and stored in its canonical form.
        var lower = Fresh();
        File.WriteAllText(lower.SettingsFile, "{\"screenshotHotkey\":\"alt+q\"," + OneSection + "}");
        Assert.Equal("Alt+Q", SettingsStore.Load(lower, Work).ScreenshotHotkey);

        foreach (string bad in new[]
        {
            "\"screenshotHotkey\":\"S\"",            // no modifier
            "\"screenshotHotkey\":5",
            "\"screenshotFolder\":\"a|b\"",
            "\"screenshotFolder\":7",
            "\"screenshotLastFolder\":\"a?b\"",
        })
        {
            var p = Fresh();
            File.WriteAllText(p.SettingsFile, "{" + bad + "," + OneSection + "}");
            var s = SettingsStore.Load(p, Work);
            Assert.True(s.IsFirstStart, bad + ": IsFirstStart");
            Assert.True(File.Exists(p.SettingsBad), bad + ": .bad exists");
        }

        // An unknown key (for example from a newer version) is ignored.
        var extra = Fresh();
        File.WriteAllText(extra.SettingsFile, "{\"screenshotHideWidget\":true," + OneSection + "}");
        Assert.True(!SettingsStore.Load(extra, Work).IsFirstStart);
    }

    [Test]
    public void R048_RightClickAndEscCancel()
    {
        // The overlay is a window and cannot run here; the source must keep both ways out of it.
        string text = StaticScanTests.Read("src/HardwareMonitoR.App/Ui/CaptureWindow.cs");
        Assert.True(text.Contains("OnPreviewMouseRightButtonUp"), "a right click cancels the screenshot");
        Assert.True(text.Contains("Key.Escape"), "Esc cancels the screenshot");
        Assert.True(text.Contains("private void Cancel()"), "both go through Cancel");
        string settings = StaticScanTests.Read("src/HardwareMonitoR.Core/Settings.cs");
        Assert.True(!settings.Contains("HideWidget"), "the widget is never hidden for a screenshot");
        string service = StaticScanTests.Read("src/HardwareMonitoR.App/Ui/ScreenshotService.cs");
        Assert.True(!service.Contains("Opacity") && !service.Contains(".Hide("), "nothing is hidden before the copy");
    }

    [Test]
    public void R049_ScreenshotNeverTouchesTheSystem()
    {
        // Capture code only reads the screen: no registry, task, service or network use in the new files.
        foreach (string rel in new[]
        {
            "src/HardwareMonitoR.App/Platform/ScreenCapture.cs",
            "src/HardwareMonitoR.App/Ui/CaptureWindow.cs",
            "src/HardwareMonitoR.App/Ui/ScreenshotService.cs",
            "src/HardwareMonitoR.App/Ui/ScreenshotSettingsDialog.cs",
        })
        {
            string text = StaticScanTests.Read(rel);
            foreach (string bad in new[] { "Registry", "schtasks", "ServiceController", "Process.Start" })
                Assert.True(!text.Contains(bad), rel + " uses " + bad);
        }
    }
}
