using System.Text;

namespace HardwareMonitoR.Core;

// Numbering of the GPUs that come from the Windows counters. The counters name an adapter only by its LUID, and Windows
// makes a new LUID for every adapter at every start, so numbering by LUID let "GPU 2" become another adapter after a
// restart. The adapter name (from Windows) does not change, so the numbering follows the name; the LUID only breaks ties.
public static class GpuOrder
{
    public const int MaxNameLength = 40;

    // Luid as in the counter instance name, for example "0x00000000_0x0000E7B5". Name is null when Windows did not give one.
    public record Adapter(string Luid, string? Name);

    // A name fit to show: control characters removed, trimmed, at most MaxNameLength characters; "" when nothing is left.
    public static string CleanName(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var sb = new StringBuilder();
        foreach (char c in raw)
        {
            if (char.IsControl(c)) continue;
            sb.Append(c);
            if (sb.Length >= MaxNameLength) break;
        }
        return sb.ToString().Trim();
    }

    // Named adapters first, by name (case-insensitive), then by LUID. Adapters without a name come last, by LUID, so when
    // no name is known at all the order is the LUID order, as before.
    public static List<Adapter> Sort(IEnumerable<Adapter> adapters) =>
        adapters
            .Select(a => (Item: a, Key: CleanName(a.Name)))
            .OrderBy(x => x.Key.Length == 0 ? 1 : 0)
            .ThenBy(x => x.Key, StringComparer.OrdinalIgnoreCase)
            .ThenBy(x => x.Item.Luid, StringComparer.Ordinal)
            .Select(x => x.Item)
            .ToList();
}
