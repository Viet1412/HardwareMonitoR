using System.Globalization;
using System.Net;
using System.Text.Json;

namespace HardwareMonitoR.Core;

public class AppPaths
{
    public AppPaths(string root)
    {
        Root = root;
        Data = Path.Combine(root, "data");
        SettingsFile = Path.Combine(Data, "settings.json");
        SettingsBad = Path.Combine(Data, "settings.json.bad");
        LedgerFile = Path.Combine(Data, "footprint-ledger.json");
        LogsDir = Path.Combine(Data, "logs");
        BinDir = Path.Combine(root, "bin");
        PresetsDir = Path.Combine(Data, "presets");
        MarkerFile = Path.Combine(root, "app-root.marker");
    }

    public string Root { get; }
    public string Data { get; }
    public string SettingsFile { get; }
    public string SettingsBad { get; }
    public string LedgerFile { get; }
    public string LogsDir { get; }
    public string BinDir { get; }
    public string PresetsDir { get; }
    public string MarkerFile { get; }
}

// The size of the settings window in DIP. Only the size is remembered; the window position never is.
public static class SettingsWindowRules
{
    public const double DefaultWidth = 820;
    public const double DefaultHeight = 588;   // 560 for the panels plus the 28 DIP title bar
    public const double MinWidth = 760;
    public const double MinHeight = 420;
    public const double MaxSize = 4000;

    public static double ClampWidth(double w) => double.IsNaN(w) ? DefaultWidth : Math.Min(MaxSize, Math.Max(MinWidth, w));

    public static double ClampHeight(double h) => double.IsNaN(h) ? DefaultHeight : Math.Min(MaxSize, Math.Max(MinHeight, h));

    // The size to open with: the wanted size held to the room on the screen, but never below the minimum.
    public static double FitTo(double size, double min, double room) => Math.Max(min, Math.Min(size, room));
}

public class Settings
{
    public double Left { get; set; }
    public double Top { get; set; }
    public double Width { get; set; }
    // The width of the number column set by dragging its line, MinColumnWidth to MaxColumnWidth; null = automatic.
    public double? ColumnWidth { get; set; }
    // The size of the settings window, set by resizing it; null = the default size.
    public double? SettingsWidth { get; set; }
    public double? SettingsHeight { get; set; }
    public int Opacity { get; set; }
    public int PollMs { get; set; }
    public List<SectionConfig> Sections { get; set; } = new();
    // Not stored: true when settings.json was missing or invalid, so the default layout is built from the catalog.
    public bool IsFirstStart { get; set; }
    public bool Locked { get; set; }
    public bool Hidden { get; set; }
    public bool KeepAtBottom { get; set; }
    public bool Autostart { get; set; }
    public bool DebugLog { get; set; }
    public string PingSource { get; set; } = "active";
    public string PingTarget { get; set; } = "1.1.1.1";
    // Screenshot: the global hotkey ("Alt+S", "Ctrl+Alt+F5" or "Off"), the folder of the quick save ("" = Desktop),
    // and the folder the Save dialog opened in last ("" = none). The screen is always copied as it is, widget included.
    public string ScreenshotHotkey { get; set; } = "Alt+S";
    public string ScreenshotFolder { get; set; } = "";
    public string ScreenshotLastFolder { get; set; } = "";

    public static Settings Defaults(RectD primaryWorkArea) => new()
    {
        Width = HeightRules.DefaultWidth,
        IsFirstStart = true,
        Left = primaryWorkArea.Right - 20 - HeightRules.DefaultWidth,
        Top = primaryWorkArea.Top + 20,
        Opacity = 75,
        PollMs = 500,
        Locked = false, // a first start shows the widget unlocked, so it is easy to find; later starts lock it
        Hidden = false,
        PingSource = "active",
        PingTarget = "1.1.1.1",
        ScreenshotHotkey = "Alt+S",
        KeepAtBottom = true,
        Autostart = true,
        DebugLog = false,
    };

    public Settings Clone()
    {
        var c = (Settings)MemberwiseClone();
        c.Sections = Sections.Select(x => x.Clone()).ToList();
        return c;
    }
}

