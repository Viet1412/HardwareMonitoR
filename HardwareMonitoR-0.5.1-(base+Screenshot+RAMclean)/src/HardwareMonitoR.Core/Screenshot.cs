using System.Diagnostics.CodeAnalysis;
using System.Globalization;

namespace HardwareMonitoR.Core;

// A global hotkey: Ctrl, Alt and Shift in any mix (at least one) plus one key: A to Z, 0 to 9 or F1 to F12.
// The text form is "Alt+S" or "Ctrl+Alt+F5"; the text "Off" means no hotkey.
public readonly record struct Hotkey(bool Ctrl, bool Alt, bool Shift, string Key)
{
    public const string OffText = "Off";

    // The modifier values of the Windows RegisterHotKey call.
    public const uint ModAlt = 1;
    public const uint ModControl = 2;
    public const uint ModShift = 4;

    public uint Modifiers => (Alt ? ModAlt : 0u) | (Ctrl ? ModControl : 0u) | (Shift ? ModShift : 0u);

    // The Windows virtual-key code: the character itself for A to Z and 0 to 9, 0x70 + n - 1 for Fn.
    public uint VirtualKey => ValidKey(Key, out uint code) ? code : 0u;

    public override string ToString() =>
        (Ctrl ? "Ctrl+" : "") + (Alt ? "Alt+" : "") + (Shift ? "Shift+" : "") + Key;

    // True for a valid hotkey (hotkey is set) and for "Off" (hotkey stays null). Letters and spaces may vary:
    // "alt + s", "CTRL+ALT+f5". False for anything else, including a key without a modifier.
    public static bool TryParse(string? text, out Hotkey? hotkey)
    {
        hotkey = null;
        if (text == null) return false;
        string t = text.Trim();
        if (t.Equals(OffText, StringComparison.OrdinalIgnoreCase)) return true;
        if (t.Length == 0 || t.Length > 40) return false;

        string[] parts = t.Split('+');
        bool ctrl = false, alt = false, shift = false;
        for (int i = 0; i < parts.Length - 1; i++)
        {
            string m = parts[i].Trim();
            if (m.Equals("Ctrl", StringComparison.OrdinalIgnoreCase) || m.Equals("Control", StringComparison.OrdinalIgnoreCase))
            {
                if (ctrl) return false;
                ctrl = true;
            }
            else if (m.Equals("Alt", StringComparison.OrdinalIgnoreCase))
            {
                if (alt) return false;
                alt = true;
            }
            else if (m.Equals("Shift", StringComparison.OrdinalIgnoreCase))
            {
                if (shift) return false;
                shift = true;
            }
            else
            {
                return false;
            }
        }
        if (!ctrl && !alt && !shift) return false;

        string key = parts[parts.Length - 1].Trim().ToUpperInvariant();
        if (!ValidKey(key, out _)) return false;
        hotkey = new Hotkey(ctrl, alt, shift, key);
        return true;
    }

    // The stored form ("Alt+S", "Ctrl+Alt+F5" or "Off") of what TryParse accepts; null when it is not valid.
    public static string? Normalize(string? text)
    {
        if (!TryParse(text, out Hotkey? hotkey)) return null;
        return hotkey.HasValue ? hotkey.Value.ToString() : OffText;
    }

    private static bool ValidKey(string key, out uint code)
    {
        code = 0;
        if (key.Length == 1)
        {
            char c = key[0];
            if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
            {
                code = c;
                return true;
            }
            return false;
        }
        if (key.Length >= 2 && key.Length <= 3 && key[0] == 'F'
            && int.TryParse(key.AsSpan(1), NumberStyles.None, CultureInfo.InvariantCulture, out int n)
            && n >= 1 && n <= 12 && (key.Length == 2 || key[1] != '0'))
        {
            code = (uint)(0x70 + n - 1);
            return true;
        }
        return false;
    }
}

// The rules of the screenshot feature that need no window: names, folders, and the rectangle arithmetic of the
// selection. All rectangles are in pixels of the frozen screen picture (0,0 is its top left corner).
public static class ScreenshotRules
{
    public const string Extension = ".png";
    public const int MinSelection = 4;
    public const int MaxFolderLength = 240;

    // screenshot_yyyyMMdd_HHmmss.png in local time.
    public static string FileName(DateTime local) =>
        "screenshot_" + local.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + Extension;

    // A file name that does not exist yet: the wanted one, else name_2.png, name_3.png and so on. Never overwrites.
    public static string UniquePath(string folder, string fileName, Func<string, bool> exists)
    {
        string first = Path.Combine(folder, fileName);
        if (!exists(first)) return first;
        string stem = Path.GetFileNameWithoutExtension(fileName);
        string ext = Path.GetExtension(fileName);
        for (int i = 2; i <= 9999; i++)
        {
            string candidate = Path.Combine(folder, stem + "_" + i.ToString(CultureInfo.InvariantCulture) + ext);
            if (!exists(candidate)) return candidate;
        }
        throw new IOException("No free file name in " + folder);
    }

