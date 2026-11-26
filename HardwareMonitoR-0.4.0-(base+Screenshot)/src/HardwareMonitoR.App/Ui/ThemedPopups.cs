using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using HardwareMonitoR.App.Platform;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    public sealed record MenuItemModel(string Text, bool IsChecked, Action? Click, IReadOnlyList<MenuItemModel>? Children);

    public sealed class ThemedMenu : Window
    {
        private const double RowHeight = 26;
        private readonly ThemedMenu? _parent;
        private readonly Border _frame = new Border();
        private readonly StackPanel _stack = new StackPanel();
        private ThemedMenu? _child;
        private bool _closing;

        public ThemedMenu(IReadOnlyList<MenuItemModel> items) : this(items, null) { }

        private ThemedMenu(IReadOnlyList<MenuItemModel> items, ThemedMenu? parent)
        {
            _parent = parent;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            UseLayoutRounding = true;

            _frame.Background = Theme.Of(Palette.Panel);
            _frame.BorderBrush = Theme.Of(Palette.Border);
            _frame.BorderThickness = new Thickness(1);
            _frame.CornerRadius = new CornerRadius(6);
            _frame.Padding = new Thickness(0, 4, 0, 4);
            _frame.Child = _stack;
            Content = _frame;

            foreach (var item in items) _stack.Children.Add(BuildRow(item));

            Deactivated += (s, e) => Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(CheckFocusLost));
            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) CloseAll();
            };
        }

        private UIElement BuildRow(MenuItemModel item)
        {
            var row = new Border
            {
                Height = RowHeight,
                MinWidth = 220,
                Background = Brushes.Transparent,
                Cursor = Cursors.Arrow,
            };
            // A row with no action and no sub-menu is an information line (the version): dim, no hover, no click.
            bool info = item.Click == null && item.Children == null;
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(24) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(20) });

            var check = new TextBlock
            {
                Text = item.IsChecked ? "✓" : "",
                Foreground = Theme.Of(Palette.Accent),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var text = new TextBlock
            {
                Text = item.Text,
                Foreground = Theme.Of(info ? Palette.TextDim : Palette.Text),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(2, 0, 8, 0),
            };
            var arrow = new TextBlock
            {
                Text = item.Children != null ? "›" : "",
                Foreground = Theme.Of(Palette.TextDim),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 14,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            Grid.SetColumn(check, 0);
            Grid.SetColumn(text, 1);
            Grid.SetColumn(arrow, 2);
            grid.Children.Add(check);
            grid.Children.Add(text);
            grid.Children.Add(arrow);
            row.Child = grid;

            row.MouseEnter += (s, e) =>
            {
                if (info) { CloseChild(); return; }
                row.Background = Theme.Of(Palette.Border);
                CloseChild();
                if (item.Children != null && item.Children.Count > 0) OpenChild(item.Children, row);
            };
            row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (s, e) =>
            {
                if (info || item.Children != null) return;
                var click = item.Click;
                CloseAll();
                if (click != null) Dispatcher.BeginInvoke(DispatcherPriority.Background, click);
            };
            return row;
        }

        private void OpenChild(IReadOnlyList<MenuItemModel> children, Border row)
        {
            var child = new ThemedMenu(children, this);
            _child = child;
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            Point rowTopLeftPx = row.PointToScreen(new Point(0, 0));
            child.Owner = this;
            child.Place(Left + ActualWidth - 2, rowTopLeftPx.Y / scale - 4, Left + 2);
        }

        private void CloseChild()
        {
            var c = _child;
            _child = null;
            if (c != null) c.CloseSelf();
        }

        private void CloseSelf()
        {
            if (_closing) return;
            _closing = true;
            CloseChild();
            try { Close(); } catch (InvalidOperationException) { /* already closing */ }
        }

        public void CloseAll()
        {
            ThemedMenu root = this;
            while (root._parent != null) root = root._parent;
            root.CloseSelf();
        }

        private void CheckFocusLost()
        {
            if (_closing) return;
            ThemedMenu root = this;
            while (root._parent != null) root = root._parent;
            for (ThemedMenu? m = root; m != null; m = m._child)
                if (m.IsActive) return;
            CloseAll();
        }

        private static RectD AreaFor(Point p)
        {
            var all = Displays.All();
            foreach (var a in all)
                if (p.X >= a.Left && p.X <= a.Right && p.Y >= a.Top && p.Y <= a.Bottom) return a;
            return Displays.Primary();
        }

        private void Place(double x, double y, double altX)
        {
            _frame.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = _frame.DesiredSize;
            RectD area = AreaFor(new Point(x, y));
            double left = x;
            if (left + size.Width > area.Right) left = Math.Max(area.Left, altX - size.Width);
            double top = y;
            if (top + size.Height > area.Bottom) top = y - size.Height;
            top = Math.Max(area.Top, Math.Min(top, area.Bottom - size.Height));
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = left;
            Top = top;
            Show();
            if (_parent == null) Activate();
        }

        public void ShowAt(Point screenDip)
        {
            Place(screenDip.X, screenDip.Y, screenDip.X);
        }
    }

    public sealed class RemoveDialog : Window
    {
        private readonly Border _box = new Border();
        private readonly TextBlock _tick = new TextBlock();
        private bool _saveCopy;

        public bool Confirmed { get; private set; }
        public bool SaveCopy => _saveCopy;

        public RemoveDialog(string rootPath, bool hasData, IReadOnlyList<string> services)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            Width = 460;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Of(Palette.Panel);
            BorderBrush = Theme.Of(Palette.Border);
            BorderThickness = new Thickness(1);

            var panel = new StackPanel { Margin = new Thickness(20) };
            panel.Children.Add(new TextBlock
            {
                Text = "Remove HardwareMonitoR and everything it created?",
                Foreground = Theme.Of(Palette.Text),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 16,
                FontWeight = FontWeights.SemiBold,
                TextWrapping = TextWrapping.Wrap,
            });
            string list = "This will delete: the HardwareMonitoR folder at " + rootPath
                + "; your settings, presets and logs in its data folder; the Windows scheduled task HardwareMonitoR";
            if (services.Count > 0) list += "; the driver services recorded by the sensor library (" + string.Join(", ", services) + ")";
            list += ". It also restores the old permissions of the bin folder.";
            panel.Children.Add(new TextBlock
            {
                Text = list,
                Foreground = Theme.Of(Palette.TextDim),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                TextWrapping = TextWrapping.Wrap,
                Margin = new Thickness(0, 10, 0, 0),
            });

            if (hasData) panel.Children.Add(BuildCheckbox());

            var buttons = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 18, 0, 0),
            };
            var remove = MakeButton("Remove", Palette.Accent, Palette.Panel);
            var cancel = MakeButton("Cancel", Palette.Border, Palette.Text);
            remove.Click += (s, e) =>
            {
                Confirmed = true;
                Close();
            };
            cancel.Click += (s, e) =>
            {
                Confirmed = false;
                Close();
            };
            cancel.IsCancel = true;
            cancel.IsDefault = true;
            buttons.Children.Add(remove);
            buttons.Children.Add(cancel);
            panel.Children.Add(buttons);
            Content = panel;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape)
                {
                    Confirmed = false;
                    Close();
                }
            };
            Loaded += (s, e) => cancel.Focus();
        }

        private UIElement BuildCheckbox()
        {
            var row = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                Margin = new Thickness(0, 14, 0, 0),
                Cursor = Cursors.Hand,
                Background = Brushes.Transparent,
            };
            _box.Width = 16;
            _box.Height = 16;
            _box.BorderBrush = Theme.Of(Palette.TextDim);
            _box.BorderThickness = new Thickness(1);
            _box.CornerRadius = new CornerRadius(3);
            _tick.Text = "";
            _tick.Foreground = Theme.Of(Palette.Accent);
            _tick.FontSize = 12;
            _tick.HorizontalAlignment = HorizontalAlignment.Center;
            _tick.VerticalAlignment = VerticalAlignment.Center;
            _box.Child = _tick;
            row.Children.Add(_box);
            row.Children.Add(new TextBlock
            {
                Text = "Save a copy of my data first",
                Foreground = Theme.Of(Palette.Text),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Margin = new Thickness(8, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            });
            row.MouseLeftButtonUp += (s, e) =>
            {
                _saveCopy = !_saveCopy;
                _tick.Text = _saveCopy ? "✓" : "";
            };
            return row;
        }

        private static Button MakeButton(string text, string bgHex, string fgHex)
        {
            var template = new ControlTemplate(typeof(Button));
            var border = new FrameworkElementFactory(typeof(Border));
            border.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            border.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            border.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness") { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            border.AppendChild(presenter);
            template.VisualTree = border;

            var b = new Button
            {
                Content = text,
                Template = template,
                Background = Theme.Of(bgHex),
                Foreground = Theme.Of(fgHex),
                BorderBrush = Theme.Of(bgHex),
                BorderThickness = new Thickness(2),
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Width = 92,
                Height = 30,
                Margin = new Thickness(8, 0, 0, 0),
            };
            b.GotKeyboardFocus += (s, e) => b.BorderBrush = Theme.Of(Palette.Text);
            b.LostKeyboardFocus += (s, e) => b.BorderBrush = Theme.Of(bgHex);
            return b;
        }
    }

    // A small themed dialog with one text box. Result is null when cancelled.
    public sealed class PromptDialog : Window
    {
        public string? Result { get; private set; }

        public PromptDialog(string title, string label, string initial, IReadOnlyList<string> suggestions)
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.Height;
            Width = 480;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Background = Theme.Of(Palette.Panel);
            BorderBrush = Theme.Of(Palette.Border);
            BorderThickness = new Thickness(1);

            var panel = new StackPanel { Margin = new Thickness(18) };
            panel.Children.Add(UiKit.Text(title, Palette.Text, 15, FontWeights.SemiBold));
            var lab = UiKit.Text(label, Palette.TextDim);
            lab.Margin = new Thickness(0, 10, 0, 4);
            panel.Children.Add(lab);

            var field = new ThemedField(initial, 440);
            field.Margin = new Thickness(0);
            field.HorizontalAlignment = HorizontalAlignment.Left;
            panel.Children.Add(field);
            var box = field.Box;
            box.SelectionStart = box.Text.Length;

            if (suggestions.Count > 0)
            {
                var sug = new StackPanel { Margin = new Thickness(0, 8, 0, 0) };
                foreach (string item in suggestions.Take(20))
                {
                    string value = item;
                    var row = new Border { Padding = new Thickness(4, 2, 4, 2), Background = Brushes.Transparent, Cursor = Cursors.Hand };
                    row.Child = UiKit.Text(value, Palette.TextDim, 11);
                    row.MouseEnter += (s, e) => row.Background = Theme.Of(Palette.Border);
                    row.MouseLeave += (s, e) => row.Background = Brushes.Transparent;
                    row.MouseLeftButtonUp += (s, e) =>
                    {
                        box.Text = value;
                        box.CaretIndex = box.Text.Length;
                        box.Focus();
                    };
                    sug.Children.Add(row);
                }
                var scroll = new ScrollList { MaxHeight = 150 };
                scroll.Add(sug);
                panel.Children.Add(scroll);
            }

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            buttons.Children.Add(new ThemedButton("OK", () => { Result = box.Text.Trim(); Close(); }));
            buttons.Children.Add(new ThemedButton("Cancel", () => { Result = null; Close(); }));
            panel.Children.Add(buttons);
            Content = panel;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { Result = null; Close(); }
                else if (e.Key == Key.Enter) { Result = box.Text.Trim(); Close(); }
            };
            Loaded += (s, e) =>
            {
                box.Focus();
                box.CaretIndex = box.Text.Length;
            };
        }
    }

    // Picks a line color with a color field and a hue bar, a hex box and the 12 quick swatches. Every color is allowed:
    // nothing is checked or refused. Result is null when cancelled.
    public sealed class ColorPopup : Window
    {
        private const double AreaWidth = 240;
        private const double AreaHeight = 150;
        private const double HueHeight = 16;
        private const double Thumb = 12;

        private readonly Border _areaBase = new Border();
        private readonly Border _areaThumb = new Border();
        private readonly Border _hueThumb = new Border();
        private readonly Border _preview = new Border();
        private readonly ThemedField _hexField;
        private double _h;
        private double _s;
        private double _v;
        private string _hex;
        private bool _writingText;

        public string? Result { get; private set; }

        public ColorPopup(string current, string title = "Line color")
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Topmost = true;
            SizeToContent = SizeToContent.WidthAndHeight;
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            Background = Theme.Of(Palette.Panel);
            BorderBrush = Theme.Of(Palette.Border);
            BorderThickness = new Thickness(1);

            _hex = Palette.Normalize(current) ?? Palette.Swatches[0];
            var start = Palette.ToHsv(_hex);
            _h = start.H;
            _s = start.S;
            _v = start.V;

            var panel = new StackPanel { Margin = new Thickness(14), Width = AreaWidth };
            panel.Children.Add(UiKit.Text(title, Palette.Text, 14, FontWeights.SemiBold));

            // The color field: saturation grows to the right, value falls downwards.
            var area = new Grid { Width = AreaWidth, Height = AreaHeight, Margin = new Thickness(0, 10, 0, 0), Cursor = Cursors.Cross, ClipToBounds = true };
            area.Children.Add(_areaBase);
            area.Children.Add(new Border
            {
                Background = Gradient(new Point(0, 0), new Point(1, 0),
                    (Color.FromArgb(255, 255, 255, 255), 0), (Color.FromArgb(0, 255, 255, 255), 1)),
            });
            area.Children.Add(new Border
            {
                Background = Gradient(new Point(0, 0), new Point(0, 1),
                    (Color.FromArgb(0, 0, 0, 0), 0), (Color.FromArgb(255, 0, 0, 0), 1)),
            });
            var areaCanvas = new Canvas { IsHitTestVisible = false };
            StyleThumb(_areaThumb, Thumb, Thumb);
            areaCanvas.Children.Add(_areaThumb);
            area.Children.Add(areaCanvas);
            WireDrag(area, p =>
            {
                _s = Clamp01(p.X / AreaWidth);
                _v = 1 - Clamp01(p.Y / AreaHeight);
                Apply(true);
            });
            panel.Children.Add(area);

            // The hue bar.
            var hue = new Grid { Width = AreaWidth, Height = HueHeight, Margin = new Thickness(0, 10, 0, 0), Cursor = Cursors.Hand };
            var hueStops = new List<(Color, double)>();
            for (int i = 0; i <= 6; i++) hueStops.Add((Theme.ColorOf(Palette.FromHsv(i * 60, 1, 1)), i / 6.0));
            hue.Children.Add(new Border { CornerRadius = new CornerRadius(3), Background = Gradient(new Point(0, 0), new Point(1, 0), hueStops.ToArray()) });
            var hueCanvas = new Canvas { IsHitTestVisible = false };
            StyleThumb(_hueThumb, 6, HueHeight + 4);
            Canvas.SetTop(_hueThumb, -2);
            hueCanvas.Children.Add(_hueThumb);
            hue.Children.Add(hueCanvas);
            WireDrag(hue, p =>
            {
                _h = Clamp01(p.X / AreaWidth) * 360;
                Apply(true);
            });
            panel.Children.Add(hue);

            // The preview and the hex box.
            var hexRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            _preview.Width = 40;
            _preview.Height = 26;
            _preview.Margin = new Thickness(0, 0, 8, 0);
            _preview.CornerRadius = new CornerRadius(4);
            _preview.BorderBrush = Theme.Of(Palette.Border);
            _preview.BorderThickness = new Thickness(1);
            hexRow.Children.Add(_preview);
            _hexField = new ThemedField(_hex, 100, OnTyped);
            hexRow.Children.Add(_hexField);
            var hexHint = UiKit.Text("hex", Palette.TextDim, 11);
            hexRow.Children.Add(hexHint);
            panel.Children.Add(hexRow);

            // The quick swatches.
            var wrap = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
            foreach (string swatchHex in Palette.Swatches)
            {
                string value = swatchHex;
                var sw = new Border
                {
                    Width = 30,
                    Height = 22,
                    Margin = new Thickness(0, 0, 6, 6),
                    CornerRadius = new CornerRadius(3),
                    Background = Theme.Of(value),
                    BorderBrush = Theme.Of(Palette.Border),
                    BorderThickness = new Thickness(1),
                    Cursor = Cursors.Hand,
                };
                sw.MouseLeftButtonUp += (s, e) => SetHex(value);
                wrap.Children.Add(sw);
            }
            panel.Children.Add(wrap);

            Action accept = () =>
            {
                Result = _hex;
                Close();
            };
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 6, 0, 0) };
            buttons.Children.Add(new ThemedButton("OK", accept));
            buttons.Children.Add(new ThemedButton("Cancel", () => { Result = null; Close(); }));
            panel.Children.Add(buttons);
            Content = panel;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) { Result = null; Close(); }
                else if (e.Key == Key.Enter) accept();
            };
            Apply(true);
        }

        // Typing in the hex box: a well-formed color is taken at once; anything else is left alone until it is,
        // and the color shown stays the last good one. There is never a message and OK is never blocked.
        private void OnTyped(string text)
        {
            if (_writingText) return;
            string? hex = Palette.Normalize(text);
            if (hex == null) return;
            SetHex(hex, false);
        }

        private void SetHex(string hex, bool writeText = true)
        {
            var hsv = Palette.ToHsv(hex);
            // A gray or a black has no hue of its own: keep the hue bar where it was.
            if (hsv.S > 0 && hsv.V > 0) _h = hsv.H;
            _s = hsv.S;
            _v = hsv.V;
            Apply(writeText);
        }

        private void Apply(bool writeText)
        {
            _hex = Palette.FromHsv(_h, _s, _v);
            _areaBase.Background = new SolidColorBrush(Theme.ColorOf(Palette.FromHsv(_h, 1, 1)));
            _preview.Background = Theme.Of(_hex);
            Canvas.SetLeft(_areaThumb, _s * AreaWidth - Thumb / 2);
            Canvas.SetTop(_areaThumb, (1 - _v) * AreaHeight - Thumb / 2);
            Canvas.SetLeft(_hueThumb, _h / 360 * AreaWidth - 3);
            if (writeText)
            {
                _writingText = true;
                _hexField.Text = _hex;
                _writingText = false;
            }
        }

        private static void StyleThumb(Border thumb, double width, double height)
        {
            thumb.Width = width;
            thumb.Height = height;
            thumb.CornerRadius = new CornerRadius(width == height ? width / 2 : 2);
            thumb.BorderBrush = Brushes.White;
            thumb.BorderThickness = new Thickness(2);
        }

        // Press and drag on an element: onPoint gets the position inside it, kept to the element's bounds.
        private static void WireDrag(FrameworkElement element, Action<Point> onPoint)
        {
            element.MouseLeftButtonDown += (s, e) =>
            {
                element.CaptureMouse();
                onPoint(e.GetPosition(element));
                e.Handled = true;
            };
            element.MouseMove += (s, e) =>
            {
                if (element.IsMouseCaptured && e.LeftButton == MouseButtonState.Pressed) onPoint(e.GetPosition(element));
            };
            element.MouseLeftButtonUp += (s, e) =>
            {
                if (element.IsMouseCaptured) element.ReleaseMouseCapture();
                e.Handled = true;
            };
        }

        private static Brush Gradient(Point from, Point to, params (Color Color, double Offset)[] stops)
        {
            var brush = new LinearGradientBrush { StartPoint = from, EndPoint = to };
            foreach (var stop in stops) brush.GradientStops.Add(new GradientStop(stop.Color, stop.Offset));
            brush.Freeze();
            return brush;
        }

        private static double Clamp01(double x) => double.IsNaN(x) ? 0 : Math.Max(0, Math.Min(1, x));
    }
}
