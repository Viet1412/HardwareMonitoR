using System.Globalization;

namespace HardwareMonitoR.Core;

public static class Palette
{
    public const string Panel = "#11161C", Border = "#2A323B", Text = "#E6EDF3", TextDim = "#9AA7B4",
        Accent = "#4FC3F7", Warning = "#FFC857", Alert = "#FF6B6B", Download = "#FF9F43",
        Upload = "#3DDC84", PingText = "#60A5FA";

    // The 12 line colors offered in Settings, in the order they are handed out.
    public static readonly string[] Swatches =
    {
        "#FF9F43", "#3DDC84", "#60A5FA", "#FFC857", "#FF6B6B", "#4FC3F7",
        "#C792EA", "#F78FB3", "#7EE7D8", "#B8E986", "#E6EDF3", "#D9A066",
    };

    // The stored form of a line color: exactly #RRGGBB. Every such color is allowed, dark or light; the app never
    // judges a color, it only needs the text to be well formed so it can be read back.
    public static bool IsLineColor(string? hex)
    {
        if (hex == null || hex.Length != 7 || hex[0] != '#') return false;
        for (int i = 1; i < 7; i++)
            if (!IsHexDigit(hex[i])) return false;
        return true;
    }

    // What a person might type in the hex box: #RRGGBB, RRGGBB, #RGB or RGB, in any letter case, with spaces around.
    // Gives the stored form (#RRGGBB, upper case), or null when the text is none of these.
    public static string? Normalize(string? text)
    {
        if (text == null) return null;
        string t = text.Trim();
        if (t.StartsWith('#')) t = t.Substring(1);
        if (t.Length != 6 && t.Length != 3) return null;
        foreach (char c in t)
            if (!IsHexDigit(c)) return null;
        if (t.Length == 3) t = new string(new[] { t[0], t[0], t[1], t[1], t[2], t[2] });
        return "#" + t.ToUpperInvariant();
    }

    // Hue 0 to 360, saturation 0 to 1, value 0 to 1 of a #RRGGBB color.
    public static (double H, double S, double V) ToHsv(string hex)
    {
        string h = Normalize(hex) ?? "#000000";
        double r = Part(h, 1) / 255.0, g = Part(h, 3) / 255.0, b = Part(h, 5) / 255.0;
        double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
        double d = max - min;
        double hue = 0;
        if (d > 0)
        {
            if (max == r) hue = 60 * (((g - b) / d) % 6);
            else if (max == g) hue = 60 * ((b - r) / d + 2);
            else hue = 60 * ((r - g) / d + 4);
            if (hue < 0) hue += 360;
        }
        return (hue, max <= 0 ? 0 : d / max, max);
    }

    // The #RRGGBB color of a hue (0 to 360), saturation (0 to 1) and value (0 to 1); inputs outside the range are clamped.
    public static string FromHsv(double hue, double saturation, double value)
    {
        double h = double.IsFinite(hue) ? ((hue % 360) + 360) % 360 : 0;
        double s = Clamp01(saturation), v = Clamp01(value);
        double c = v * s;
        double x = c * (1 - Math.Abs((h / 60) % 2 - 1));
        double m = v - c;
        double r, g, b;
        if (h < 60) { r = c; g = x; b = 0; }
        else if (h < 120) { r = x; g = c; b = 0; }
        else if (h < 180) { r = 0; g = c; b = x; }
        else if (h < 240) { r = 0; g = x; b = c; }
        else if (h < 300) { r = x; g = 0; b = c; }
        else { r = c; g = 0; b = x; }
        return "#" + Byte(r + m) + Byte(g + m) + Byte(b + m);
    }

    private static double Clamp01(double x) => !double.IsFinite(x) ? 0 : Math.Min(1, Math.Max(0, x));

    private static string Byte(double channel) =>
        ((int)Math.Round(Clamp01(channel) * 255, MidpointRounding.AwayFromZero)).ToString("X2", CultureInfo.InvariantCulture);

    private static int Part(string hex, int start) =>
        int.Parse(hex.Substring(start, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    private static bool IsHexDigit(char c) =>
        (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f') || (c >= 'A' && c <= 'F');
}
