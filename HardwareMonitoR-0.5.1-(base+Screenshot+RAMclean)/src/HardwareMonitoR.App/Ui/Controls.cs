using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // Default WPF controls are light. Everything here is built from Border, TextBlock and TextBox with theme brushes.
    internal static class UiKit
    {
        public static readonly FontFamily Font = new FontFamily("Segoe UI");

        public static TextBlock Text(string text, string color, double size = 12, FontWeight? weight = null) => new TextBlock
        {
            Text = text,
            Foreground = Theme.Of(color),
            FontFamily = Font,
            FontSize = size,
            FontWeight = weight ?? FontWeights.Normal,
            VerticalAlignment = VerticalAlignment.Center,
            TextTrimming = TextTrimming.CharacterEllipsis,
        };

        public static Point ScreenDipBelow(FrameworkElement e)
        {
            double scale = VisualTreeHelper.GetDpi(e).DpiScaleX;
            Point p = e.PointToScreen(new Point(0, e.ActualHeight));
            return new Point(p.X / scale, p.Y / scale);
        }
    }

    public sealed class ThemedButton : Border
    {
        private readonly TextBlock _label;
        private readonly Action _click;
        private bool _enabled = true;

        public ThemedButton(string text, Action click, double minWidth = 64)
        {
            _click = click;
            _label = UiKit.Text(text, Palette.Text);
            _label.HorizontalAlignment = HorizontalAlignment.Center;
            _label.Margin = new Thickness(10, 0, 10, 0);
            Child = _label;
            MinWidth = minWidth;
            Height = 26;
            Margin = new Thickness(0, 0, 6, 0);
            CornerRadius = new CornerRadius(4);
            BorderThickness = new Thickness(1);
            BorderBrush = Theme.Of(Palette.Border);
            Background = Theme.Of(Palette.Panel);
            Cursor = Cursors.Hand;
            MouseEnter += (s, e) => { if (_enabled) Background = Theme.Of(Palette.Border); };
            MouseLeave += (s, e) => Background = Theme.Of(Palette.Panel);
            MouseLeftButtonUp += (s, e) =>
            {
                if (_enabled) _click();
            };
        }

        public void SetEnabled(bool on)
        {
            _enabled = on;
            _label.Foreground = Theme.Of(on ? Palette.Text : Palette.TextDim);
            Cursor = on ? Cursors.Hand : Cursors.Arrow;
        }
    }

    public sealed class ThemedCheck : StackPanel
    {
        private readonly Border _box = new Border();
        private readonly TextBlock _tick = UiKit.Text("", Palette.Accent);
        private readonly TextBlock _label;
        private readonly Action<bool> _changed;
        private bool _checked;
        private bool _enabled = true;

        public ThemedCheck(string text, bool isChecked, Action<bool> changed)
        {
            _changed = changed;
            _checked = isChecked;
            Orientation = Orientation.Horizontal;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            Margin = new Thickness(0, 2, 0, 2);
            _box.Width = 16;
            _box.Height = 16;
            _box.BorderBrush = Theme.Of(Palette.TextDim);
            _box.BorderThickness = new Thickness(1);
            _box.CornerRadius = new CornerRadius(3);
            _tick.HorizontalAlignment = HorizontalAlignment.Center;
            _box.Child = _tick;
            _label = UiKit.Text(text, Palette.Text);
            _label.Margin = new Thickness(8, 0, 0, 0);
            Children.Add(_box);
            Children.Add(_label);
            Refresh();
            // A row that can be dragged must not take the press that belongs to this check box.
            MouseLeftButtonDown += (s, e) => e.Handled = true;
            MouseLeftButtonUp += (s, e) =>
            {
                if (!_enabled) return;
                _checked = !_checked;
                Refresh();
                _changed(_checked);
            };
        }

        public bool IsChecked
        {
            get => _checked;
            set
            {
                _checked = value;
                Refresh();
            }
        }

        public void SetEnabled(bool on)
        {
            _enabled = on;
            _label.Foreground = Theme.Of(on ? Palette.Text : Palette.TextDim);
            Cursor = on ? Cursors.Hand : Cursors.Arrow;
        }

        private void Refresh() => _tick.Text = _checked ? "✓" : "";
    }

    public sealed class ThemedDropdown : Border
    {
        private readonly TextBlock _text = UiKit.Text("", Palette.Text);
        private readonly Action<int> _selected;
        private IReadOnlyList<string> _items;
        private int _index;

        public ThemedDropdown(IReadOnlyList<string> items, int selected, Action<int> onSelected, double width = 110)
        {
            _items = items;
            _index = selected;
            _selected = onSelected;
            Width = width;
            Height = 26;
            Margin = new Thickness(0, 0, 6, 0);
            CornerRadius = new CornerRadius(4);
            BorderThickness = new Thickness(1);
            BorderBrush = Theme.Of(Palette.Border);
            Background = Theme.Of(Palette.Panel);
            Cursor = Cursors.Hand;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            _text.Margin = new Thickness(8, 0, 4, 0);
            var arrow = UiKit.Text("▾", Palette.TextDim);
            arrow.Margin = new Thickness(0, 0, 8, 0);
            Grid.SetColumn(arrow, 1);
            grid.Children.Add(_text);
            grid.Children.Add(arrow);
            Child = grid;
            ShowSelected();
            MouseLeftButtonUp += (s, e) => Open();
        }

        public int SelectedIndex => _index;

        public void SetItems(IReadOnlyList<string> items, int selected)
        {
            _items = items;
            _index = selected;
            ShowSelected();
        }

        public void Select(int index)
        {
            _index = index;
            ShowSelected();
        }

        private void ShowSelected() => _text.Text = _index >= 0 && _index < _items.Count ? _items[_index] : "";

        private void Open()
        {
            if (_items.Count == 0) return;
            var models = new List<MenuItemModel>();
            for (int i = 0; i < _items.Count; i++)
            {
                int k = i;
                models.Add(new MenuItemModel(_items[i], i == _index, () =>
                {
                    _index = k;
                    ShowSelected();
                    _selected(k);
                }, null));
            }
            new ThemedMenu(models).ShowAt(UiKit.ScreenDipBelow(this));
        }
    }

    public sealed class ThemedField : Border
    {
        public TextBox Box { get; } = new TextBox();

        public ThemedField(string text, double width, Action<string>? changed = null)
        {
            Width = width;
            Height = 26;
            Margin = new Thickness(0, 0, 6, 0);
            CornerRadius = new CornerRadius(4);
            BorderThickness = new Thickness(1);
            BorderBrush = Theme.Of(Palette.Border);
            Background = Theme.Of(Palette.Panel);
            Box.Text = text;
            Box.Background = Brushes.Transparent;
            Box.Foreground = Theme.Of(Palette.Text);
            Box.CaretBrush = Theme.Of(Palette.Text);
            Box.SelectionBrush = Theme.Of(Palette.Accent);
            Box.BorderThickness = new Thickness(0);
            Box.FontFamily = UiKit.Font;
            Box.FontSize = 12;
            Box.VerticalContentAlignment = VerticalAlignment.Center;
            Box.Padding = new Thickness(6, 0, 6, 0);
            Box.MaxLength = 260;
            if (changed != null) Box.TextChanged += (s, e) => changed(Box.Text);
            Child = Box;
        }

        public string Text
        {
            get => Box.Text;
            set => Box.Text = value;
        }
    }

    // A small bin icon that deletes the thing beside it. Drawn, so it takes the theme colors; red under the pointer.
    public sealed class BinButton : FrameworkElement
    {
        private static readonly Pen Idle = MakePen(Palette.TextDim);
        private static readonly Pen Hot = MakePen(Palette.Alert);
        private readonly Action _click;
        private bool _hover;
        private bool _pressed;

        public BinButton(Action click)
        {
            _click = click;
            Width = 22;
            Height = 22;
            Cursor = Cursors.Hand;
        }

        private static Pen MakePen(string color)
        {
            var pen = new Pen(Theme.Of(color), 1.4) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
            pen.Freeze();
            return pen;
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
            _pressed = false;
            InvalidateVisual();
        }

        // The press is taken here so the row around the icon does not start a drag.
        protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
        {
            _pressed = true;
            e.Handled = true;
        }

        protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
        {
            bool fire = _pressed;
            _pressed = false;
            e.Handled = true;
            if (fire) _click();
        }

        protected override void OnRender(DrawingContext dc)
        {
            Pen pen = _hover ? Hot : Idle;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, ActualWidth, ActualHeight));
            dc.DrawLine(pen, new Point(4.5, 7), new Point(17.5, 7));                  // lid
            dc.DrawRectangle(null, pen, new Rect(8.5, 4, 5, 3));                       // handle
            dc.DrawLine(pen, new Point(6, 9.5), new Point(7.2, 18));                   // body: left side
            dc.DrawLine(pen, new Point(7.2, 18), new Point(14.8, 18));                 // body: bottom
            dc.DrawLine(pen, new Point(14.8, 18), new Point(16, 9.5));                 // body: right side
            dc.DrawLine(pen, new Point(9.5, 11), new Point(9.8, 16));                  // ribs
            dc.DrawLine(pen, new Point(12.5, 11), new Point(12.2, 16));
        }
    }

    // Drag a row to another place in its list. The rows are Borders of one fixed pitch (height plus gap), the only
    // children of one panel. A press and release without a drag is reported as a click. While dragging, the row
    // being moved dims and a bar shows where it will land. Rows must not be recreated until the callbacks return.
    public sealed class DragReorder
    {
        private readonly Panel _host;
        private readonly double _pitch;
        private readonly Action<int, int> _moved;
        private readonly Action<int>? _clicked;
        private readonly List<Border> _rows = new List<Border>();
        private int _from = -1;
        private int _target = -1;
        private bool _dragging;
        private Point _start;

        public DragReorder(Panel host, double pitch, Action<int, int> moved, Action<int>? clicked)
        {
            _host = host;
            _pitch = pitch;
            _moved = moved;
            _clicked = clicked;
        }

        // Forget the rows; call before the panel is filled again.
        public void Clear() => _rows.Clear();

        public void Add(Border row)
        {
            int index = _rows.Count;
            _rows.Add(row);
            row.MouseLeftButtonDown += (s, e) =>
            {
                _from = index;
                _target = index;
                _dragging = false;
                _start = e.GetPosition(_host);
                row.CaptureMouse();
                e.Handled = true;
            };
            row.MouseMove += (s, e) =>
            {
                if (_from != index || !row.IsMouseCaptured || e.LeftButton != MouseButtonState.Pressed) return;
                Point p = e.GetPosition(_host);
                if (!_dragging && Math.Abs(p.Y - _start.Y) < 5) return;
                _dragging = true;
                _target = Math.Max(0, Math.Min(_rows.Count - 1, (int)Math.Floor(p.Y / _pitch)));
                Show();
            };
            row.MouseLeftButtonUp += (s, e) =>
            {
                if (_from != index) return;
                int from = _from;
                int target = _target;
                bool wasDragging = _dragging;
                Reset();
                if (row.IsMouseCaptured) row.ReleaseMouseCapture();
                e.Handled = true;
                if (wasDragging)
                {
                    if (target != from) _moved(from, target);
                }
                else
                {
                    _clicked?.Invoke(from);
                }
            };
            row.LostMouseCapture += (s, e) => Reset();
        }

        private void Show()
        {
            for (int i = 0; i < _rows.Count; i++)
            {
                var r = _rows[i];
                r.Opacity = i == _from ? 0.55 : 1.0;
                if (i == _target && _target != _from)
                {
                    r.BorderBrush = Theme.Of(Palette.Accent);
                    r.BorderThickness = _target > _from ? new Thickness(0, 0, 0, 2) : new Thickness(0, 2, 0, 0);
                }
                else
                {
                    r.BorderThickness = new Thickness(0);
                }
            }
        }

        private void Reset()
        {
            _from = -1;
            _target = -1;
            _dragging = false;
            foreach (var r in _rows)
            {
                r.Opacity = 1.0;
                r.BorderThickness = new Thickness(0);
            }
        }
    }

    // A vertical list that scrolls with the mouse wheel; no visible scroll bar.
    public sealed class ScrollList : ScrollViewer
    {
        public StackPanel Stack { get; } = new StackPanel();

        public ScrollList()
        {
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden;
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            Content = Stack;
            Focusable = false;
        }

        public void Clear() => Stack.Children.Clear();

        public void Add(UIElement e) => Stack.Children.Add(e);
    }
}
