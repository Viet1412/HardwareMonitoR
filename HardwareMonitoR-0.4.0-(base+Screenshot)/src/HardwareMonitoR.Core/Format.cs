using System.Globalization;

namespace HardwareMonitoR.Core;

public static class Format
{
    private static readonly string[] Suffix = { "B", "K", "M", "G" };

    public static string Rate(double bytesPerSec)
    {
        double v = bytesPerSec;
        if (!double.IsFinite(v) || v < 0) v = 0;
        int i = 0;
        while (v >= 1000 && i < 3)
        {
            v /= 1000;
            i++;
        }
        while (true)
        {
            int decimals = i == 0 ? 0 : v < 10 ? 2 : v < 100 ? 1 : 0;
            double r = Math.Round(v, decimals, MidpointRounding.AwayFromZero);
            if (r >= 1000 && i < 3)
            {
                v /= 1000;
                i++;
                continue;
            }
            return r.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture) + Suffix[i];
        }
    }

    public static string Ms(double? ms)
    {
        if (ms == null) return "--";
        return Math.Round(ms.Value, 0, MidpointRounding.AwayFromZero).ToString("F0", CultureInfo.InvariantCulture);
    }

    // One reading as text, by kind. memUnit is "auto", "MB" or "GB" and only matters for Megabytes.
    public static string Value(SensorKind kind, double? v, string memUnit)
    {
        if (v == null || !double.IsFinite(v.Value)) return "--";
        double x = v.Value;
        switch (kind)
        {
            case SensorKind.Percent: return Whole(x) + "%";
            case SensorKind.Celsius: return Whole(x) + "\u00B0C";
            case SensorKind.Megahertz: return Whole(x) + " MHz";
            case SensorKind.Megabytes:
            {
                bool gb = memUnit == "GB" || (memUnit != "MB" && Math.Round(x, 0, MidpointRounding.AwayFromZero) >= 1000);
                if (!gb) return Whole(x) + " MB";
                double g = Math.Round(x / 1000.0, 1, MidpointRounding.AwayFromZero);
                return Plain(g, 1) + " GB";
            }
            case SensorKind.BytesPerSec: return Rate(x);
            case SensorKind.Milliseconds: return Ms(x) + " ms";
            case SensorKind.Watts: return Whole(x) + " W";
            case SensorKind.Rpm: return Whole(x) + " RPM";
            case SensorKind.Volts: return Plain(Math.Round(x, 2, MidpointRounding.AwayFromZero), 2) + " V";
            default: return "--";
        }
    }

    private static string Whole(double x) => Plain(Math.Round(x, 0, MidpointRounding.AwayFromZero), 0);

    private static string Plain(double x, int decimals)
    {
        if (x == 0) x = 0; // no "-0"
        return x.ToString("F" + decimals.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
    }
}
