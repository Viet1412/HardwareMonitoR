using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // The three buttons (menu, lock, settings) at the bottom right of the widget, in the same row as the time labels.
    public sealed class ButtonStrip : FrameworkElement
    {
        public const int Count = 3;
        public const double IconSize = HeightRules.AxisHeight;   // the row is exactly as high as an icon
        public const double Gap = 4;
        public const double RightMargin = 8;                     // keeps clear of the 6 DIP resize zone at the edge
        // Width of the strip plus its margin: the time labels stay left of it.
        public const double Reserved = Count * IconSize + (Count - 1) * Gap + RightMargin;

        private const double IdleOpacity = 0.6;
        private bool _locked = true;
        private int _hover = -1;

        public event Action? MenuClicked;
        public event Action? LockClicked;
        public event Action? SettingsClicked;

        public ButtonStrip()
        {
            SnapsToDevicePixels = true;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Center;
            Margin = new Thickness(0, 0, RightMargin, 0);
            Cursor = Cursors.Arrow;
            Width = Count * IconSize + (Count - 1) * Gap;
            Height = IconSize;
        }

        public int Hover
        {
            get => _hover;
            set
            {
                if (_hover == value) return;
                _hover = value;
                InvalidateVisual();
            }
        }

        public void SetState(bool locked)
        {
            if (_locked == locked) return;
            _locked = locked;
            InvalidateVisual();
        }

        private static int HitLocal(Point p)
        {
            if (p.Y < 0 || p.Y > IconSize || p.X < 0) return -1;
            int idx = (int)Math.Floor(p.X / (IconSize + Gap));
            if (idx < 0 || idx >= Count) return -1;
            double inside = p.X - idx * (IconSize + Gap);
            return inside <= IconSize ? idx : -1;
        }

        public int HitTest(Point screenPx)
        {
            if (!IsLoaded) return -1;
            try { return HitLocal(PointFromScreen(screenPx)); }
            catch (InvalidOperationException) { return -1; }
        }

        public Rect? ScreenRect()
        {
            if (!IsLoaded || PresentationSource.FromVisual(this) == null) return null;
            try
            {
                Point tl = PointToScreen(new Point(0, 0));
                Point br = PointToScreen(new Point(ActualWidth, ActualHeight));
                return new Rect(tl, br);
            }
            catch (InvalidOperationException)
            {
                return null;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Hover = HitLocal(e.GetPosition(this));
        }

        protected override void OnMouseLeave(MouseEventArgs e)
        {
            base.OnMouseLeave(e);
            Hover = -1;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            if (HitLocal(e.GetPosition(this)) >= 0) e.Handled = true;
            base.OnMouseLeftButtonDown(e);
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            int i = HitLocal(e.GetPosition(this));
            if (i < 0) return;
            e.Handled = true;
            if (i == 0) MenuClicked?.Invoke();
            else if (i == 1) LockClicked?.Invoke();
            else SettingsClicked?.Invoke();
        }

        protected override void OnRender(DrawingContext dc)
        {
            // Transparent fill so the whole strip can be hit-tested in edit mode.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Width, Height));
            for (int i = 0; i < Count; i++)
            {
                double x0 = i * (IconSize + Gap);
                bool active = i == 1 && !_locked;
                string color = active ? Palette.Accent : Palette.TextDim;
                var pen = new Pen(Theme.Of(color), Math.Max(1, IconSize / 10)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                dc.PushOpacity(i == _hover ? 1.0 : IdleOpacity);
                if (i == 0) DrawMenu(dc, pen, x0);
                else if (i == 1) DrawLock(dc, pen, x0);
                else DrawGear(dc, pen, x0);
                dc.Pop();
            }
        }

        private void DrawMenu(DrawingContext dc, Pen pen, double x0)
        {
            for (int k = 0; k < 3; k++)
            {
                double y = IconSize * (0.25 + 0.25 * k);
                dc.DrawLine(pen, new Point(x0 + IconSize * 0.2, y), new Point(x0 + IconSize * 0.8, y));
            }
        }

        private void DrawLock(DrawingContext dc, Pen pen, double x0)
        {
            double s = IconSize;
            dc.DrawRectangle(null, pen, new Rect(x0 + s * 0.2, s * 0.48, s * 0.6, s * 0.42));
            var g = new StreamGeometry();
            using (StreamGeometryContext c = g.Open())
            {
                double left = x0 + s * 0.32, right = x0 + s * 0.68;
                if (_locked)
                {
                    c.BeginFigure(new Point(left, s * 0.48), false, false);
                    c.LineTo(new Point(left, s * 0.32), true, false);
                    c.ArcTo(new Point(right, s * 0.32), new Size(s * 0.18, s * 0.18), 0, false, SweepDirection.Clockwise, true, false);
                    c.LineTo(new Point(right, s * 0.48), true, false);
                }
                else
                {
                    // Open padlock: the shackle stays fixed on the right side only, its left end hangs free above the body.
                    left = x0 + s * 0.34;
                    right = x0 + s * 0.66;
                    c.BeginFigure(new Point(right, s * 0.48), false, false);
                    c.LineTo(new Point(right, s * 0.22), true, false);
                    c.ArcTo(new Point(left, s * 0.22), new Size(s * 0.16, s * 0.16), 0, false, SweepDirection.Counterclockwise, true, false);
                }
            }
            g.Freeze();
            dc.DrawGeometry(null, pen, g);
        }

        private void DrawGear(DrawingContext dc, Pen pen, double x0)
        {
            double s = IconSize;
            var c = new Point(x0 + s / 2, s / 2);
            dc.DrawEllipse(null, pen, c, s * 0.22, s * 0.22);
            for (int k = 0; k < 8; k++)
            {
                double a = k * Math.PI / 4;
                double cos = Math.Cos(a), sin = Math.Sin(a);
                dc.DrawLine(pen, new Point(c.X + cos * s * 0.30, c.Y + sin * s * 0.30), new Point(c.X + cos * s * 0.42, c.Y + sin * s * 0.42));
            }
        }
    }
}
