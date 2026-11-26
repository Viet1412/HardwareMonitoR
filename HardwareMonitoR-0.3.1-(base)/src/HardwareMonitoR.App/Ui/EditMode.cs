using System;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using HardwareMonitoR.App.Platform;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    public sealed class EditMode
    {
        private const double EdgeZone = 6;
        private const double DividerZone = 5;   // DIP each side of the line between the charts and the number column

        private readonly WidgetWindow _w;
        private readonly WindowControl _wc;
        private readonly Settings _s;

        private bool _resizing;
        private bool _dividing;
        private double _dividerStartColumn;
        private double _dividerStartCursor;
        private Edge _edge;
        private RectD _start;
        private Point _startCursor;

        public bool Active { get; private set; }
        public event Action? Left;

        public EditMode(WidgetWindow w, WindowControl wc, Settings s)
        {
            _w = w;
            _wc = wc;
            _s = s;
            _w.MouseLeftButtonDown += OnDown;
            _w.MouseMove += OnMove;
            _w.MouseLeftButtonUp += OnUp;
        }

        public void Enter()
        {
            if (Active) return;
            Active = true;
            _s.Locked = false;
            _wc.SetClickThrough(false);
            _wc.SetEditing(true);
            _w.SetEditVisuals(true);
            _w.Strip.SetState(false);
            _w.Cursor = Cursors.SizeAll;
        }

        public void Exit()
        {
            if (!Active) return;
            Active = false;
            EndResize();
            _s.Locked = true;
            _s.Left = _w.Left;
            _s.Top = _w.Top;
            _s.Width = _w.Width;
            _wc.SetClickThrough(true);
            _wc.SetEditing(false);
            _w.SetEditVisuals(false);
            _w.Strip.SetState(true);
            _w.Cursor = null;
            Left?.Invoke();
        }

        public void Toggle()
        {
            if (Active) Exit(); else Enter();
        }

        // Only the left and right edges resize; the widget height is fixed by its sections.
        private bool TryZone(Point p, out Edge edge)
        {
            double w = _w.ActualWidth;
            edge = Edge.Left;
            if (p.X < EdgeZone) { edge = Edge.Left; return true; }
            if (p.X > w - EdgeZone) { edge = Edge.Right; return true; }
            return false;
        }

        // The line between the charts and the number column; only over the section rows, not the time row.
        private bool TryDivider(Point p)
        {
            double x = _w.ActualWidth - HeightRules.HPad / 2.0 - _w.ColumnWidth;
            return Math.Abs(p.X - x) <= DividerZone && p.Y < _w.ActualHeight - HeightRules.AxisHeight;
        }

        private bool CursorDip(out Point p)
        {
            p = new Point();
            if (!NativeMethods.TryGetCursor(out double x, out double y)) return false;
            double scale = VisualTreeHelper.GetDpi(_w).DpiScaleX;
            p = new Point(x / scale, y / scale);
            return true;
        }

        private void OnDown(object sender, MouseButtonEventArgs e)
        {
            if (!Active || e.Handled) return;
            if (TryZone(e.GetPosition(_w), out Edge edge))
            {
                if (!CursorDip(out Point c)) return;
                _resizing = true;
                _edge = edge;
                _start = new RectD(_w.Left, _w.Top, _w.Width, _w.Height);
                _startCursor = c;
                _w.CaptureMouse();
                e.Handled = true;
                return;
            }
            if (TryDivider(e.GetPosition(_w)))
            {
                // A double click gives the automatic width back; a drag sets the width (80 to 400 DIP).
                if (e.ClickCount >= 2)
                {
                    _s.ColumnWidth = null;
                    _w.ApplyColumnWidth();
                    e.Handled = true;
                    return;
                }
                if (!CursorDip(out Point c)) return;
                _dividing = true;
                _dividerStartColumn = _w.ColumnWidth;
                _dividerStartCursor = c.X;
                _w.CaptureMouse();
                e.Handled = true;
                return;
            }
            try { _w.DragMove(); }
            catch (InvalidOperationException) { /* button released early */ }
        }

        private void OnMove(object sender, MouseEventArgs e)
        {
            if (!Active) return;
            if (_resizing)
            {
                if (!CursorDip(out Point c)) return;
                RectD r = HeightRules.ResizeWidth(_start, _edge, c.X - _startCursor.X);
                _w.Left = r.Left;
                _w.Width = r.Width;
                return;
            }
            if (_dividing)
            {
                if (!CursorDip(out Point c)) return;
                _s.ColumnWidth = HeightRules.ResizeColumn(_dividerStartColumn, c.X - _dividerStartCursor, _w.ActualWidth);
                _w.ApplyColumnWidth();
                return;
            }
            Point p = e.GetPosition(_w);
            _w.Cursor = TryZone(p, out Edge _) || TryDivider(p) ? Cursors.SizeWE : Cursors.SizeAll;
        }

        private void OnUp(object sender, MouseButtonEventArgs e) => EndResize();

        private void EndResize()
        {
            if (!_resizing && !_dividing) return;
            _resizing = false;
            _dividing = false;
            _w.ReleaseMouseCapture();
        }
    }
}