public static class SettingsStore
{
    private const int MaxBytes = 65536;

    public static Settings Load(AppPaths p, RectD primaryWorkArea)
    {
        var defaults = Settings.Defaults(primaryWorkArea);
        if (!File.Exists(p.SettingsFile)) return defaults; // IsFirstStart is true in the defaults
        try
        {
            var result = TryParse(p.SettingsFile, defaults);
            if (result != null) return result;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or InvalidOperationException or FormatException)
        {
            // fall through: treated as invalid
        }
        MoveToBad(p);
        return defaults;
    }

    private static void MoveToBad(AppPaths p)
    {
        try
        {
            if (File.Exists(p.SettingsBad)) File.Delete(p.SettingsBad);
            File.Move(p.SettingsFile, p.SettingsBad);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // cannot rename; defaults are still used
        }
    }

    private static Settings? TryParse(string file, Settings defaults)
    {
        if (new FileInfo(file).Length > MaxBytes) return null;
        byte[] bytes = File.ReadAllBytes(file);
        var opts = new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false };
        using var doc = JsonDocument.Parse(bytes, opts);
        var root = doc.RootElement;
        if (root.ValueKind != JsonValueKind.Object) return null;

        var s = defaults.Clone();
        s.IsFirstStart = false;
        bool sawSections = false;

        // Older files had one height for all sections; it is the height of any section with no "height" of its own.
        int legacyHeight = LayoutRules.DefaultHeight;
        if (root.TryGetProperty("sectionHeight", out var legacy) && !LayoutJson.ReadHeight(legacy, out legacyHeight)) return null;

