using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using HardwareMonitoR.App.Platform;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // The result of a RAM clean: a small balloon right under the widget, right-aligned with it, pointing at the rocket.
    // It stays for MemoryCleanRules.BalloonMs and never takes focus or mouse clicks. When there is no room below the
    // widget (screen edge) it is placed above it, with the pointer at the bottom.
    internal sealed class RamBalloon : Window
    {
        private const double TailWidth = 12;
        private const double TailHeight = 6;
        private const double TailFromRight = 14;   // the rocket centre is 20 DIP from the widget edge, minus half the pointer
        private const double GapDip = 2;
        private static RamBalloon? _current;

        private readonly Grid _grid = new Grid();
        private readonly Border _body = new Border();
        private readonly Polygon _tail = new Polygon();
        private readonly DispatcherTimer _life = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(MemoryCleanRules.BalloonMs) };

        private RamBalloon(string text)
        {
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            UseLayoutRounding = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            SizeToContent = SizeToContent.WidthAndHeight;

            _body.Background = Theme.Of(Palette.Panel);
            _body.BorderBrush = Theme.Of(Palette.Border);
            _body.BorderThickness = new Thickness(1);
            _body.CornerRadius = new CornerRadius(6);
            _body.Padding = new Thickness(10, 6, 10, 6);
            _body.Child = new TextBlock
            {
                Text = text,
                FontFamily = new FontFamily("Segoe UI"),
                FontSize = 12,
                Foreground = Theme.Of(Palette.Text),
            };

            _tail.Fill = Theme.Of(Palette.Border);
            _tail.Width = TailWidth;
            _tail.Height = TailHeight;
            _tail.HorizontalAlignment = HorizontalAlignment.Right;
            _tail.Margin = new Thickness(0, 0, TailFromRight, 0);

            _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _grid.Children.Add(_tail);
            _grid.Children.Add(_body);
            Content = _grid;
            PointTail(true);

            Closed += (s, e) =>
            {
                _life.Stop();
                if (ReferenceEquals(_current, this)) _current = null;
            };
            _life.Tick += (s, e) =>
            {
                _life.Stop();
                Close();
            };
        }

        // below = the balloon is under the widget, so the pointer is on top of it.
        private void PointTail(bool below)
        {
            Grid.SetRow(_tail, below ? 0 : 1);
            Grid.SetRow(_body, below ? 1 : 0);
            _tail.Points = below
                ? new PointCollection { new Point(0, TailHeight), new Point(TailWidth / 2, 0), new Point(TailWidth, TailHeight) }
                : new PointCollection { new Point(0, 0), new Point(TailWidth, 0), new Point(TailWidth / 2, TailHeight) };
        }

        // Shows the text under the widget, replacing a balloon that is still up. Does nothing while the widget is hidden.
        public static void ShowFor(Window owner, string text)
        {
            if (!owner.IsVisible) return;
            _current?.Close();
            var balloon = new RamBalloon(text);
            _current = balloon;
            balloon.PlaceAndShow(owner);
        }

        private void PlaceAndShow(Window owner)
        {
            _grid.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Size size = _grid.DesiredSize;
            Point topLeft = owner.PointToScreen(new Point(0, 0));
            Point bottomRight = owner.PointToScreen(new Point(owner.ActualWidth, owner.ActualHeight));
            double scale = VisualTreeHelper.GetDpi(owner).DpiScaleX;

            var ownerPx = new System.Drawing.Rectangle((int)topLeft.X, (int)topLeft.Y,
                Math.Max(1, (int)(bottomRight.X - topLeft.X)), Math.Max(1, (int)(bottomRight.Y - topLeft.Y)));
            System.Drawing.Rectangle area = System.Windows.Forms.Screen.FromRectangle(ownerPx).WorkingArea;

            double widthPx = Math.Ceiling(size.Width * scale);
            double heightPx = Math.Ceiling(size.Height * scale);
            double gapPx = GapDip * scale;
            double x = Math.Max(area.Left, bottomRight.X - widthPx);          // right-aligned with the widget
            double y = bottomRight.Y + gapPx;
            bool below = y + heightPx <= area.Bottom;
            if (!below) y = topLeft.Y - gapPx - heightPx;
            PointTail(below);

            IntPtr h = new WindowInteropHelper(this).EnsureHandle();
            long ex = NativeMethods.GetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE).ToInt64();
            ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE | NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));

            Left = x / scale;
            Top = y / scale;
            Show();
            // Exact device pixels, whatever DPI WPF picked for the first placement.
            NativeMethods.SetWindowPos(h, NativeMethods.HWND_TOPMOST, (int)Math.Round(x), (int)Math.Round(y), 0, 0,
                NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
            _life.Start();
        }
    }
}
