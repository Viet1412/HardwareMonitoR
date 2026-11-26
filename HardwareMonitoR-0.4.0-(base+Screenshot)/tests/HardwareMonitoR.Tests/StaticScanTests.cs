using System.Text.RegularExpressions;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class StaticScanTests
{
    private static readonly string[] SkipDirs = { "bin", "obj", "sdk", "tmp", "data", ".git" };

    private static readonly HashSet<string> TextExt = new(StringComparer.OrdinalIgnoreCase)
    {
        ".cs", ".csproj", ".props", ".json", ".md", ".cmd", ".ps1", ".xml", ".manifest", ".marker", ".txt", ".config", ".targets", ".sln", ".editorconfig",
    };

    // All text files under the repo, skipping bin, obj, sdk, tmp and data folders (below the repo root).
    public static IEnumerable<string> Files(string? subFolder = null)
    {
        string root = TestRoot.RepoRoot();
        string start = subFolder == null ? root : Path.Combine(root, subFolder);
        if (!Directory.Exists(start)) yield break;
        var stack = new Stack<string>();
        stack.Push(start);
        while (stack.Count > 0)
        {
            string dir = stack.Pop();
            foreach (string d in Directory.GetDirectories(dir))
            {
                if (SkipDirs.Contains(Path.GetFileName(d), StringComparer.OrdinalIgnoreCase)) continue;
                stack.Push(d);
            }
            foreach (string f in Directory.GetFiles(dir))
            {
                string ext = Path.GetExtension(f);
                string name = Path.GetFileName(f);
                if (TextExt.Contains(ext) || name == "app-root.marker") yield return f;
            }
        }
    }

    public static string Rel(string path) => Path.GetRelativePath(TestRoot.RepoRoot(), path).Replace('\\', '/');

    public static string Read(string rel) => File.ReadAllText(Path.Combine(TestRoot.RepoRoot(), rel));

    [Test]
    public void VersionInOnePlace()
    {
        string props = Read("Directory.Build.props");
        string needle = "0.4" + ".0";
        Assert.Equal(1, Regex.Matches(props, Regex.Escape("<Version>" + needle + "</Version>")).Count);
        var hits = new List<string>();
        foreach (string sub in new[] { "src", "scripts", "tests" })
            foreach (string f in Files(sub))
                if (File.ReadAllText(f).Contains(needle)) hits.Add(Rel(f));
        string guide = Path.Combine(TestRoot.RepoRoot(), "user-guide.md");
        if (File.Exists(guide) && File.ReadAllText(guide).Contains(needle)) hits.Add("user-guide.md");
        Assert.True(hits.Count == 0, "Version text found in: " + string.Join(", ", hits));
    }

    [Test]
    public void WarningsStayInformational()
    {
        foreach (string f in Files())
            if (f.EndsWith(".csproj", StringComparison.OrdinalIgnoreCase))
                Assert.True(!File.ReadAllText(f).Contains("WarningsAsErrors"), Rel(f) + " sets WarningsAsErrors");
        string props = Read("Directory.Build.props");
        Assert.True(props.Contains("<TreatWarningsAsErrors>false</TreatWarningsAsErrors>"), "TreatWarningsAsErrors must be false");
        Assert.True(!props.Contains("NoWarn"), "NoWarn must not be used");
    }

    [Test]
    public void NoOldName()
    {
        string old = "net" + "meter";
        var hits = new List<string>();
        foreach (string f in Files())
        {
            string rel = Rel(f);
            if (rel.Contains(old, StringComparison.OrdinalIgnoreCase)) hits.Add(rel + " (path)");
            if (Path.GetFileName(f) == "AGENT.md")
            {
                foreach (string line in File.ReadAllLines(f))
                    if (line.Contains(old, StringComparison.OrdinalIgnoreCase) && !line.Contains("formerly", StringComparison.OrdinalIgnoreCase))
                        hits.Add(rel + " (line)");
                continue;
            }
            if (File.ReadAllText(f).Contains(old, StringComparison.OrdinalIgnoreCase)) hits.Add(rel);
        }
        Assert.True(hits.Count == 0, "Old name found in: " + string.Join(", ", hits));
    }

    [Test]
    public void U001_UninstallLedgerOnly()
    {
        string ps = Read("Uninstall.ps1");
        Assert.True(!ps.Contains("CurrentVersion" + "\\Run"), "Run key text found");
        Assert.Equal(1, Regex.Matches(ps, Regex.Escape("/delete")).Count);
        Assert.True(ps.Contains("-eq 'HardwareMonitoR'"), "task name guard missing");
    }

    [Test]
    public void D001_DriverInstallPiecesAgree()
    {
        // The elevated switch, the launcher, the uninstall guard and the ledger names must stay in step.
        string ps = Read("Uninstall.ps1");
        Assert.True(ps.Contains("-eq '" + Names.KindPackage + "'"), "Uninstall.ps1 must handle ledger kind " + Names.KindPackage);
        Assert.True(ps.Contains("-eq '" + Names.PawnIoId + "'"), "Uninstall.ps1 must guard the package name");
        Assert.True(ps.Contains("WingetExe"), "Uninstall.ps1 must take the winget program as a parameter");
        Assert.True(Read("src/HardwareMonitoR.App/Program.cs").Contains("--install-driver"), "Program.cs handles --install-driver");
        Assert.True(Read("scripts/install-task.ps1").Contains("--install-driver"), "install-task.ps1 passes --install-driver");
        Assert.True(Read("src/HardwareMonitoR.App/Platform/WindowsStores.cs").Contains("\"winget.exe\""), "winget runs only in WindowsStores.cs");
    }

    [Test]
    public void S004_LibraryOnlyInHardwareSensors()
    {
        string lib = "Libre" + "HardwareMonitor";
        foreach (string f in Files("src"))
        {
            string rel = Rel(f);
            if (rel.EndsWith("packages.lock.json")) continue; // written by restore, not source
            bool allowed = rel.EndsWith("Platform/HardwareSensors.cs") || rel.EndsWith("HardwareMonitoR.App.csproj");
            string text = File.ReadAllText(f);
            if (!allowed) Assert.True(!text.Contains(lib), rel + " mentions the sensor library");
            if (rel.EndsWith("Platform/HardwareSensors.cs"))
                foreach (string bad in new[] { "." + "Control", "Set" + "Software", "Set" + "Default" })
                    Assert.True(!text.Contains(bad), "HardwareSensors.cs must not use " + bad);
        }
        string proj = Read("src/HardwareMonitoR.App/HardwareMonitoR.App.csproj");
        Assert.Equal(1, Regex.Matches(proj, "<PackageReference").Count);
        string core = Read("src/HardwareMonitoR.Core/HardwareMonitoR.Core.csproj");
        Assert.True(!core.Contains("<PackageReference"), "Core has no packages");
    }

    [Test]
    public void S006_OnePackageReference()
    {
        string proj = Read("src/HardwareMonitoR.App/HardwareMonitoR.App.csproj");
        Assert.True(Regex.IsMatch(proj, "Version=\"\\[[0-9.]+\\]\""), "exact version pin");
        string lockFile = Path.Combine(TestRoot.RepoRoot(), "src", "HardwareMonitoR.App", "packages.lock.json");
        if (!File.Exists(lockFile)) Assert.Skip("packages.lock.json is written by the first restore on Windows");
        Assert.True(File.ReadAllText(lockFile).Contains("Libre" + "HardwareMonitorLib"));
    }

    [Test]
    public void S007_NoNetworkApis()
    {
        foreach (string f in Files("src"))
        {
            if (!f.EndsWith(".cs")) continue;
            string text = File.ReadAllText(f);
            foreach (string bad in new[] { "Http" + "Client", "Web" + "Client", "Tcp" + "Listener" })
                Assert.True(!text.Contains(bad), Rel(f) + " uses " + bad);
        }
    }

    [Test]
    public void NoLegacy()
    {
        string[] words = { "Chart" + "Scale", "Run" + "Value", "IRun" + "KeyStore", @"CurrentVersion\Run", "Ra" + "tio" };
        foreach (string f in Files("src"))
        {
            if (Rel(f).EndsWith("packages.lock.json")) continue;
            string text = File.ReadAllText(f);
            foreach (string w in words) Assert.True(!text.Contains(w), Rel(f) + " still has " + w);
        }
    }

    [Test]
    public void ColorsOnlyFromPalette()
    {
        var hex = new Regex("\"[^\"\\n]*#[0-9A-Fa-f]{6}[^\"\\n]*\"");
        foreach (string f in Files("src/HardwareMonitoR.App"))
        {
            if (!f.EndsWith(".cs")) continue;
            Assert.True(!hex.IsMatch(File.ReadAllText(f)), Rel(f) + " has a color literal");
        }
    }

    [Test]
    public void NoNativeDialogs()
    {
        // The one exception: the PNG Save dialog of the screenshot, in Platform/SaveDialog.cs and nowhere else.
        string[] words = { "Message" + "Box", "OpenFile" + "Dialog", "SaveFile" + "Dialog" };
        foreach (string f in Files("src/HardwareMonitoR.App"))
        {
            if (!f.EndsWith(".cs")) continue;
            string text = File.ReadAllText(f);
            bool saveDialogFile = Rel(f).EndsWith("Platform/SaveDialog.cs");
            foreach (string w in words)
            {
                if (saveDialogFile && w == words[2]) continue;
                Assert.True(!text.Contains(w), Rel(f) + " uses " + w);
            }
        }
        string dialog = Read("src/HardwareMonitoR.App/Platform/SaveDialog.cs");
        Assert.True(dialog.Contains(words[2]), "SaveDialog.cs must hold the Save dialog");
        Assert.True(!dialog.Contains(words[0]) && !dialog.Contains(words[1]), "SaveDialog.cs is for saving only");
    }

    [Test]
    public void UserGuide()
    {
        string text = Read("user-guide.md");
        int words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        Assert.True(words <= 1000, "user-guide.md has " + words + " words");
    }

    [Test]
    public void R034_SettingsWindowMovesButIsNotRemembered()
    {
        string text = Read("src/HardwareMonitoR.App/Ui/SettingsWindow.cs");
        Assert.True(text.Contains("DragMove"), "the settings window can be dragged");
        Assert.True(text.Contains("WindowStartupLocation.CenterScreen"), "it opens centered every time");
        foreach (string bad in new[] { "_settings.Left", "_settings.Top", "RestoreBounds", "SaveBounds" })
            Assert.True(!text.Contains(bad), "the settings window position must not be stored (" + bad + ")");
        string settings = Read("src/HardwareMonitoR.Core/Settings.cs");
        Assert.True(!settings.Contains("settingsLeft") && !settings.Contains("settingsTop"), "no stored position for the settings window");
    }

    [Test]
    public void R038_SettingsWindowResizesAndStaysCompact()
    {
        string text = Read("src/HardwareMonitoR.App/Ui/SettingsWindow.cs");
        Assert.True(text.Contains("ResizeMode.CanResize") && !text.Contains("ResizeMode.NoResize"), "the settings window can be resized");
        Assert.True(text.Contains("MinWidth = SettingsWindowRules.MinWidth") && text.Contains("MinHeight = SettingsWindowRules.MinHeight"), "it has a minimum size");
        Assert.True(text.Contains("SettingsWindowRules.FitTo") && text.Contains("RememberSize"), "the size is restored and remembered");
        Assert.True(text.Contains("Visibility.Collapsed"), "the message line takes no room while it is empty");
    }

    [Test]
    public void CleanScriptScope()
    {
        string text = Read("scripts/clean.cmd");
        string low = text.ToLowerInvariant();
        Assert.True(!low.Contains("da" + "ta"), "clean.cmd must not name the data folder");
        Assert.True(!low.Contains("un" + "install"), "clean.cmd must not name the uninstall files");
        Assert.True(text.Contains("app-root.marker"), "checks the root marker");
        Assert.True(text.Contains(@"bin\HardwareMonitoR.exe"), "checks the built app");
        var m = Regex.Match(text, "set \"LEFT=([^\"]*)\"");
        Assert.True(m.Success, "LEFT list");
        string[] want =
        {
            @"src\HardwareMonitoR.App\obj", @"src\HardwareMonitoR.App\bin", @"src\HardwareMonitoR.Core\obj",
            @"src\HardwareMonitoR.Core\bin", @"tests\HardwareMonitoR.Tests\obj", @"tests\HardwareMonitoR.Tests\bin",
        };
        Assert.SeqEqual(want, m.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        var t = Regex.Match(text, "set \"TOOLS=([^\"]*)\"");
        Assert.True(t.Success, "TOOLS list");
        Assert.SeqEqual(new[] { "sdk", "tmp" }, t.Groups[1].Value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
        Assert.True(!Regex.IsMatch(text, @"(rmdir|rd|del)[^\r\n]*%R%\\bin\b"), "no root bin deletion");
    }

    [Test]
    public void LaunchersShort()
    {
        foreach (string n in new[] { "Start.cmd", "Check.cmd", "Uninstall.cmd" })
            Assert.True(Read(n).Split('\n').Count(l => l.Trim().Length > 0) < 10, n + " is too long");
    }
}