    // The file is always a PNG, so the name always ends in .png (a typed "a.jpg" becomes "a.jpg.png").
    public static string EnsurePng(string path) =>
        string.Equals(Path.GetExtension(path), Extension, StringComparison.OrdinalIgnoreCase) ? path : path + Extension;

    // A folder text from the settings: empty means the Desktop; otherwise a short text without control characters
    // and without the characters Windows never allows in a path. Whether the folder exists is not checked here.
    public static bool IsFolderText([NotNullWhen(true)] string? text)
    {
        if (text == null || text.Length > MaxFolderLength) return false;
        foreach (char c in text)
            if (c < ' ' || c == '<' || c == '>' || c == '"' || c == '|' || c == '?' || c == '*') return false;
        return true;
    }

    // The rectangle between two corner points, whichever way the mouse was dragged.
    public static RectD Normalize(double x1, double y1, double x2, double y2) =>
        new RectD(Math.Min(x1, x2), Math.Min(y1, y2), Math.Abs(x2 - x1), Math.Abs(y2 - y1));

    // The part of r inside bounds, or null when nothing is left.
    public static RectD? Clip(RectD r, RectD bounds)
    {
        double left = Math.Max(r.Left, bounds.Left), top = Math.Max(r.Top, bounds.Top);
        double right = Math.Min(r.Right, bounds.Right), bottom = Math.Min(r.Bottom, bounds.Bottom);
        if (right <= left || bottom <= top) return null;
        return new RectD(left, top, right - left, bottom - top);
    }

    public static bool IsUsable(RectD r) => r.Width >= MinSelection && r.Height >= MinSelection;

    public static bool Contains(RectD r, double x, double y) => x >= r.Left && x < r.Right && y >= r.Top && y < r.Bottom;

    // The first rectangle that holds the point (the list is in front-to-back order), or -1.
    public static int IndexAt(double x, double y, IReadOnlyList<RectD> rects)
    {
        for (int i = 0; i < rects.Count; i++)
            if (Contains(rects[i], x, y)) return i;
        return -1;
    }

    // Which resize handle (edge or corner) a point is on: within tolerance of the border, inside or outside it.
    public static Edge? HitEdge(RectD r, double x, double y, double tolerance)
    {
        if (x < r.Left - tolerance || x > r.Right + tolerance || y < r.Top - tolerance || y > r.Bottom + tolerance) return null;
        bool l = Math.Abs(x - r.Left) <= tolerance, rt = Math.Abs(x - r.Right) <= tolerance;
        bool t = Math.Abs(y - r.Top) <= tolerance, b = Math.Abs(y - r.Bottom) <= tolerance;
        if (t && l) return Edge.TopLeft;
        if (t && rt) return Edge.TopRight;
        if (b && l) return Edge.BottomLeft;
        if (b && rt) return Edge.BottomRight;
        if (l) return Edge.Left;
        if (rt) return Edge.Right;
        if (t) return Edge.Top;
        if (b) return Edge.Bottom;
        return null;
    }

    // Moves the dragged edge or corner to the point, never below MinSelection and never outside bounds.
    public static RectD Resize(RectD r, Edge edge, double x, double y, RectD bounds)
    {
        double left = r.Left, top = r.Top, right = r.Right, bottom = r.Bottom;
        bool l = edge == Edge.Left || edge == Edge.TopLeft || edge == Edge.BottomLeft;
        bool rt = edge == Edge.Right || edge == Edge.TopRight || edge == Edge.BottomRight;
        bool t = edge == Edge.Top || edge == Edge.TopLeft || edge == Edge.TopRight;
        bool b = edge == Edge.Bottom || edge == Edge.BottomLeft || edge == Edge.BottomRight;
        if (l) left = Math.Min(r.Right - MinSelection, Math.Max(bounds.Left, x));
        if (rt) right = Math.Max(r.Left + MinSelection, Math.Min(bounds.Right, x));
        if (t) top = Math.Min(r.Bottom - MinSelection, Math.Max(bounds.Top, y));
        if (b) bottom = Math.Max(r.Top + MinSelection, Math.Min(bounds.Bottom, y));
        return new RectD(left, top, right - left, bottom - top);
    }

    // Moves the whole rectangle by (dx, dy), held inside bounds.
    public static RectD Move(RectD r, double dx, double dy, RectD bounds)
    {
        double left = Math.Min(bounds.Right - r.Width, Math.Max(bounds.Left, r.Left + dx));
        double top = Math.Min(bounds.Bottom - r.Height, Math.Max(bounds.Top, r.Top + dy));
        return new RectD(left, top, r.Width, r.Height);
    }

    // Whole pixels of the picture that the rectangle covers (rounded, held inside the picture).
    public static (int X, int Y, int Width, int Height) ToPixels(RectD r, int imageWidth, int imageHeight)
    {
        int x = Math.Clamp((int)Math.Round(r.Left), 0, imageWidth);
        int y = Math.Clamp((int)Math.Round(r.Top), 0, imageHeight);
        int right = Math.Clamp((int)Math.Round(r.Right), x, imageWidth);
        int bottom = Math.Clamp((int)Math.Round(r.Bottom), y, imageHeight);
        return (x, y, right - x, bottom - y);
    }
}
