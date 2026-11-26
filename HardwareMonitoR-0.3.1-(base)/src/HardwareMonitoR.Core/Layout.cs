using System.Text.Json;

namespace HardwareMonitoR.Core;

// NumberOnly: the sensor shows as a number beside the chart but has no line in it and does not take part in the scale.
public record LineConfig(string Id, string Color, bool NumberOnly = false);

public class SectionConfig
{
    public string Name { get; set; } = "";           // "" = no name: the settings show "Section N"
    public double? FixedScale { get; set; }          // null = auto
    public string Unit { get; set; } = "auto";       // "auto", "MB" or "GB"
    public int Height { get; set; } = LayoutRules.DefaultHeight;   // DIP, LayoutRules.MinHeight to MaxHeight
    public List<LineConfig> Lines { get; set; } = new();

    public SectionConfig Clone() => new()
    {
        Name = Name,
        FixedScale = FixedScale,
        Unit = Unit,
        Height = Height,
        Lines = new List<LineConfig>(Lines),
    };
}

// Rules for editing the list of sections. A method returning string? gives the refusal text, or null when done.
public static class LayoutRules
{
    public const int MaxSections = 10;
    public const int MaxLines = 8;
    public const int MinHeight = 40;
    public const int DefaultHeight = 80;
    public const int MaxHeight = 400;
    public const int MaxNameLength = 30;

    public const string TooManySections = "At most 10 sections";
    public const string LastSection = "At least one section";
    public const string TooManyLines = "A section holds at most 8 lines";

    public static string? AddSection(List<SectionConfig> sections)
    {
        if (sections.Count >= MaxSections) return TooManySections;
        sections.Add(new SectionConfig());
        return null;
    }

    public static string? RemoveSection(List<SectionConfig> sections, int i)
    {
        if (sections.Count <= 1) return LastSection;
        if (i < 0 || i >= sections.Count) return null;
        sections.RemoveAt(i);
        return null;
    }

    // Drag and drop: the section at index from takes the place at index to; the ones between shift by one.
    public static void MoveSection(List<SectionConfig> sections, int from, int to) => MoveTo(sections, from, to);

    // What a typed section name becomes: control characters dropped, outer spaces cut, at most MaxNameLength
    // characters. An empty result means "no name".
    public static string CleanName(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        string s = string.Concat(text.Where(c => !char.IsControl(c))).Trim();
        if (s.Length > MaxNameLength)
        {
            s = s.Substring(0, MaxNameLength);
            if (char.IsHighSurrogate(s[s.Length - 1])) s = s.Substring(0, s.Length - 1);
            s = s.TrimEnd();
        }
        return s;
    }

    // A name as stored in a file: at most MaxNameLength characters and no control characters.
    public static bool SectionNameOk(string? name) =>
        name != null && name.Length <= MaxNameLength && !name.Any(char.IsControl);

    // The text that stands for a section in the settings: its name, or "Section N" (index counts from 0) when it has none.
    public static string SectionLabel(SectionConfig section, int index) =>
        string.IsNullOrEmpty(section.Name) ? "Section " + (index + 1) : section.Name;

    // Any whole number is accepted; it is held between MinHeight and MaxHeight.
    public static int ClampHeight(int height) => Math.Min(MaxHeight, Math.Max(MinHeight, height));

    // Which section is selected after the one at index from was dragged to index to: the selection stays on the same section.
    public static int SelectionAfterMove(int selected, int from, int to)
    {
        if (selected == from) return to;
        if (from < selected && to >= selected) return selected - 1;
        if (from > selected && to <= selected) return selected + 1;
        return selected;
    }

    // Which section is selected after the one at index removed was deleted; newCount is the count after the delete.
    public static int SelectionAfterRemove(int selected, int removed, int newCount)
    {
        int sel = removed < selected ? selected - 1 : selected;
        return Math.Max(0, Math.Min(newCount - 1, sel));
    }

    public static string? AddLine(SectionConfig section, string sensorId)
    {
        if (section.Lines.Any(l => l.Id == sensorId)) return null;
        if (section.Lines.Count >= MaxLines) return TooManyLines;
        section.Lines.Add(new LineConfig(sensorId, NextSwatch(section)));
        return null;
    }

    public static void RemoveLine(SectionConfig section, string sensorId)
    {
        int i = section.Lines.FindIndex(l => l.Id == sensorId);
        if (i >= 0) section.Lines.RemoveAt(i);
    }

