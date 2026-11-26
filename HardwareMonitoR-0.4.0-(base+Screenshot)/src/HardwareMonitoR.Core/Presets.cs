using System.IO.Compression;
using System.Text.Json;

namespace HardwareMonitoR.Core;

public record Preset(List<SectionConfig> Sections);

public record ImportResult(IReadOnlyList<string> Imported, int Skipped, string? Error);

// Presets are small JSON files in data\presets: {"version":2,"sections":[...]}. Version 1 files (one "sectionHeight" for all
// sections) are still read; the height becomes the height of each section.
public class PresetStore
{
    public const string BadName = "Invalid preset name";
    public const string BadFile = "Invalid preset file";
    public const string BadZip = "Invalid zip file";
    public const string ExportFailed = "Could not write the preset file";

    private const int MaxFileBytes = 65536;
    private const int MaxZipEntries = 100;
    private const long MaxZipBytes = 1024 * 1024;

    private static readonly string[] Reserved =
    {
        "CON", "PRN", "AUX", "NUL", "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    private readonly AppPaths _paths;

    public PresetStore(AppPaths paths) => _paths = paths;

    // 1 to 40 of ASCII letters, digits, space, hyphen, underscore. Names Windows reserves for devices are refused too.
    public static bool NameOk(string? name)
    {
        if (string.IsNullOrEmpty(name) || name.Length > 40) return false;
        foreach (char c in name)
        {
            bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == ' ' || c == '_' || c == '-';
            if (!ok) return false;
        }
        string t = name.Trim();
        if (t.Length == 0) return false;
        foreach (string r in Reserved)
            if (string.Equals(t, r, StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private string FileFor(string name) => Path.Combine(_paths.PresetsDir, name + ".json");

    public IReadOnlyList<string> Names()
    {
        var list = new List<string>();
        try
        {
            if (!Directory.Exists(_paths.PresetsDir)) return list;
            foreach (string f in Directory.GetFiles(_paths.PresetsDir, "*.json"))
            {
                string n = Path.GetFileNameWithoutExtension(f);
                if (NameOk(n)) list.Add(n);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // an unreadable folder lists nothing
        }
        list.Sort(StringComparer.OrdinalIgnoreCase);
        return list;
    }

    public string? Save(string name, Preset preset)
    {
        if (!NameOk(name)) return BadName;
        if (!Valid(preset)) return BadFile;
        try
        {
            Directory.CreateDirectory(_paths.PresetsDir);
            string file = FileFor(name);
            string tmp = file + ".tmp";
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
            using (var w = new Utf8JsonWriter(fs, new JsonWriterOptions { Indented = true }))
            {
                w.WriteStartObject();
                w.WriteNumber("version", 2);
                LayoutJson.Write(w, preset.Sections);
                w.WriteEndObject();
            }
            File.Move(tmp, file, true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return ExportFailed;
        }
    }

    public Preset? Load(string name, out string? error)
    {
        error = null;
        if (!NameOk(name)) { error = BadName; return null; }
        string file = FileFor(name);
        try
        {
            if (!File.Exists(file) || new FileInfo(file).Length > MaxFileBytes) { error = BadFile; return null; }
            var p = Parse(File.ReadAllBytes(file));
            if (p == null) error = BadFile;
            return p;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = BadFile;
            return null;
        }
    }

    public bool Delete(string name)
    {
        if (!NameOk(name)) return false;
        try
        {
            string file = FileFor(name);
            if (!File.Exists(file)) return false;
            File.Delete(file);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public string? Export(string name, string destPath)
    {
        if (!NameOk(name)) return BadName;
        try
        {
            if (string.IsNullOrWhiteSpace(destPath)) return ExportFailed;
            string src = FileFor(name);
            if (!File.Exists(src)) return BadFile;
            string dest = Path.GetFullPath(destPath.Trim());
            if (!dest.EndsWith(".json", StringComparison.OrdinalIgnoreCase)) return ExportFailed;
            File.Copy(src, dest, true);
            return null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return ExportFailed;
        }
    }

    public ImportResult Import(string path)
    {
        var none = new List<string>();
        try
        {
            if (string.IsNullOrWhiteSpace(path)) return new ImportResult(none, 0, BadFile);
            string full = Path.GetFullPath(path.Trim());
            string ext = Path.GetExtension(full);
            if (string.Equals(ext, ".json", StringComparison.OrdinalIgnoreCase)) return ImportJson(full);
            if (string.Equals(ext, ".zip", StringComparison.OrdinalIgnoreCase)) return ImportZip(full);
            return new ImportResult(none, 0, BadFile);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return new ImportResult(none, 0, BadFile);
        }
    }

    private ImportResult ImportJson(string full)
    {
        var none = new List<string>();
        string name = Path.GetFileNameWithoutExtension(full);
        if (!NameOk(name)) return new ImportResult(none, 0, BadName);
        if (!File.Exists(full) || new FileInfo(full).Length > MaxFileBytes) return new ImportResult(none, 0, BadFile);
        var preset = Parse(File.ReadAllBytes(full));
        if (preset == null) return new ImportResult(none, 0, BadFile);
        string? err = Save(name, preset);
        return err != null ? new ImportResult(none, 0, err) : new ImportResult(new List<string> { name }, 0, null);
    }

    private ImportResult ImportZip(string full)
    {
        var none = new List<string>();
        var imported = new List<string>();
        int skipped = 0;
        if (!File.Exists(full)) return new ImportResult(none, 0, BadZip);
        ZipArchive zip;
        try { zip = ZipFile.OpenRead(full); }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return new ImportResult(none, 0, BadZip);
        }
        using (zip)
        {
            if (zip.Entries.Count > MaxZipEntries) return new ImportResult(none, 0, BadZip);
            // Entries over 64 KB are skipped one by one; the 1 MB limit is on what would be read (CD-003).
            long declared = 0;
            foreach (var e in zip.Entries)
                if (e.Length <= MaxFileBytes) declared += e.Length;
            if (declared > MaxZipBytes) return new ImportResult(none, 0, BadZip);

            foreach (var e in zip.Entries)
            {
                string entryName = e.FullName.Replace('\\', '/');
                if (entryName == "settings.json") continue;
                string? preset = PresetNameOf(entryName);
                if (preset == null || e.Length > MaxFileBytes) { skipped++; continue; }
                byte[]? bytes = ReadBounded(e);
                var p = bytes == null ? null : Parse(bytes);
                if (p == null || Save(preset, p) != null) { skipped++; continue; }
                imported.Add(preset);
            }
        }
        return new ImportResult(imported, skipped, null);
    }

    // "presets/NAME.json" with a valid NAME gives NAME; anything else gives null.
    private static string? PresetNameOf(string entryName)
    {
        const string prefix = "presets/";
        const string suffix = ".json";
        if (!entryName.StartsWith(prefix, StringComparison.Ordinal) || !entryName.EndsWith(suffix, StringComparison.Ordinal)) return null;
        if (entryName.Length <= prefix.Length + suffix.Length) return null;
        string name = entryName.Substring(prefix.Length, entryName.Length - prefix.Length - suffix.Length);
        return NameOk(name) ? name : null;
    }

    // Reads an entry but never more than the file limit, whatever size the zip header claims.
    private static byte[]? ReadBounded(ZipArchiveEntry e)
    {
        try
        {
            using var s = e.Open();
            using var ms = new MemoryStream();
            var buf = new byte[8192];
            int n;
            while ((n = s.Read(buf, 0, buf.Length)) > 0)
            {
                ms.Write(buf, 0, n);
                if (ms.Length > MaxFileBytes) return null;
            }
            return ms.ToArray();
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return null;
        }
    }

    private static bool Valid(Preset p) =>
        p.Sections.Count >= 1 && p.Sections.Count <= LayoutRules.MaxSections
        && p.Sections.All(s => s.Lines.Count <= LayoutRules.MaxLines
            && s.Height >= LayoutRules.MinHeight && s.Height <= LayoutRules.MaxHeight
            && s.Lines.All(l => Catalog.IdOk(l.Id) && Palette.IsLineColor(l.Color))
            && LayoutRules.SectionNameOk(s.Name)
            && (s.Unit == "auto" || s.Unit == "MB" || s.Unit == "GB")
            && (!s.FixedScale.HasValue || (s.FixedScale.Value > 0 && s.FixedScale.Value <= 1e12)));

    private static Preset? Parse(byte[] bytes)
    {
        try
        {
            if (bytes.Length > MaxFileBytes) return null;
            var opts = new JsonDocumentOptions { MaxDepth = 8, CommentHandling = JsonCommentHandling.Disallow, AllowTrailingCommas = false };
            using var doc = JsonDocument.Parse(bytes, opts);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return null;
            if (!root.TryGetProperty("version", out var ver) || ver.ValueKind != JsonValueKind.Number || !ver.TryGetInt32(out int v) || (v != 1 && v != 2)) return null;
            int height = LayoutRules.DefaultHeight;
            if (v == 1)
            {
                if (!root.TryGetProperty("sectionHeight", out var h) || !LayoutJson.ReadHeight(h, out height)) return null;
            }
            if (!root.TryGetProperty("sections", out var secs) || !LayoutJson.ReadSections(secs, height, out var sections)) return null;
            return new Preset(sections);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return null;
        }
    }
}
