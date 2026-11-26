using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // The five buttons (menu, lock, screenshot, settings, RAM clean) at the bottom right of the widget, in the same row as the time labels.
    public sealed class ButtonStrip : FrameworkElement
    {
        public const int Count = 5;
        public const double IconSize = HeightRules.AxisHeight;   // the row is exactly as high as an icon
        public const double Gap = 4;
        public const double RightMargin = 8;                     // keeps clear of the 6 DIP resize zone at the edge
        // Width of the strip plus its margin: the time labels stay left of it.
        public const double Reserved = Count * IconSize + (Count - 1) * Gap + RightMargin;

        private const double IdleOpacity = 0.6;
        private const double BlinkOffOpacity = 0.2;
        private const int BlinkMs = 350;
        private const int RamIndex = 4;               // the rocket, far right
        private bool _locked = true;
        private int _hover = -1;
        private bool _busy;
        private bool _blinkOn = true;
        private readonly DispatcherTimer _blink;

        public event Action? MenuClicked;
        public event Action? LockClicked;
        public event Action? ScreenshotClicked;
        public event Action? SettingsClicked;
        public event Action? RamCleanClicked;

        public ButtonStrip()
        {
            SnapsToDevicePixels = true;
            HorizontalAlignment = HorizontalAlignment.Right;
            VerticalAlignment = VerticalAlignment.Center;
            Margin = new Thickness(0, 0, RightMargin, 0);
            Cursor = Cursors.Arrow;
            Width = Count * IconSize + (Count - 1) * Gap;
            Height = IconSize;
            _blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(BlinkMs) };
            _blink.Tick += (s, e) =>
            {
                _blinkOn = !_blinkOn;
                InvalidateVisual();
            };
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

        // While busy (the RAM clean is running) the rocket blinks in the accent color.
        public void SetBusy(bool busy)
        {
            if (_busy == busy) return;
            _busy = busy;
            _blinkOn = true;
            if (busy) _blink.Start(); else _blink.Stop();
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
            else if (i == 2) ScreenshotClicked?.Invoke();
            else if (i == 3) SettingsClicked?.Invoke();
            else RamCleanClicked?.Invoke();
        }

        protected override void OnRender(DrawingContext dc)
        {
            // Transparent fill so the whole strip can be hit-tested in edit mode.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Width, Height));
            for (int i = 0; i < Count; i++)
            {
                double x0 = i * (IconSize + Gap);
                bool busyRocket = i == RamIndex && _busy;
                bool active = (i == 1 && !_locked) || busyRocket;
                string color = active ? Palette.Accent : Palette.TextDim;
                var pen = new Pen(Theme.Of(color), Math.Max(1, IconSize / 10)) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
                double opacity = busyRocket ? (_blinkOn ? 1.0 : BlinkOffOpacity) : (i == _hover ? 1.0 : IdleOpacity);
                dc.PushOpacity(opacity);
                if (i == 0) DrawMenu(dc, pen, x0);
                else if (i == 1) DrawLock(dc, pen, x0);
                else if (i == 2) DrawCamera(dc, pen, x0);
                else if (i == 3) DrawGear(dc, Theme.Of(color), x0);
                else DrawRocket(dc, Theme.Of(color), x0);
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

        // A camera: body, lens and the viewfinder bump on top. Drawn with the same line pen as the other icons.
        private void DrawCamera(DrawingContext dc, Pen pen, double x0)
        {
            double s = IconSize;
            dc.DrawRoundedRectangle(null, pen, new Rect(x0 + s * 0.12, s * 0.30, s * 0.76, s * 0.52), s * 0.08, s * 0.08);
            dc.DrawEllipse(null, pen, new Point(x0 + s * 0.5, s * 0.56), s * 0.15, s * 0.15);
            dc.DrawLine(pen, new Point(x0 + s * 0.34, s * 0.30), new Point(x0 + s * 0.40, s * 0.20));
            dc.DrawLine(pen, new Point(x0 + s * 0.40, s * 0.20), new Point(x0 + s * 0.60, s * 0.20));
            dc.DrawLine(pen, new Point(x0 + s * 0.60, s * 0.20), new Point(x0 + s * 0.66, s * 0.30));
        }

        // A gear: a solid wheel with 8 square teeth and a round hole (even-odd fill), so it cannot be mistaken for a sun.
        private static void DrawGear(DrawingContext dc, Brush fill, double x0)
        {
            double s = IconSize;
            double cx = x0 + s / 2, cy = s / 2;
            double tip = s * 0.46, root = s * 0.33, hole = s * 0.15;
            var g = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (StreamGeometryContext c = g.Open())
            {
                bool first = true;
                for (int k = 0; k < 8; k++)
                {
                    double a = k * Math.PI / 4;
                    foreach ((double da, double r) in new[] { (-0.30, root), (-0.17, tip), (0.17, tip), (0.30, root) })
                    {
                        var p = new Point(cx + Math.Cos(a + da) * r, cy + Math.Sin(a + da) * r);
                        if (first)
                        {
                            c.BeginFigure(p, true, true);
                            first = false;
                        }
                        else
                        {
                            c.LineTo(p, true, false);
                        }
                    }
                }
                c.BeginFigure(new Point(cx + hole, cy), true, true);
                c.ArcTo(new Point(cx - hole, cy), new Size(hole, hole), 0, false, SweepDirection.Clockwise, true, false);
                c.ArcTo(new Point(cx + hole, cy), new Size(hole, hole), 0, false, SweepDirection.Clockwise, true, false);
            }
            g.Freeze();
            dc.DrawGeometry(fill, null, g);
        }

        // A rocket: a solid body with swept fins, a round window cut out (even-odd fill) and a tapered flame under it.
        // Traced from the supplied rocket picture (393 x 818); P maps a point of the picture into the icon square.
        private static void DrawRocket(DrawingContext dc, Brush fill, double x0)
        {
            double s = IconSize;
            double k = s * 0.92 / 818.0;
            Point P(double x, double y) => new Point(x0 + s / 2 + (x - 196.5) * k, s * 0.04 + y * k);
            var g = new StreamGeometry { FillRule = FillRule.EvenOdd };
            using (StreamGeometryContext c = g.Open())
            {
                c.BeginFigure(P(197, 12), true, true);
                c.QuadraticBezierTo(P(75, 150), P(55, 345), true, false);
                c.QuadraticBezierTo(P(10, 385), P(14, 450), true, false);
                c.LineTo(P(68, 622), true, false);
                c.LineTo(P(115, 522), true, false);
                c.LineTo(P(279, 522), true, false);
                c.LineTo(P(326, 622), true, false);
                c.LineTo(P(380, 450), true, false);
                c.QuadraticBezierTo(P(384, 385), P(339, 345), true, false);
                c.QuadraticBezierTo(P(319, 150), P(197, 12), true, false);

                double r = 50 * k;
                c.BeginFigure(P(247, 222), true, true);
                c.ArcTo(P(147, 222), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                c.ArcTo(P(247, 222), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);

                double fr = 32 * k;
                c.BeginFigure(P(165, 580), true, true);
                c.ArcTo(P(229, 580), new Size(fr, fr), 0, false, SweepDirection.Clockwise, true, false);
                c.LineTo(P(197, 800), true, false);
            }
            g.Freeze();
            dc.DrawGeometry(fill, null, g);
        }
    }
}