    public static void MoveLine(SectionConfig section, int from, int to) => MoveTo(section.Lines, from, to);

    // Chart line (default) or number only.
    public static void SetNumberOnly(SectionConfig section, string sensorId, bool numberOnly)
    {
        int i = section.Lines.FindIndex(l => l.Id == sensorId);
        if (i >= 0 && section.Lines[i].NumberOnly != numberOnly)
            section.Lines[i] = section.Lines[i] with { NumberOnly = numberOnly };
    }

    private static void MoveTo<T>(List<T> list, int from, int to)
    {
        if (from < 0 || to < 0 || from >= list.Count || to >= list.Count || from == to) return;
        T item = list[from];
        list.RemoveAt(from);
        list.Insert(to, item);
    }

    // First swatch not used in the section; when all 12 are used, Swatches[count % 12].
    public static string NextSwatch(SectionConfig section)
    {
        foreach (string sw in Palette.Swatches)
            if (!section.Lines.Any(l => string.Equals(l.Color, sw, StringComparison.OrdinalIgnoreCase))) return sw;
        return Palette.Swatches[section.Lines.Count % Palette.Swatches.Length];
    }

    // The layout of a first start, built from what this computer offers (R-015).
    public static List<SectionConfig> DefaultLayout(IReadOnlyList<SensorInfo> catalog)
    {
        var avail = new Dictionary<string, SensorInfo>();
        foreach (var s in catalog)
            if (s.Available && !avail.ContainsKey(s.Id)) avail[s.Id] = s;

        var result = new List<SectionConfig>();

        var net = new SectionConfig();
        if (avail.ContainsKey("net.down")) net.Lines.Add(new LineConfig("net.down", Palette.Download));
        if (avail.ContainsKey("net.up")) net.Lines.Add(new LineConfig("net.up", Palette.Upload));
        if (net.Lines.Count > 0) result.Add(net);

        var ping = new SectionConfig();
        if (avail.ContainsKey("net.ping")) ping.Lines.Add(new LineConfig("net.ping", Palette.PingText));
        if (ping.Lines.Count > 0) result.Add(ping);

        var cpu = new SectionConfig();
        if (avail.ContainsKey("cpu.total")) LayoutRules.AddLine(cpu, "cpu.total");
        string? temp = CpuTemperature(catalog);
        if (temp != null) LayoutRules.AddLine(cpu, temp);
        if (cpu.Lines.Count > 0) result.Add(cpu);

        var ram = new SectionConfig();
        if (avail.ContainsKey("ram.used.mb")) LayoutRules.AddLine(ram, "ram.used.mb");
        if (ram.Lines.Count > 0) result.Add(ram);

        var gpu = new SectionConfig();
        var gpuIds = new List<(int N, string Id)>();
        foreach (var id in avail.Keys)
        {
            string[] parts = id.Split('.');
            if (parts.Length == 3 && parts[0] == "gpu" && parts[2] == "usage" && int.TryParse(parts[1], out int n) && n >= 0)
                gpuIds.Add((n, id));
        }
        foreach (var g in gpuIds.OrderBy(x => x.N).Take(2)) LayoutRules.AddLine(gpu, g.Id);
        if (gpu.Lines.Count > 0) result.Add(gpu);

        if (result.Count == 0) result.Add(new SectionConfig());
        return result;
    }

    // First available Celsius sensor of the Temperatures category with "cpu" in its id; Package, Tctl or Max names win.
    private static string? CpuTemperature(IReadOnlyList<SensorInfo> catalog)
    {
        var candidates = catalog.Where(s => s.Available && s.Kind == SensorKind.Celsius && s.Category == "Temperatures"
            && s.Id.Contains("cpu", StringComparison.OrdinalIgnoreCase)).ToList();
        if (candidates.Count == 0) return null;
        foreach (var c in candidates)
            if (c.Name.Contains("Package", StringComparison.OrdinalIgnoreCase)
                || c.Name.Contains("Tctl", StringComparison.OrdinalIgnoreCase)
                || c.Name.Contains("Max", StringComparison.OrdinalIgnoreCase))
                return c.Id;
        return candidates[0].Id;
    }
}

