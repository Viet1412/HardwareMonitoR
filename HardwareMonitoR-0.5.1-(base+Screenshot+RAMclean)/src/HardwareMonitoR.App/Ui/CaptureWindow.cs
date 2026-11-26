using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HardwareMonitoR.App.Platform;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // The still picture of the screen, the dimming, the selection and the marks drawn on it. All coordinates are device
    // pixels of the picture; Scale (device pixels per DIP) turns them into what WPF lays out. Mouse input lives here.
    internal sealed class CaptureSurface : FrameworkElement
    {
        private static readonly Brush DimBrush = MakeDim();
        private static readonly Typeface ReadoutFace = new Typeface("Segoe UI");
        private static readonly double[] Widths = { 2, 4, 7 };
        private static readonly double[] FontSizes = { 16, 24, 36 };
        private static readonly int[] Blocks = { 8, 12, 18 };

        private enum Drag { None, NewSelection, Move, Resize, Draw }

        private readonly BitmapSource _shot;
        private readonly RectD _bounds;
        private readonly IReadOnlyList<RectD> _windows;
        private readonly IReadOnlyList<RectD> _monitors;
        private Drag _drag = Drag.None;
        private Point _anchor;
        private RectD _dragStart;
        private Edge _edge;
        private bool _moved;
        private bool _snapped;        // the selection came from a click on a window, so a double click means the monitor
        private RectD? _live;         // the rectangle while it is dragged out
        private RectD? _preview;      // the window under the pointer while nothing is selected yet
        private Annotation? _current;

        public CaptureSurface(BitmapSource shot, RectD bounds, IReadOnlyList<RectD> windows, IReadOnlyList<RectD> monitors)
        {
            _shot = shot;
            _bounds = bounds;
            _windows = windows;
            _monitors = monitors;
            Focusable = true;
            FocusVisualStyle = null;
            SnapsToDevicePixels = true;
            Cursor = Cursors.Cross;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);
        }

        public double Scale { get; set; } = 1;
        public RectD? Selection { get; private set; }
        public CaptureTool? Tool { get; private set; }
        public string PenColor { get; set; } = Palette.Alert;
        public int SizeIndex { get; set; } = 1;
        public List<Annotation> Items { get; } = new List<Annotation>();
        public List<Annotation> Undone { get; } = new List<Annotation>();

        public double LineWidth => Widths[SizeIndex] * Math.Max(1.0, Scale);
        public double FontSizePx => FontSizes[SizeIndex] * Math.Max(1.0, Scale);

        public event Action? SelectionChanged;
        public event Action? ItemsChanged;
        public event Action<Point>? TextRequested;

        private static Brush MakeDim()
        {
            var b = new SolidColorBrush(Color.FromArgb(0x99, 0, 0, 0));
            b.Freeze();
            return b;
        }

        public void SetTool(CaptureTool? tool) => Tool = tool;

        public void Undo()
        {
            if (Items.Count == 0) return;
            Annotation a = Items[Items.Count - 1];
            Items.RemoveAt(Items.Count - 1);
            Undone.Add(a);
            Changed();
        }

        public void Redo()
        {
            if (Undone.Count == 0) return;
            Annotation a = Undone[Undone.Count - 1];
            Undone.RemoveAt(Undone.Count - 1);
            Items.Add(a);
            Changed();
        }

        public void ClearAll()
        {
            if (Items.Count == 0 && Undone.Count == 0) return;
            Items.Clear();
            Undone.Clear();
            Changed();
        }

        public void AddText(Point px, string text)
        {
            var a = new Annotation { Tool = CaptureTool.Text, Color = PenColor, FontSize = FontSizePx, Text = text };
            a.Points.Add(px);
            Items.Add(a);
            Undone.Clear();
            Changed();
        }

        private void Changed()
        {
            InvalidateVisual();
            ItemsChanged?.Invoke();
        }

        private static Rect ToRect(RectD r) => new Rect(r.Left, r.Top, r.Width, r.Height);

        private Point Px(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            return new Point(p.X * Scale, p.Y * Scale);
        }

        private double HandleTolerance(RectD r) => Math.Min(8 * Scale, Math.Min(r.Width, r.Height) / 3);

        private static Point ClampTo(Point p, RectD r) =>
            new Point(Math.Min(r.Right, Math.Max(r.Left, p.X)), Math.Min(r.Bottom, Math.Max(r.Top, p.Y)));

        private RectD? WindowAt(Point p)
        {
            int i = ScreenshotRules.IndexAt(p.X, p.Y, _windows);
            if (i >= 0) return _windows[i];
            int m = ScreenshotRules.IndexAt(p.X, p.Y, _monitors);
            return m >= 0 ? _monitors[m] : (RectD?)null;
        }

        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonDown(e);
            Focus();
            Point p = Px(e);
            if (e.ClickCount >= 2 && Tool == null && _snapped)
            {
                int m = ScreenshotRules.IndexAt(p.X, p.Y, _monitors);
                if (m >= 0)
                {
                    Selection = ScreenshotRules.Clip(_monitors[m], _bounds);
                    _snapped = false;
                    SelectionChanged?.Invoke();
                    InvalidateVisual();
                }
                return;
            }
            if (Selection.HasValue)
            {
                RectD sel = Selection.Value;
                Edge? edge = ScreenshotRules.HitEdge(sel, p.X, p.Y, HandleTolerance(sel));
                if (edge.HasValue)
                {
                    _drag = Drag.Resize;
                    _edge = edge.Value;
                    _dragStart = sel;
                    CaptureMouse();
                    return;
                }
                if (ScreenshotRules.Contains(sel, p.X, p.Y))
                {
                    if (Tool == null)
                    {
                        _drag = Drag.Move;
                        _anchor = p;
                        _dragStart = sel;
                        CaptureMouse();
                    }
                    else
                    {
                        BeginDraw(p, sel);
                    }
                    return;
                }
            }
            _drag = Drag.NewSelection;
            _anchor = p;
            _moved = false;
            _live = null;
            CaptureMouse();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            Point p = Px(e);
            switch (_drag)
            {
                case Drag.NewSelection:
                    if (!_moved && (Math.Abs(p.X - _anchor.X) > 3 || Math.Abs(p.Y - _anchor.Y) > 3))
                    {
                        _moved = true;
                        Selection = null;
                        _preview = null;
                    }
                    if (_moved)
                    {
                        _live = ScreenshotRules.Clip(ScreenshotRules.Normalize(_anchor.X, _anchor.Y, p.X, p.Y), _bounds);
                        SelectionChanged?.Invoke();
                        InvalidateVisual();
                    }
                    break;
                case Drag.Resize:
                    Selection = ScreenshotRules.Resize(_dragStart, _edge, p.X, p.Y, _bounds);
                    SelectionChanged?.Invoke();
                    InvalidateVisual();
                    break;
                case Drag.Move:
                    Selection = ScreenshotRules.Move(_dragStart, p.X - _anchor.X, p.Y - _anchor.Y, _bounds);
                    SelectionChanged?.Invoke();
                    InvalidateVisual();
                    break;
                case Drag.Draw:
                    ContinueDraw(p);
                    break;
                default:
                    Hover(p);
                    break;
            }
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            base.OnMouseLeftButtonUp(e);
            Point p = Px(e);
            Drag d = _drag;
            _drag = Drag.None;
            if (IsMouseCaptured) ReleaseMouseCapture();
            switch (d)
            {
                case Drag.NewSelection:
                    if (_moved)
                    {
                        RectD? r = _live;
                        _live = null;
                        if (r.HasValue && ScreenshotRules.IsUsable(r.Value))
                        {
                            Selection = r;
                            _snapped = false;
                        }
                        else
                        {
                            Selection = null;
                        }
                    }
                    else if (!Selection.HasValue && _preview.HasValue)
                    {
                        // A click without a drag takes the window under the pointer (or its monitor).
                        Selection = ScreenshotRules.Clip(_preview.Value, _bounds);
                        _snapped = Selection.HasValue;
                        _preview = null;
                    }
                    SelectionChanged?.Invoke();
                    InvalidateVisual();
                    break;
                case Drag.Resize:
                case Drag.Move:
                    SelectionChanged?.Invoke();
                    InvalidateVisual();
                    break;
                case Drag.Draw:
                    EndDraw(p);
                    break;
            }
            Hover(p);
        }

        protected override void OnLostMouseCapture(MouseEventArgs e)
        {
            base.OnLostMouseCapture(e);
            if (_drag == Drag.None) return;
            _drag = Drag.None;
            _live = null;
            _current = null;
            InvalidateVisual();
        }

        private void Hover(Point p)
        {
            if (!Selection.HasValue)
            {
                RectD? hit = WindowAt(p);
                if (hit != _preview)
                {
                    _preview = hit;
                    InvalidateVisual();
                }
                Cursor = Cursors.Cross;
                return;
            }
            RectD sel = Selection.Value;
            Edge? edge = ScreenshotRules.HitEdge(sel, p.X, p.Y, HandleTolerance(sel));
            if (edge.HasValue) Cursor = EdgeCursor(edge.Value);
            else if (ScreenshotRules.Contains(sel, p.X, p.Y))
                Cursor = Tool == null ? Cursors.SizeAll : (Tool == CaptureTool.Text ? Cursors.IBeam : Cursors.Cross);
            else Cursor = Cursors.Cross;
        }

        private static Cursor EdgeCursor(Edge e)
        {
            switch (e)
            {
                case Edge.Left:
                case Edge.Right:
                    return Cursors.SizeWE;
                case Edge.Top:
                case Edge.Bottom:
                    return Cursors.SizeNS;
                case Edge.TopLeft:
                case Edge.BottomRight:
                    return Cursors.SizeNWSE;
                default:
                    return Cursors.SizeNESW;
            }
        }

        private void BeginDraw(Point p, RectD sel)
        {
            if (!Tool.HasValue) return;
            p = ClampTo(p, sel);
            if (Tool.Value == CaptureTool.Text)
            {
                TextRequested?.Invoke(p);
                return;
            }
            _current = new Annotation { Tool = Tool.Value, Color = PenColor, Width = LineWidth };
            _current.Points.Add(p);
            if (Tool.Value != CaptureTool.Pen && Tool.Value != CaptureTool.Highlighter) _current.Points.Add(p);
            _drag = Drag.Draw;
            CaptureMouse();
            InvalidateVisual();
        }

        private void ContinueDraw(Point p)
        {
            if (_current == null || !Selection.HasValue) return;
            p = ClampTo(p, Selection.Value);
            if (_current.Tool == CaptureTool.Pen || _current.Tool == CaptureTool.Highlighter)
            {
                Point last = _current.Points[_current.Points.Count - 1];
                if (Math.Abs(p.X - last.X) + Math.Abs(p.Y - last.Y) >= 1) _current.Points.Add(p);
            }
            else
            {
                _current.Points[1] = p;
            }
            InvalidateVisual();
        }

        private void EndDraw(Point p)
        {
            Annotation? a = _current;
            _current = null;
            if (a != null && Selection.HasValue)
            {
                if (a.Tool != CaptureTool.Pen && a.Tool != CaptureTool.Highlighter) a.Points[1] = ClampTo(p, Selection.Value);
                if (a.Tool == CaptureTool.Mosaic)
                {
                    int block = (int)Math.Round(Blocks[SizeIndex] * Math.Max(1.0, Scale));
                    a = AnnotationPainter.MakeMosaic(_shot, AnnotationPainter.Box(a), block);
                }
                else if (a.Tool == CaptureTool.Rectangle || a.Tool == CaptureTool.Ellipse || a.Tool == CaptureTool.Arrow)
                {
                    Point from = a.Points[0], to = a.Points[1];
                    if (Math.Abs(to.X - from.X) + Math.Abs(to.Y - from.Y) < 3) a = null;
                }
                if (a != null)
                {
                    Items.Add(a);
                    Undone.Clear();
                }
            }
            Changed();
        }

        protected override void OnRender(DrawingContext dc)
        {
            // Transparent, so the whole surface can be hit-tested; the picture itself is a separate element underneath.
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            double inv = 1.0 / Scale;
            dc.PushTransform(new ScaleTransform(inv, inv));
            var full = new Rect(0, 0, _bounds.Width, _bounds.Height);
            RectD? hole = _live ?? Selection ?? _preview;
            Geometry dim = new RectangleGeometry(full);
            if (hole.HasValue)
                dim = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(full), new RectangleGeometry(ToRect(hole.Value)));
            dc.DrawGeometry(DimBrush, null, dim);

            if (Selection.HasValue)
            {
                dc.PushClip(new RectangleGeometry(ToRect(Selection.Value)));
                foreach (Annotation a in Items) AnnotationPainter.Draw(dc, a);
                if (_current != null) DrawCurrent(dc);
                dc.Pop();
            }

            if (hole.HasValue)
            {
                RectD h = hole.Value;
                dc.DrawRectangle(null, new Pen(Theme.Of(Palette.Accent), Math.Max(1.0, Math.Round(Scale))), ToRect(h));
                if (Selection.HasValue) DrawHandles(dc, h);
                DrawReadout(dc, h);
            }
            dc.Pop();
        }

        private void DrawCurrent(DrawingContext dc)
        {
            if (_current == null) return;
            if (_current.Tool == CaptureTool.Mosaic)
            {
                if (_current.Points.Count >= 2)
                    dc.DrawRectangle(null, new Pen(Theme.Of(Palette.Warning), Math.Max(1.0, Math.Round(Scale))) { DashStyle = DashStyles.Dash }, AnnotationPainter.Box(_current));
                return;
            }
            AnnotationPainter.Draw(dc, _current);
        }

        private void DrawHandles(DrawingContext dc, RectD h)
        {
            double size = Math.Max(6.0, 6 * Scale);
            double midX = h.Left + h.Width / 2, midY = h.Top + h.Height / 2;
            double[] xs = { h.Left, midX, h.Right };
            double[] ys = { h.Top, midY, h.Bottom };
            var fill = Theme.Of(Palette.Text);
            var pen = new Pen(Theme.Of(Palette.Accent), 1);
            for (int iy = 0; iy < 3; iy++)
                for (int ix = 0; ix < 3; ix++)
                {
                    if (ix == 1 && iy == 1) continue;
                    dc.DrawRectangle(fill, pen, new Rect(xs[ix] - size / 2, ys[iy] - size / 2, size, size));
                }
        }

        private void DrawReadout(DrawingContext dc, RectD h)
        {
            string text = ((int)Math.Round(h.Width)).ToString(CultureInfo.InvariantCulture) + " x " + ((int)Math.Round(h.Height)).ToString(CultureInfo.InvariantCulture);
            var ft = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, ReadoutFace, 12 * Scale, Theme.Of(Palette.Text), 1.0);
            double padX = 6 * Scale, padY = 3 * Scale;
            double w = ft.Width + 2 * padX, ht = ft.Height + 2 * padY;
            double x = h.Left, y = h.Top - ht - 4 * Scale;
            if (y < 0) y = h.Top + 4 * Scale;
            dc.DrawRoundedRectangle(Theme.Panel(90), null, new Rect(x, y, w, ht), 4 * Scale, 4 * Scale);
            dc.DrawText(ft, new Point(x + padX, y + padY));
        }
    }

    // The full screen overlay. Esc or a right click cancels, a click on a window or a drag picks the area, the toolbar
    // marks it up, copies it, or saves it as a PNG. Nothing is written until Save or Quick save is used.
    internal sealed class CaptureWindow : Window
    {
        private readonly BitmapSource _shot;
        private readonly RectD _virtual;
        private readonly Settings _settings;
        private readonly Action _saveSettings;
        private readonly Action<string> _log;
        private readonly Canvas _root = new Canvas { Background = Brushes.Black };
        private readonly Image _image = new Image();
        private readonly CaptureSurface _surface;
        private readonly Border _bar;
        private readonly Border _toast = new Border();
        private readonly TextBlock _toastText = UiKit.Text("", Palette.Text, 13);
        private readonly Dictionary<CaptureTool, ToolButton> _toolButtons = new Dictionary<CaptureTool, ToolButton>();
        private readonly ToolButton _undo;
        private readonly ToolButton _redo;
        private readonly ColorSwatch _swatch;
        private readonly DispatcherTimer _toastTimer = new DispatcherTimer();
        private TextBox? _textBox;
        private Border? _textHost;
        private Point _textPos;
        private bool _textBusy;
        private bool _done;
        private double _scale = 1;

        public CaptureWindow(BitmapSource shot, RectD virtualScreen, IReadOnlyList<RectD> windows, IReadOnlyList<RectD> monitors,
            Settings settings, Action saveSettings, Action<string> log)
        {
            _shot = shot;
            _virtual = virtualScreen;
            _settings = settings;
            _saveSettings = saveSettings;
            _log = log;

            var bounds = new RectD(0, 0, shot.PixelWidth, shot.PixelHeight);
            _surface = new CaptureSurface(shot, bounds, ToLocal(windows, virtualScreen, bounds), ToLocal(monitors, virtualScreen, bounds));

            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            Background = Brushes.Black;
            Cursor = Cursors.Cross;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            // A first guess; PlaceExactly puts the window on the exact device pixels of the virtual screen.
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = virtualScreen.Left;
            Top = virtualScreen.Top;
            Width = virtualScreen.Width;
            Height = virtualScreen.Height;

            _image.Source = shot;
            _image.Stretch = Stretch.Fill;
            RenderOptions.SetBitmapScalingMode(_image, BitmapScalingMode.NearestNeighbor);

            _swatch = new ColorSwatch(_surface.PenColor, PickColor);
            _undo = new ToolButton(ToolIcon.Undo, "Undo (Ctrl+Z)", () => _surface.Undo());
            _redo = new ToolButton(ToolIcon.Redo, "Redo (Ctrl+Y)", () => _surface.Redo());
            _bar = BuildBar();

            _toast.Background = Theme.Of(Palette.Panel);
            _toast.BorderBrush = Theme.Of(Palette.Border);
            _toast.BorderThickness = new Thickness(1);
            _toast.CornerRadius = new CornerRadius(6);
            _toast.Padding = new Thickness(14, 8, 14, 8);
            _toast.Child = _toastText;
            _toast.Visibility = Visibility.Collapsed;

            _root.Children.Add(_image);
            _root.Children.Add(_surface);
            _root.Children.Add(_bar);
            _root.Children.Add(_toast);
            Content = _root;

            _surface.SelectionChanged += () =>
            {
                CommitText();
                PositionBar();
            };
            _surface.ItemsChanged += UpdateUndoState;
            _surface.TextRequested += BeginText;
            _toastTimer.Tick += (s, e) => OnToastTimer();

            SourceInitialized += (s, e) => PlaceExactly();
            ContentRendered += (s, e) => PlaceExactly();
            Loaded += (s, e) =>
            {
                PlaceExactly();
                ApplyScale();
                Activate();
                IntPtr h = new WindowInteropHelper(this).Handle;
                if (h != IntPtr.Zero) NativeMethods.SetForegroundWindow(h);
                _surface.Focus();
            };
        }

        private static IReadOnlyList<RectD> ToLocal(IReadOnlyList<RectD> list, RectD origin, RectD bounds)
        {
            var result = new List<RectD>();
            foreach (RectD r in list)
            {
                RectD? c = ScreenshotRules.Clip(new RectD(r.Left - origin.Left, r.Top - origin.Top, r.Width, r.Height), bounds);
                if (c.HasValue) result.Add(c.Value);
            }
            return result;
        }

        // The window must cover the virtual screen to the pixel. WPF may have placed it by the DPI of one monitor, so the
        // rectangle is set again in device pixels once the window exists (and again if the DPI changes).
        private void PlaceExactly()
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            if (h == IntPtr.Zero) return;
            NativeMethods.SetWindowPos(h, NativeMethods.HWND_TOPMOST, (int)_virtual.Left, (int)_virtual.Top,
                (int)_virtual.Width, (int)_virtual.Height, NativeMethods.SWP_NOACTIVATE);
        }

        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            PlaceExactly();
            ApplyScale();
        }

        private void ApplyScale()
        {
            double s = VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (!(s > 0)) s = 1;
            _scale = s;
            double w = _shot.PixelWidth / s, h = _shot.PixelHeight / s;
            _image.Width = w;
            _image.Height = h;
            _surface.Width = w;
            _surface.Height = h;
            _surface.Scale = s;
            _surface.InvalidateVisual();
            PositionBar();
        }

        // ---- toolbar ----

        private Border BuildBar()
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            AddTool(row, ToolIcon.Rectangle, CaptureTool.Rectangle, "Rectangle");
            AddTool(row, ToolIcon.Ellipse, CaptureTool.Ellipse, "Ellipse");
            AddTool(row, ToolIcon.Arrow, CaptureTool.Arrow, "Arrow");
            AddTool(row, ToolIcon.Pen, CaptureTool.Pen, "Pen");
            AddTool(row, ToolIcon.Highlighter, CaptureTool.Highlighter, "Highlighter");
            AddTool(row, ToolIcon.Mosaic, CaptureTool.Mosaic, "Mosaic (hide details)");
            AddTool(row, ToolIcon.Text, CaptureTool.Text, "Text");
            row.Children.Add(Separator());
            row.Children.Add(_swatch);
            row.Children.Add(new SizeButton(_surface.SizeIndex, i => _surface.SizeIndex = i));
            row.Children.Add(Separator());
            row.Children.Add(_undo);
            row.Children.Add(_redo);
            row.Children.Add(new ToolButton(ToolIcon.Clear, "Remove all marks", () => _surface.ClearAll()));
            row.Children.Add(Separator());
            row.Children.Add(new ToolButton(ToolIcon.Copy, "Copy to the clipboard (Ctrl+C)", CopyAndClose));
            row.Children.Add(new ToolButton(ToolIcon.QuickSave, "Quick save to " + DefaultFolder(), QuickSave));
            row.Children.Add(new ToolButton(ToolIcon.Save, "Save as... (Ctrl+S)", SaveAs));
            row.Children.Add(new ToolButton(ToolIcon.Close, "Cancel (Esc or right click)", Cancel));
            UpdateUndoState();
            return new Border
            {
                Child = row,
                Background = Theme.Of(Palette.Panel),
                BorderBrush = Theme.Of(Palette.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(4),
                Visibility = Visibility.Collapsed,
            };
        }

        private void AddTool(Panel row, ToolIcon icon, CaptureTool tool, string tip)
        {
            var button = new ToolButton(icon, tip, () => ToggleTool(tool));
            _toolButtons[tool] = button;
            row.Children.Add(button);
        }

        private static UIElement Separator() => new Border
        {
            Width = 1,
            Height = 20,
            Margin = new Thickness(5, 0, 5, 0),
            Background = Theme.Of(Palette.Border),
        };

        private void ToggleTool(CaptureTool tool)
        {
            CommitText();
            CaptureTool? next = _surface.Tool == tool ? (CaptureTool?)null : tool;
            _surface.SetTool(next);
            foreach (KeyValuePair<CaptureTool, ToolButton> kv in _toolButtons) kv.Value.IsOn = next == kv.Key;
        }

        private void UpdateUndoState()
        {
            _undo.SetEnabled(_surface.Items.Count > 0);
            _redo.SetEnabled(_surface.Undone.Count > 0);
        }

        // The toolbar sits below the selection, right aligned; above it when there is no room below, inside as a last resort.
        private void PositionBar()
        {
            if (_done) return;
            if (!_surface.Selection.HasValue)
            {
                _bar.Visibility = Visibility.Collapsed;
                return;
            }
            _bar.Visibility = Visibility.Visible;
            Place(_bar);
        }

        private void Place(FrameworkElement element)
        {
            if (!_surface.Selection.HasValue) return;
            RectD sel = _surface.Selection.Value;
            element.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size d = element.DesiredSize;
            double s = _scale;
            double winW = _shot.PixelWidth / s, winH = _shot.PixelHeight / s;
            double top = sel.Top / s, bottom = sel.Bottom / s, right = sel.Right / s;
            double x = Math.Min(Math.Max(4, right - d.Width), winW - d.Width - 4);
            double y = bottom + 8;
            if (y + d.Height > winH - 4) y = top - d.Height - 8;
            if (y < 4) y = bottom - d.Height - 8;
            Canvas.SetLeft(element, Math.Max(0, x));
            Canvas.SetTop(element, Math.Max(4, y));
        }

        // ---- text ----

        private void BeginText(Point px)
        {
            CommitText();
            double s = _scale;
            string color = _surface.PenColor;
            var box = new TextBox
            {
                Background = Brushes.Transparent,
                Foreground = Theme.Of(color),
                CaretBrush = Theme.Of(color),
                SelectionBrush = Theme.Of(Palette.Accent),
                BorderThickness = new Thickness(0),
                Padding = new Thickness(0),
                FontFamily = UiKit.Font,
                FontSize = _surface.FontSizePx / s,
                MinWidth = 40,
                MaxLength = 200,
                AcceptsReturn = false,
            };
            var host = new Border
            {
                BorderBrush = Theme.Of(Palette.Accent),
                BorderThickness = new Thickness(1),
                Padding = new Thickness(2),
                Child = box,
            };
            Canvas.SetLeft(host, px.X / s - 3);
            Canvas.SetTop(host, px.Y / s - 3);
            box.KeyDown += (o, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    CommitText();
                    e.Handled = true;
                }
                else if (e.Key == Key.Escape)
                {
                    CancelText();
                    e.Handled = true;
                }
            };
            box.LostKeyboardFocus += (o, e) => CommitText();
            box.ContextMenuOpening += (o, e) => e.Handled = true;
            _textBox = box;
            _textHost = host;
            _textPos = px;
            _root.Children.Add(host);
            box.Focus();
            Keyboard.Focus(box);
        }

        private void CommitText() => EndText(true);

        private void CancelText() => EndText(false);

        private void EndText(bool keep)
        {
            if (_textBox == null || _textBusy) return;
            _textBusy = true;
            try
            {
                string text = _textBox.Text.Trim();
                Border? host = _textHost;
                _textBox = null;
                _textHost = null;
                if (host != null) _root.Children.Remove(host);
                if (keep && text.Length > 0) _surface.AddText(_textPos, text);
            }
            finally
            {
                _textBusy = false;
            }
        }

        // ---- color ----

        private void PickColor()
        {
            CommitText();
            var popup = new ColorPopup(_surface.PenColor, "Annotation color") { Owner = this };
            Point below = UiKit.ScreenDipBelow(_swatch);
            popup.WindowStartupLocation = WindowStartupLocation.Manual;
            popup.Left = below.X;
            popup.Top = below.Y + 4;
            // When the toolbar is in the lower part of the screen the picker opens above it, where there is room.
            if (Canvas.GetTop(_bar) > _shot.PixelHeight / _scale * 0.55)
            {
                double swatchTop = below.Y - _swatch.ActualHeight;
                popup.Loaded += (o, e) => popup.Top = Math.Max(0, swatchTop - popup.ActualHeight - 4);
            }
            popup.ShowDialog();
            if (popup.Result == null) return;
            _surface.PenColor = popup.Result;
            _swatch.Color = popup.Result;
        }

        // ---- keys and mouse ----

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled || _textBox != null || _done) return;   // while typing text, the text box gets the keys
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            bool shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (e.Key == Key.Escape)
            {
                Cancel();
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.Z)
            {
                if (shift) _surface.Redo();
                else _surface.Undo();
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.Y)
            {
                _surface.Redo();
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.C)
            {
                CopyAndClose();
                e.Handled = true;
            }
            else if (ctrl && e.Key == Key.S)
            {
                SaveAs();
                e.Handled = true;
            }
        }

        // A right click anywhere on the overlay does what Esc does.
        protected override void OnPreviewMouseRightButtonUp(MouseButtonEventArgs e)
        {
            base.OnPreviewMouseRightButtonUp(e);
            e.Handled = true;
            Cancel();
        }

        // Esc and right click: first a text being typed, then the whole screenshot.
        private void Cancel()
        {
            if (_textBox != null)
            {
                CancelText();
                return;
            }
            Close();
        }

        // ---- output ----

        private string DefaultFolder()
        {
            string folder = _settings.ScreenshotFolder.Trim();
            return folder.Length > 0 ? folder : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        }

        // The selected area with every mark on it, as the picture that is saved or copied.
        private BitmapSource RenderResult()
        {
            if (!_surface.Selection.HasValue) throw new InvalidOperationException("Nothing is selected.");
            (int x, int y, int w, int h) = ScreenshotRules.ToPixels(_surface.Selection.Value, _shot.PixelWidth, _shot.PixelHeight);
            if (w < 1 || h < 1) throw new InvalidOperationException("The selection is empty.");
            var visual = new DrawingVisual();
            RenderOptions.SetBitmapScalingMode(visual, BitmapScalingMode.NearestNeighbor);
            using (DrawingContext dc = visual.RenderOpen())
            {
                dc.DrawImage(new CroppedBitmap(_shot, new Int32Rect(x, y, w, h)), new Rect(0, 0, w, h));
                dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h)));
                dc.PushTransform(new TranslateTransform(-x, -y));
                foreach (Annotation a in _surface.Items) AnnotationPainter.Draw(dc, a);
                dc.Pop();
                dc.Pop();
            }
            var target = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            target.Render(visual);
            target.Freeze();
            return target;
        }

        private static void WritePng(BitmapSource image, string path, bool overwrite)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            string? dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            using (var fs = new FileStream(path, overwrite ? FileMode.Create : FileMode.CreateNew, FileAccess.Write))
                encoder.Save(fs);
        }

        private static void SetClipboard(BitmapSource image)
        {
            for (int attempt = 0; ; attempt++)
            {
                try
                {
                    Clipboard.SetImage(image);
                    return;
                }
                catch (System.Runtime.InteropServices.COMException)
                {
                    if (attempt >= 4) throw;
                    System.Threading.Thread.Sleep(40);   // another program has the clipboard open for a moment
                }
            }
        }

        private static string Short(string text) => text.Length <= 90 ? text : text.Substring(0, 90) + "...";

        private bool Ready()
        {
            if (_done || !_surface.Selection.HasValue) return false;
            CommitText();
            return true;
        }

        private void CopyAndClose()
        {
            if (!Ready()) return;
            try
            {
                SetClipboard(RenderResult());
                Toast("Copied to the clipboard", Palette.Text, true);
            }
            catch (Exception ex)
            {
                _log("E-SHOT");
                Toast("Could not copy: " + Short(ex.Message), Palette.Warning, false);
            }
        }

        private void QuickSave()
        {
            if (!Ready()) return;
            try
            {
                string folder = DefaultFolder();
                string path = ScreenshotRules.UniquePath(folder, ScreenshotRules.FileName(DateTime.Now), File.Exists);
                WritePng(RenderResult(), path, false);
                Toast("Saved " + Path.GetFileName(path) + " in " + folder, Palette.Text, true);
            }
            catch (Exception ex)
            {
                _log("E-SHOT");
                Toast("Could not save: " + Short(ex.Message), Palette.Warning, false);
            }
        }

        private void SaveAs()
        {
            if (!Ready()) return;
            string start = _settings.ScreenshotLastFolder.Length > 0 && Directory.Exists(_settings.ScreenshotLastFolder)
                ? _settings.ScreenshotLastFolder
                : DefaultFolder();
            try
            {
                string? path = SaveDialog.AskPng(this, start, ScreenshotRules.FileName(DateTime.Now));
                if (path == null) return;
                WritePng(RenderResult(), path, true);
                string? dir = Path.GetDirectoryName(path);
                if (ScreenshotRules.IsFolderText(dir) && dir.Length > 0 && dir != _settings.ScreenshotLastFolder)
                {
                    _settings.ScreenshotLastFolder = dir;
                    _saveSettings();
                }
                Toast("Saved " + Path.GetFileName(path), Palette.Text, true);
            }
            catch (Exception ex)
            {
                _log("E-SHOT");
                Toast("Could not save: " + Short(ex.Message), Palette.Warning, false);
            }
        }

        // A short message where the toolbar was. After a success the screenshot closes by itself; after a problem the
        // toolbar comes back so it can be tried again.
        private void Toast(string text, string color, bool thenClose)
        {
            _toastText.Text = text;
            _toastText.Foreground = Theme.Of(color);
            _bar.Visibility = Visibility.Collapsed;
            _toast.Visibility = Visibility.Visible;
            Place(_toast);
            _done = thenClose;
            _toastTimer.Stop();
            _toastTimer.Tag = thenClose;
            _toastTimer.Interval = TimeSpan.FromMilliseconds(thenClose ? 1000 : 2600);
            _toastTimer.Start();
        }

        private void OnToastTimer()
        {
            _toastTimer.Stop();
            if (_toastTimer.Tag is bool close && close)
            {
                Close();
                return;
            }
            _toast.Visibility = Visibility.Collapsed;
            PositionBar();
        }
    }
}
