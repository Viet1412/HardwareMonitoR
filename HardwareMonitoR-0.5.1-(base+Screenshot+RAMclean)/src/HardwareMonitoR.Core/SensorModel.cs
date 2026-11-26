namespace HardwareMonitoR.Core;

public enum SensorKind { Percent, Celsius, Megahertz, Megabytes, BytesPerSec, Milliseconds, Watts, Rpm, Volts }

public record SensorInfo(string Id, string Category, string Name, SensorKind Kind, bool Available, string? Reason);

public interface ISensorSource
{
    IReadOnlyList<SensorInfo> Probe();
    IReadOnlyDictionary<string, double?> Read(IReadOnlyCollection<string> ids);
}

public static class Catalog
{
    public static readonly string[] Categories =
        { "CPU", "Memory", "GPU", "Disk", "Network", "Temperatures", "Power and fans", "Other" };

    // Sensors by category in the fixed category order; empty categories are left out; input order is kept.
    // A category that is not in the list is shown under "Other".
    public static IReadOnlyList<KeyValuePair<string, IReadOnlyList<SensorInfo>>> Group(IEnumerable<SensorInfo> sensors)
    {
        var buckets = new Dictionary<string, List<SensorInfo>>();
        foreach (string c in Categories) buckets[c] = new List<SensorInfo>();
        foreach (var s in sensors)
        {
            string cat = buckets.ContainsKey(s.Category) ? s.Category : "Other";
            buckets[cat].Add(s);
        }
        var result = new List<KeyValuePair<string, IReadOnlyList<SensorInfo>>>();
        foreach (string c in Categories)
            if (buckets[c].Count > 0)
                result.Add(new KeyValuePair<string, IReadOnlyList<SensorInfo>>(c, buckets[c]));
        return result;
    }

    // The first reason given by an unavailable sensor, or "".
    public static string StatusText(IEnumerable<SensorInfo> sensors)
    {
        foreach (var s in sensors)
            if (!s.Available && !string.IsNullOrEmpty(s.Reason)) return s.Reason!;
        return "";
    }

    // Sensor ids are stored in files and must stay plain: [A-Za-z0-9._/-]{1,80}
    public static bool IdOk(string? id)
    {
        if (string.IsNullOrEmpty(id) || id.Length > 80) return false;
        foreach (char c in id)
        {
            bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_' || c == '/' || c == '-';
            if (!ok) return false;
        }
        return true;
    }
}
