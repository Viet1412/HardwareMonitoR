using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    public sealed record LineView(string Color, IReadOnlyList<double?> Values);

    public sealed record SectionView(IReadOnlyList<LineView> Lines, double Max, string MaxLabel, int Slots, bool ShowLabel);

    // One section: a grid line at the top and bottom, and one polyline per line, all on the same scale.
    public sealed class SectionChart : FrameworkElement
    {
        private static readonly Pen GridPen = MakePen(Palette.Border, 1.0);
        private static readonly Typeface LabelFace = new Typeface("Segoe UI");
        private static readonly Dictionary<string, Pen> LinePens = new Dictionary<string, Pen>();

        private SectionView _view = new SectionView(Array.Empty<LineView>(), 1, "", 1, false);
        private FormattedText? _label;
        private string _labelKey = "";

        public SectionChart()
        {
            SnapsToDevicePixels = true;
            IsHitTestVisible = false;
        }

        private static Pen MakePen(string hex, double thickness)
        {
            var p = new Pen(Theme.Of(hex), thickness) { LineJoin = PenLineJoin.Round, StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            p.Freeze();
            return p;
        }

        private static Pen LinePen(string hex)
        {
            lock (LinePens)
            {
                if (!LinePens.TryGetValue(hex, out Pen? p))
                {
                    p = MakePen(hex, 1.5);
                    LinePens[hex] = p;
                }
                return p;
            }
        }

        public void Update(SectionView view)
        {
            _view = view;
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 4 || h < 4) return;
            double top = 0, bottom = h - 0.5;
            dc.DrawLine(GridPen, new Point(0, top + 0.5), new Point(w, top + 0.5));
            dc.DrawLine(GridPen, new Point(0, bottom), new Point(w, bottom));

            int slots = Math.Max(2, _view.Slots);
            double max = _view.Max > 0 ? _view.Max : 1;
            foreach (LineView line in _view.Lines)
                DrawSeries(dc, line, w, bottom - top, top, bottom, slots, max);

            if (_view.ShowLabel && _view.MaxLabel.Length > 0) DrawLabel(dc, _view.MaxLabel);
        }

        private static void DrawSeries(DrawingContext dc, LineView line, double w, double height, double top, double bottom, int slots, double max)
        {
            Pen pen = LinePen(line.Color);
            int n = Math.Min(line.Values.Count, slots);
            int first = line.Values.Count - n;
            Point? prev = null;
            bool prevHadLine = false;
            Point? pendingDot = null;
            for (int i = 0; i < n; i++)
            {
                double? v = line.Values[first + i];
                if (v == null)
                {
                    if (pendingDot.HasValue) { DrawDot(dc, pen, pendingDot.Value); pendingDot = null; }
                    prev = null;
                    prevHadLine = false;
                    continue;
                }
                double x = (slots - n + i + 0.5) / slots * w;
                double y = bottom - Math.Min(1.0, Math.Max(0.0, v.Value / max)) * height;
                var pt = new Point(x, y);
                if (prev.HasValue)
                {
                    dc.DrawLine(pen, prev.Value, pt);
                    pendingDot = null;
                    prevHadLine = true;
                }
                else
                {
                    pendingDot = pt;
                }
                prev = pt;
            }
            if (pendingDot.HasValue && !prevHadLine) DrawDot(dc, pen, pendingDot.Value);
        }

        private static void DrawDot(DrawingContext dc, Pen pen, Point p) => dc.DrawEllipse(pen.Brush, null, p, 1, 1);

        private void DrawLabel(DrawingContext dc, string text)
        {
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            string key = text + "|" + ppd.ToString(CultureInfo.InvariantCulture);
            if (_label == null || key != _labelKey)
            {
                _label = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, LabelFace, 10,
                    Theme.Of(Palette.TextDim), ppd);
                _labelKey = key;
            }
            dc.DrawText(_label, new Point(Math.Max(2, ActualWidth - _label.Width - 2), 1));
        }
    }
}
