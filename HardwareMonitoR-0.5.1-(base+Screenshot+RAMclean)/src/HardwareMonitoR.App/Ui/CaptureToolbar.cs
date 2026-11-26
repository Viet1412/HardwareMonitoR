using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    internal static class CaptureTip
    {
        // A tool tip in the app colors (the default one is light).
        public static ToolTip Make(string text) => new ToolTip
        {
            Content = text,
            Background = Theme.Of(Palette.Panel),
            Foreground = Theme.Of(Palette.Text),
            BorderBrush = Theme.Of(Palette.Border),
            FontFamily = UiKit.Font,
            FontSize = 12,
        };
    }

    internal enum ToolIcon { Rectangle, Ellipse, Arrow, Pen, Highlighter, Mosaic, Text, Undo, Redo, Clear, Copy, QuickSave, Save, Close }

    // One icon button of the screenshot toolbar. Drawn, so it takes the theme colors; a tool button can be switched on.
    internal sealed class ToolButton : FrameworkElement
    {
        public const double Side = 30;

        private readonly ToolIcon _icon;
        private readonly Action _click;
        private bool _hover;
        private bool _on;
        private bool _enabled = true;

        public ToolButton(ToolIcon icon, string tip, Action click)
        {
            _icon = icon;
            _click = click;
            Width = Side;
            Height = Side;
            Margin = new Thickness(1, 0, 1, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            ToolTip = CaptureTip.Make(tip);
        }

        public bool IsOn
        {
            get => _on;
            set
            {
                if (_on == value) return;
                _on = value;
                InvalidateVisual();
            }
        }

        public void SetEnabled(bool on)
        {
            if (_enabled == on) return;
            _enabled = on;
            Cursor = on ? Cursors.Hand : Cursors.Arrow;
            InvalidateVisual();
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            base.OnMouseLeftButtonUp(e);
            if (_enabled) _click();
        }

        protected override void OnRender(DrawingContext dc)
        {
            Brush back = (_on || (_hover && _enabled)) ? Theme.Of(Palette.Border) : Brushes.Transparent;
            Pen? outline = _on ? new Pen(Theme.Of(Palette.Accent), 1) : null;
            dc.DrawRoundedRectangle(back, outline, new Rect(0.5, 0.5, Side - 1, Side - 1), 4, 4);
            string color = _on ? Palette.Accent : Palette.Text;
            if (!_enabled) dc.PushOpacity(0.4);
            var pen = new Pen(Theme.Of(color), 1.6) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            DrawIcon(dc, pen, Theme.Of(color));
            if (!_enabled) dc.Pop();
        }

        private void DrawIcon(DrawingContext dc, Pen pen, Brush brush)
        {
            switch (_icon)
            {
                case ToolIcon.Rectangle:
                    dc.DrawRectangle(null, pen, new Rect(7.5, 9.5, 15, 11));
                    break;
                case ToolIcon.Ellipse:
                    dc.DrawEllipse(null, pen, new Point(15, 15), 8.5, 6.5);
                    break;
                case ToolIcon.Arrow:
                    dc.DrawLine(pen, new Point(8, 22), new Point(22, 8));
                    dc.DrawLine(pen, new Point(22, 8), new Point(13.5, 8));
                    dc.DrawLine(pen, new Point(22, 8), new Point(22, 16.5));
                    break;
                case ToolIcon.Pen:
                {
                    var g = new StreamGeometry();
                    using (StreamGeometryContext c = g.Open())
                    {
                        c.BeginFigure(new Point(7, 21), false, false);
                        c.BezierTo(new Point(10, 6), new Point(15, 26), new Point(23, 9), true, false);
                    }
                    g.Freeze();
                    dc.DrawGeometry(null, pen, g);
                    break;
                }
                case ToolIcon.Highlighter:
                {
                    dc.PushOpacity(0.75);
                    dc.DrawLine(new Pen(Theme.Of(Palette.Warning), 7) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round },
                        new Point(9, 21), new Point(21, 9));
                    dc.Pop();
                    break;
                }
                case ToolIcon.Mosaic:
                    for (int r = 0; r < 3; r++)
                        for (int col = 0; col < 3; col++)
                            dc.DrawRectangle((r + col) % 2 == 0 ? brush : Theme.Of(Palette.TextDim), null, new Rect(9 + 4 * col, 9 + 4 * r, 4, 4));
                    break;
                case ToolIcon.Text:
                    dc.DrawLine(pen, new Point(8, 9), new Point(22, 9));
                    dc.DrawLine(pen, new Point(15, 9), new Point(15, 22));
                    break;
                case ToolIcon.Undo:
                    DrawUndo(dc, pen);
                    break;
                case ToolIcon.Redo:
                    dc.PushTransform(new ScaleTransform(-1, 1, 15, 0));
                    DrawUndo(dc, pen);
                    dc.Pop();
                    break;
                case ToolIcon.Clear:
                    dc.DrawLine(pen, new Point(9, 10.5), new Point(21, 10.5));
                    dc.DrawLine(pen, new Point(12.5, 10.5), new Point(12.5, 8));
                    dc.DrawLine(pen, new Point(12.5, 8), new Point(17.5, 8));
                    dc.DrawLine(pen, new Point(17.5, 8), new Point(17.5, 10.5));
                    dc.DrawLine(pen, new Point(11, 12.5), new Point(12, 22));
                    dc.DrawLine(pen, new Point(12, 22), new Point(18, 22));
                    dc.DrawLine(pen, new Point(18, 22), new Point(19, 12.5));
                    break;
                case ToolIcon.Copy:
                    dc.DrawRectangle(null, pen, new Rect(9.5, 8.5, 10, 10));
                    dc.DrawRectangle(Theme.Of(Palette.Panel), pen, new Rect(13.5, 12.5, 10, 10));
                    break;
                case ToolIcon.QuickSave:
                    dc.DrawLine(pen, new Point(15, 7), new Point(15, 17.5));
                    dc.DrawLine(pen, new Point(10.5, 13), new Point(15, 17.5));
                    dc.DrawLine(pen, new Point(19.5, 13), new Point(15, 17.5));
                    dc.DrawLine(pen, new Point(8, 22), new Point(22, 22));
                    dc.DrawLine(pen, new Point(8, 18.5), new Point(8, 22));
                    dc.DrawLine(pen, new Point(22, 18.5), new Point(22, 22));
                    break;
                case ToolIcon.Save:
                    dc.DrawRectangle(null, pen, new Rect(8.5, 8.5, 13, 13));
                    dc.DrawRectangle(null, pen, new Rect(11.5, 8.5, 7, 4.5));
                    dc.DrawRectangle(null, pen, new Rect(11.5, 16.5, 7, 5));
                    break;
                case ToolIcon.Close:
                    dc.DrawLine(pen, new Point(10, 10), new Point(20, 20));
                    dc.DrawLine(pen, new Point(20, 10), new Point(10, 20));
                    break;
            }
        }

        private static void DrawUndo(DrawingContext dc, Pen pen)
        {
            dc.DrawLine(pen, new Point(9, 13), new Point(14, 8.5));
            dc.DrawLine(pen, new Point(9, 13), new Point(14, 17.5));
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(new Point(9, 13), false, false);
                c.LineTo(new Point(18, 13), true, false);
                c.ArcTo(new Point(18, 22), new Size(4.5, 4.5), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(new Point(13, 22), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }
    }

    // The current annotation color: a square of that color; a click asks for another.
    internal sealed class ColorSwatch : FrameworkElement
    {
        private readonly Action _click;
        private string _color;

        public ColorSwatch(string color, Action click)
        {
            _color = color;
            _click = click;
            Width = ToolButton.Side;
            Height = ToolButton.Side;
            Margin = new Thickness(1, 0, 1, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            ToolTip = CaptureTip.Make("Color");
        }

        public string Color
        {
            get => _color;
            set
            {
                _color = value;
                InvalidateVisual();
            }
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            base.OnMouseLeftButtonUp(e);
            _click();
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ToolButton.Side, ToolButton.Side));
            dc.DrawRoundedRectangle(Theme.Of(_color), new Pen(Theme.Of(Palette.Text), 1), new Rect(6.5, 6.5, 17, 17), 3, 3);
        }
    }

    // Line width and text size in 3 steps; a click goes to the next one. Shows one dot of the current size.
    internal sealed class SizeButton : FrameworkElement
    {
        private static readonly double[] Dots = { 5, 9, 13 };
        private readonly Action<int> _changed;
        private int _index;
        private bool _hover;

        public SizeButton(int index, Action<int> changed)
        {
            _index = index;
            _changed = changed;
            Width = ToolButton.Side;
            Height = ToolButton.Side;
            Margin = new Thickness(1, 0, 1, 0);
            Cursor = Cursors.Hand;
            SnapsToDevicePixels = true;
            ToolTip = CaptureTip.Make("Line width and text size (click to change)");
        }

        protected override void OnMouseEnter(MouseEventArgs e)
        {
            base.OnMouseEnter(e);
            _hover = true;
            InvalidateVisual();
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            _hover = false;
            InvalidateVisual();
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            e.Handled = true;
            base.OnMouseLeftButtonUp(e);
            _index = (_index + 1) % Dots.Length;
            InvalidateVisual();
            _changed(_index);
        }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRoundedRectangle(_hover ? Theme.Of(Palette.Border) : Brushes.Transparent, null,
                new Rect(0.5, 0.5, ToolButton.Side - 1, ToolButton.Side - 1), 4, 4);
            double d = Dots[_index];
            dc.DrawEllipse(Theme.Of(Palette.Text), null, new Point(ToolButton.Side / 2, ToolButton.Side / 2), d / 2, d / 2);
        }
    }
}
