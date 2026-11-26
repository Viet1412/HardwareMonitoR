using System.Text.Json;

namespace HardwareMonitoR.Core;

public record LedgerEntry(string Kind, string Path, string Name, bool HadPrior, string? Prior);

public class Ledger
{
    private readonly AppPaths _paths;
    private readonly List<LedgerEntry> _entries = new();

    public Ledger(AppPaths p)
    {
        _paths = p;
        Load();
    }

    public IReadOnlyList<LedgerEntry> Entries => _entries;

    public bool Has(string kind, string name) =>
        _entries.Any(e => string.Equals(e.Kind, kind, StringComparison.Ordinal) && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));

    private void Load()
    {
        try
        {
            if (!File.Exists(_paths.LedgerFile)) return;
            var fi = new FileInfo(_paths.LedgerFile);
            if (fi.Length > 1024 * 1024) return;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(_paths.LedgerFile));
            if (doc.RootElement.ValueKind != JsonValueKind.Object) return;
            if (!doc.RootElement.TryGetProperty("entries", out var arr) || arr.ValueKind != JsonValueKind.Array) return;
            var loaded = new List<LedgerEntry>();
            foreach (var e in arr.EnumerateArray())
            {
                if (e.ValueKind != JsonValueKind.Object) return;
                string? kind = Str(e, "kind"), path = Str(e, "path"), name = Str(e, "name");
                if (kind == null || path == null || name == null) return;
                if (!e.TryGetProperty("hadPrior", out var hp) || (hp.ValueKind != JsonValueKind.True && hp.ValueKind != JsonValueKind.False)) return;
                string? prior = null;
                if (e.TryGetProperty("prior", out var pr) && pr.ValueKind == JsonValueKind.String) prior = pr.GetString();
                loaded.Add(new LedgerEntry(kind, path, name, hp.GetBoolean(), prior));
            }
            _entries.AddRange(loaded);
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException)
        {
            _entries.Clear();
        }
    }

    private static string? Str(JsonElement e, string key) =>
        e.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public void Record(LedgerEntry e)
    {
        _entries.Add(e);
        Save();
    }

    // Takes back entries whose change never happened (for example an install that failed). False when there were none.
    public bool Remove(string kind, string name)
    {
        int removed = _entries.RemoveAll(e =>
            string.Equals(e.Kind, kind, StringComparison.Ordinal) && string.Equals(e.Name, name, StringComparison.OrdinalIgnoreCase));
        if (removed == 0) return false;
        Save();
        return true;
    }

    private void Save()
    {
        Directory.CreateDirectory(_paths.Data);
        string tmp = _paths.LedgerFile + ".tmp";
        using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write, FileShare.None))
        using (var w = new Utf8JsonWriter(fs))
        {
            w.WriteStartObject();
            w.WriteNumber("version", 1);
            w.WriteStartArray("entries");
            foreach (var x in _entries)
            {
                w.WriteStartObject();
                w.WriteString("kind", x.Kind);
                w.WriteString("path", x.Path);
                w.WriteString("name", x.Name);
                w.WriteBoolean("hadPrior", x.HadPrior);
                if (x.Prior == null) w.WriteNull("prior"); else w.WriteString("prior", x.Prior);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        File.Move(tmp, _paths.LedgerFile, true);
    }
}
