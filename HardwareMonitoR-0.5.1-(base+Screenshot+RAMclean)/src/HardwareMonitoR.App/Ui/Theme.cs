using System;
using System.Collections.Generic;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    public static class Theme
    {
        private static readonly Dictionary<string, SolidColorBrush> Cache = new Dictionary<string, SolidColorBrush>();
        private static readonly Dictionary<int, SolidColorBrush> PanelCache = new Dictionary<int, SolidColorBrush>();

        public static Color ColorOf(string hex)
        {
            object? o = ColorConverter.ConvertFromString(hex);
            return o is Color c ? c : Colors.Magenta;
        }

        public static Brush Of(string hex)
        {
            lock (Cache)
            {
                if (!Cache.TryGetValue(hex, out SolidColorBrush? b))
                {
                    b = new SolidColorBrush(ColorOf(hex));
                    b.Freeze();
                    Cache[hex] = b;
                }
                return b;
            }
        }

        public static Brush Panel(int opacityPercent)
        {
            int pct = Math.Max(0, Math.Min(100, opacityPercent));
            lock (PanelCache)
            {
                if (!PanelCache.TryGetValue(pct, out SolidColorBrush? b))
                {
                    Color c = ColorOf(Palette.Panel);
                    c.A = (byte)Math.Round(pct * 255 / 100.0);
                    b = new SolidColorBrush(c);
                    b.Freeze();
                    PanelCache[pct] = b;
                }
                return b;
            }
        }
    }
}
