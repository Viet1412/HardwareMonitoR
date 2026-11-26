using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    public sealed record NumberItem(string Color, string Text, double? Value, string Name, bool NumberOnly);

    // The column right of a section: each number (right-aligned in a fixed part) with the name of its sensor to the
    // right of it. Fixed rows for 4 or fewer lines; above that the numbers ride at their line's height, and the
    // number-only ones are stacked from the top.
    public sealed class NumbersColumn : FrameworkElement
    {
        private static readonly Typeface Face = new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        private static readonly Typeface NameFace = new Typeface("Segoe UI");

        // Width in DIP of a sensor name at the given font size, as it is drawn.
        public static double NameWidth(string text, double fontSize, double pixelsPerDip)
        {
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NameFace, Math.Max(1, fontSize), Brushes.White, pixelsPerDip);
            return ft.WidthIncludingTrailingWhitespace;
        }

        private IReadOnlyList<NumberItem> _items = Array.Empty<NumberItem>();
        private double _sectionHeight = 80;
        private double _max = 1;

        public NumbersColumn()
        {
            SnapsToDevicePixels = true;
            IsHitTestVisible = false;
        }

        public void Update(IReadOnlyList<NumberItem> items, double sectionHeight, double max)
        {
            _items = items;
            _sectionHeight = sectionHeight;
            _max = max;
            InvalidateVisual();
        }

        // One item: the number ends at NumberPartWidth (or at the right edge of a narrower column, the number then shrinks to fit),
        // the name starts after the gap and is cut with "..." when it does not fit.
        private void DrawItem(DrawingContext dc, NumberItem item, double font, double centerY)
        {
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            double numberRight = HeightRules.NumberPart(ActualWidth) - 2;
            var number = new FormattedText(item.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, Math.Max(1, font), Theme.Of(item.Color), ppd);
            double room = numberRight - 2;
            if (room > 1 && number.Width > room) number.SetFontSize(Math.Max(1, font * room / number.Width));
            dc.DrawText(number, new Point(Math.Max(0, numberRight - number.Width), centerY - number.Height / 2));

            double nameLeft = HeightRules.NumberPartWidth + HeightRules.NameGap;
            double nameRoom = ActualWidth - nameLeft - 2;
            if (nameRoom < 8 || item.Name.Length == 0) return;
            var name = new FormattedText(item.Name, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, NameFace,
                NumberLayout.NameFont(font), Theme.Of(item.Color), ppd)
            {
                MaxTextWidth = nameRoom,
                MaxLineCount = 1,
                Trimming = TextTrimming.CharacterEllipsis,
            };
            dc.PushOpacity(0.75);
            dc.DrawText(name, new Point(nameLeft, centerY - name.Height / 2));
            dc.Pop();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (_items.Count == 0 || ActualWidth < 4) return;
            if (_items.Count <= 4)
            {
                double font = NumberLayout.FixedFont(_sectionHeight, _items.Count);
                foreach (var row in NumberLayout.Fixed(_items.Count, _sectionHeight))
                    DrawItem(dc, _items[row.Index], font, row.Top + row.Height / 2);
                return;
            }
            double mf = NumberLayout.MovingFont(_sectionHeight);
            var values = _items.Select(i => i.Value).ToList();
            var numberOnly = _items.Select(i => i.NumberOnly).ToList();
            foreach (var p in NumberMix.Place(values, numberOnly, _max, _sectionHeight, mf))
                DrawItem(dc, _items[p.Index], mf, p.Y);
        }
    }
}