        foreach (var prop in root.EnumerateObject())
        {
            var v = prop.Value;
            switch (prop.Name)
            {
                case "left": if (!Num(v, out double l) || Math.Abs(l) > 100000) return null; s.Left = l; break;
                case "top": if (!Num(v, out double t) || Math.Abs(t) > 100000) return null; s.Top = t; break;
                case "width": if (!Num(v, out double w)) return null; s.Width = w; break;
                case "columnWidth": if (!Num(v, out double cw)) return null; s.ColumnWidth = HeightRules.ClampColumn(cw); break;
                case "settingsWidth": if (!Num(v, out double sw)) return null; s.SettingsWidth = SettingsWindowRules.ClampWidth(sw); break;
                case "settingsHeight": if (!Num(v, out double sh)) return null; s.SettingsHeight = SettingsWindowRules.ClampHeight(sh); break;
                case "opacity":
                    if (!Num(v, out double o) || (o != 10 && o != 30 && o != 50 && o != 75 && o != 100)) return null;
                    s.Opacity = (int)o; break;
                case "pollMs":
                    if (!Num(v, out double pm) || (pm != 300 && pm != 500 && pm != 1000 && pm != 2000 && pm != 3000 && pm != 4000)) return null;
                    s.PollMs = (int)pm; break;
                case "sections":
                    if (!LayoutJson.ReadSections(v, legacyHeight, out var secs)) return null;
                    s.Sections = secs;
                    sawSections = true; break;
                case "locked": if (!Bool(v, out bool b1)) return null; s.Locked = b1; break;
                case "hidden": if (!Bool(v, out bool b2)) return null; s.Hidden = b2; break;
                case "keepAtBottom": if (!Bool(v, out bool b4)) return null; s.KeepAtBottom = b4; break;
                case "autostart": if (!Bool(v, out bool b5)) return null; s.Autostart = b5; break;
                case "debugLog": if (!Bool(v, out bool b6)) return null; s.DebugLog = b6; break;
                case "pingSource":
                    if (v.ValueKind != JsonValueKind.String) return null;
                    string? ps = v.GetString();
                    if (ps != "active" && ps != "icmp") return null;
                    s.PingSource = ps == "icmp" ? "icmp" : "active"; break;
                case "pingTarget":
                    if (v.ValueKind != JsonValueKind.String) return null;
                    string? pt = v.GetString();
                    if (pt == null || !IsIpLiteral(pt)) return null;
                    s.PingTarget = pt; break;
                case "screenshotHotkey":
                    if (v.ValueKind != JsonValueKind.String) return null;
                    string? shk = Hotkey.Normalize(v.GetString());
                    if (shk == null) return null;
                    s.ScreenshotHotkey = shk; break;
                case "screenshotFolder":
                    if (v.ValueKind != JsonValueKind.String) return null;
                    string? shf = v.GetString();
                    if (!ScreenshotRules.IsFolderText(shf)) return null;
                    s.ScreenshotFolder = shf; break;
                case "screenshotLastFolder":
                    if (v.ValueKind != JsonValueKind.String) return null;
                    string? shl = v.GetString();
                    if (!ScreenshotRules.IsFolderText(shl)) return null;
                    s.ScreenshotLastFolder = shl; break;
            }
        }
        if (!sawSections) return null;
        s.Width = HeightRules.ClampWidth(s.Width);
        return s;
    }

    private static bool Num(JsonElement v, out double d)
    {
        d = 0;
        if (v.ValueKind != JsonValueKind.Number) return false;
        return v.TryGetDouble(out d) && double.IsFinite(d);
    }

    private static bool Bool(JsonElement v, out bool b)
    {
        b = v.ValueKind == JsonValueKind.True;
        return v.ValueKind == JsonValueKind.True || v.ValueKind == JsonValueKind.False;
    }

    public static void Save(AppPaths p, Settings s)
    {
        // A settings file must hold at least one section. While the first-start layout is still being built
        // there is nothing worth saving, and writing a file the next start would reject is worse.
        if (s.Sections.Count == 0) return;
        Directory.CreateDirectory(p.Data);
        string tmp = p.SettingsFile + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true }))
        {
            w.WriteStartObject();
            w.WriteNumber("left", s.Left);
            w.WriteNumber("top", s.Top);
            w.WriteNumber("width", s.Width);
            if (s.ColumnWidth.HasValue) w.WriteNumber("columnWidth", s.ColumnWidth.Value);
            if (s.SettingsWidth.HasValue) w.WriteNumber("settingsWidth", s.SettingsWidth.Value);
            if (s.SettingsHeight.HasValue) w.WriteNumber("settingsHeight", s.SettingsHeight.Value);
            w.WriteNumber("opacity", s.Opacity);
            w.WriteNumber("pollMs", s.PollMs);
            w.WriteBoolean("locked", s.Locked);
            w.WriteBoolean("hidden", s.Hidden);
            w.WriteBoolean("keepAtBottom", s.KeepAtBottom);
            w.WriteBoolean("autostart", s.Autostart);
            w.WriteBoolean("debugLog", s.DebugLog);
            w.WriteString("pingSource", s.PingSource);
            w.WriteString("pingTarget", s.PingTarget);
            w.WriteString("screenshotHotkey", s.ScreenshotHotkey);
            if (s.ScreenshotFolder.Length > 0) w.WriteString("screenshotFolder", s.ScreenshotFolder);
            if (s.ScreenshotLastFolder.Length > 0) w.WriteString("screenshotLastFolder", s.ScreenshotLastFolder);
            LayoutJson.Write(w, s.Sections);
            w.WriteEndObject();
        }
        File.Move(tmp, p.SettingsFile, true);
    }

    public static bool IsIpLiteral(string s)
    {
        if (s == null || s.Length == 0 || s.Length > 45) return false;
        foreach (char c in s)
            if (char.IsWhiteSpace(c) || c == '%') return false;

        if (s.Contains(':'))
            return IPAddress.TryParse(s, out _);

        string[] parts = s.Split('.');
        if (parts.Length != 4) return false;
        foreach (var part in parts)
        {
            if (part.Length < 1 || part.Length > 3) return false;
            if (part.Length > 1 && part[0] == '0') return false;
            foreach (char c in part)
                if (c < '0' || c > '9') return false;
            if (int.Parse(part, CultureInfo.InvariantCulture) > 255) return false;
        }
        return IPAddress.TryParse(s, out _);
    }
}
