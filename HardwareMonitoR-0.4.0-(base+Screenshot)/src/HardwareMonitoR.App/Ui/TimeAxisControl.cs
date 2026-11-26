using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // The bottom row under the last section: HH:mm labels that scroll with the chart. The three buttons share this row at the right.
    public sealed class TimeAxisControl : FrameworkElement
    {
        private const double ChartLeft = 4;
        private static readonly Typeface Face = new Typeface("Segoe UI");
        private static readonly Pen TickPen = MakeTickPen();

        private IReadOnlyList<DateTime> _times = Array.Empty<DateTime>();
        private int _pollMs = 500;

        public int Slots { get; set; } = 100;

        // Width at the right end kept free for the buttons: no label is drawn there.
        public double RightReserve { get; set; }

        public TimeAxisControl()
        {
            Height = HeightRules.AxisHeight;
            SnapsToDevicePixels = true;
            IsHitTestVisible = false;
        }

        private static Pen MakeTickPen()
        {
            var p = new Pen(Theme.Of(Palette.TextDim), 1.0);
            p.Freeze();
            return p;
        }

        public void Update(IReadOnlyList<DateTime> times, int pollMs)
        {
            _times = times;
            _pollMs = pollMs;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            int n = _times.Count;
            if (n < 2) return;
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            int slots = Math.Max(2, Slots);
            double limit = ActualWidth - RightReserve;
            foreach (var (index, text) in TimeAxis.Labels(_times, _pollMs))
            {
                // one DIP per reading; the newest reading is at the right end of the chart
                double x = ChartLeft + (slots - n + index + 0.5);
                if (x < 0 || x > limit) continue;
                dc.DrawLine(TickPen, new Point(x, 0), new Point(x, 3));
                var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face, 10, Theme.Of(Palette.TextDim), ppd);
                double tx = Math.Max(0, Math.Min(limit - ft.Width, x - ft.Width / 2));
                dc.DrawText(ft, new Point(tx, Math.Max(4, (ActualHeight - ft.Height) / 2)));
            }
        }
    }
}
