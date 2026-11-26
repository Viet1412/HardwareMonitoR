using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace HardwareMonitoR.App.Ui
{
    internal enum CaptureTool { Rectangle, Ellipse, Arrow, Pen, Highlighter, Mosaic, Text }

    // One mark on the screenshot. All numbers are device pixels of the frozen screen picture.
    internal sealed class Annotation
    {
        public CaptureTool Tool;
        public string Color = "";
        public double Width = 2;                    // line width
        public List<Point> Points = new List<Point>();   // 2 corner points for shapes, many for the pen, 1 for text
        public string Text = "";
        public double FontSize = 16;
        public BitmapSource? Pixels;                // mosaic: the blocky picture that covers Area
        public Rect Area;                           // mosaic: the covered rectangle
    }

    // The one painter: the screen overlay draws with it (with a pixel-to-DIP scale on top) and so does the saved PNG,
    // so what is seen is what is saved. The drawing context must work in device pixels (one unit = one pixel).
    internal static class AnnotationPainter
    {
        private static readonly Typeface Face = new Typeface("Segoe UI");
        public const double HighlighterFactor = 4;

        public static void Draw(DrawingContext dc, Annotation a)
        {
            switch (a.Tool)
            {
                case CaptureTool.Rectangle:
                    if (a.Points.Count >= 2) dc.DrawRectangle(null, Stroke(a, a.Width), Box(a));
                    break;
                case CaptureTool.Ellipse:
                    if (a.Points.Count >= 2)
                    {
                        Rect r = Box(a);
                        dc.DrawEllipse(null, Stroke(a, a.Width), new Point(r.X + r.Width / 2, r.Y + r.Height / 2), r.Width / 2, r.Height / 2);
                    }
                    break;
                case CaptureTool.Arrow:
                    DrawArrow(dc, a);
                    break;
                case CaptureTool.Pen:
                    DrawStroke(dc, a, Stroke(a, a.Width));
                    break;
                case CaptureTool.Highlighter:
                    DrawStroke(dc, a, HighlighterPen(a));
                    break;
                case CaptureTool.Mosaic:
                    if (a.Pixels != null) dc.DrawImage(a.Pixels, a.Area);
                    break;
                case CaptureTool.Text:
                    if (a.Points.Count >= 1 && a.Text.Length > 0)
                    {
                        var ft = new FormattedText(a.Text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, Face,
                            a.FontSize, Theme.Of(a.Color), 1.0);
                        dc.DrawText(ft, a.Points[0]);
                    }
                    break;
            }
        }

        // The rectangle of a mosaic or a shape while the mouse is still down.
        public static Rect Box(Annotation a) => new Rect(a.Points[0], a.Points[a.Points.Count - 1]);

        private static Pen Stroke(Annotation a, double width) =>
            new Pen(Theme.Of(a.Color), width) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };

        private static Pen HighlighterPen(Annotation a)
        {
            Color c = Theme.ColorOf(a.Color);
            c.A = 0x70;
            return new Pen(new SolidColorBrush(c), a.Width * HighlighterFactor) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
        }

        private static void DrawStroke(DrawingContext dc, Annotation a, Pen pen)
        {
            if (a.Points.Count == 0) return;
            if (a.Points.Count == 1)
            {
                dc.DrawEllipse(pen.Brush, null, a.Points[0], pen.Thickness / 2, pen.Thickness / 2);
                return;
            }
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(a.Points[0], false, false);
                c.PolyLineTo(a.Points.GetRange(1, a.Points.Count - 1), true, true);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private static void DrawArrow(DrawingContext dc, Annotation a)
        {
            if (a.Points.Count < 2) return;
            Point from = a.Points[0], to = a.Points[a.Points.Count - 1];
            double dx = to.X - from.X, dy = to.Y - from.Y;
            double len = Math.Sqrt(dx * dx + dy * dy);
            if (len < 2) return;
            Pen pen = Stroke(a, a.Width);
            dc.DrawLine(pen, from, to);
            double head = Math.Min(len, Math.Max(12, a.Width * 4.5));
            double angle = Math.Atan2(dy, dx);
            foreach (double turn in new[] { 0.5, -0.5 })
            {
                var tip = new Point(to.X - Math.Cos(angle + turn) * head, to.Y - Math.Sin(angle + turn) * head);
                dc.DrawLine(pen, to, tip);
            }
        }

        // The blocky picture for a mosaic: the covered pixels shrunk by the block size and drawn back large with
        // nearest-neighbour scaling (the caller sets that on the element or visual). Null for an area under 2 pixels.
        public static Annotation? MakeMosaic(BitmapSource shot, Rect area, int block)
        {
            int x = Math.Max(0, (int)Math.Floor(area.X)), y = Math.Max(0, (int)Math.Floor(area.Y));
            int right = Math.Min(shot.PixelWidth, (int)Math.Ceiling(area.Right));
            int bottom = Math.Min(shot.PixelHeight, (int)Math.Ceiling(area.Bottom));
            int w = right - x, h = bottom - y;
            if (w < 2 || h < 2) return null;
            int b = Math.Max(2, Math.Min(block, Math.Min(w, h)));   // never so large that nothing is left
            var crop = new CroppedBitmap(shot, new Int32Rect(x, y, w, h));
            var small = new TransformedBitmap(crop, new ScaleTransform(1.0 / b, 1.0 / b));
            var solid = new WriteableBitmap(small);
            solid.Freeze();
            return new Annotation { Tool = CaptureTool.Mosaic, Pixels = solid, Area = new Rect(x, y, w, h) };
        }
    }
}