// The JSON shape shared by settings and presets:
// "sections":[{"scale":"auto" or number,"unit":"auto","height":80,"lines":[{"id":"net.down","color":"#FF9F43"}]}]
// A section may add "name":"text" (written only when it has one). A line may add "numberOnly":true. Older files had one "sectionHeight" for all sections; it is still read,
// as the height of every section that has no "height" of its own.
public static class LayoutJson
{
    // A section height: a whole number from LayoutRules.MinHeight to MaxHeight.
    public static bool ReadHeight(JsonElement e, out int height)
    {
        height = LayoutRules.DefaultHeight;
        if (e.ValueKind != JsonValueKind.Number || !e.TryGetInt32(out int h)) return false;
        if (h < LayoutRules.MinHeight || h > LayoutRules.MaxHeight) return false;
        height = h;
        return true;
    }

    // defaultHeight is the height of a section with no "height" of its own.
    public static bool ReadSections(JsonElement e, int defaultHeight, out List<SectionConfig> sections)
    {
        sections = new List<SectionConfig>();
        if (e.ValueKind != JsonValueKind.Array) return false;
        int count = e.GetArrayLength();
        if (count < 1 || count > LayoutRules.MaxSections) return false;
        var result = new List<SectionConfig>();
        foreach (var item in e.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) return false;
            var sec = new SectionConfig { Height = defaultHeight };
            foreach (var prop in item.EnumerateObject())
            {
                var v = prop.Value;
                switch (prop.Name)
                {
                    case "scale":
                        if (v.ValueKind == JsonValueKind.String)
                        {
                            if (v.GetString() != "auto") return false;
                            sec.FixedScale = null;
                        }
                        else if (v.ValueKind == JsonValueKind.Number)
                        {
                            if (!v.TryGetDouble(out double d) || !double.IsFinite(d) || d <= 0 || d > 1e12) return false;
                            sec.FixedScale = d;
                        }
                        else return false;
                        break;
                    case "unit":
                        if (v.ValueKind != JsonValueKind.String) return false;
                        string? u = v.GetString();
                        if (u != "auto" && u != "MB" && u != "GB") return false;
                        sec.Unit = u;
                        break;
                    case "height":
                        if (!ReadHeight(v, out int sectionHeight)) return false;
                        sec.Height = sectionHeight;
                        break;
                    case "name":
                        if (v.ValueKind != JsonValueKind.String) return false;
                        string? typedName = v.GetString();
                        if (!LayoutRules.SectionNameOk(typedName)) return false;
                        sec.Name = typedName!.Trim();
                        break;
                    case "lines":
                        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() > LayoutRules.MaxLines) return false;
                        foreach (var ln in v.EnumerateArray())
                        {
                            if (ln.ValueKind != JsonValueKind.Object) return false;
                            string? id = null, color = null;
                            bool numberOnly = false;
                            foreach (var lp in ln.EnumerateObject())
                            {
                                if (lp.Name == "id" && lp.Value.ValueKind == JsonValueKind.String) id = lp.Value.GetString();
                                else if (lp.Name == "color" && lp.Value.ValueKind == JsonValueKind.String) color = lp.Value.GetString();
                                else if (lp.Name == "numberOnly" && (lp.Value.ValueKind == JsonValueKind.True || lp.Value.ValueKind == JsonValueKind.False))
                                    numberOnly = lp.Value.ValueKind == JsonValueKind.True;
                                else if (lp.Name == "id" || lp.Name == "color" || lp.Name == "numberOnly") return false;
                            }
                            if (!Catalog.IdOk(id) || !Palette.IsLineColor(color)) return false;
                            sec.Lines.Add(new LineConfig(id!, color!, numberOnly));
                        }
                        break;
                }
            }
            result.Add(sec);
        }
        sections = result;
        return true;
    }

    // Writes the "sections" property into an object the caller has started.
    public static void Write(Utf8JsonWriter w, IReadOnlyList<SectionConfig> sections)
    {
        w.WriteStartArray("sections");
        foreach (var s in sections)
        {
            w.WriteStartObject();
            if (!string.IsNullOrEmpty(s.Name)) w.WriteString("name", s.Name);
            if (s.FixedScale.HasValue) w.WriteNumber("scale", s.FixedScale.Value); else w.WriteString("scale", "auto");
            w.WriteString("unit", s.Unit);
            w.WriteNumber("height", s.Height);
            w.WriteStartArray("lines");
            foreach (var l in s.Lines)
            {
                w.WriteStartObject();
                w.WriteString("id", l.Id);
                w.WriteString("color", l.Color);
                if (l.NumberOnly) w.WriteBoolean("numberOnly", true);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }
}
