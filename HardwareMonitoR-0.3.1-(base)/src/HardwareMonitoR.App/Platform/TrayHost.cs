using System;
using System.Drawing;
using System.Windows;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Platform
{
    public sealed class TrayHost : IDisposable
    {
        private readonly System.Windows.Forms.NotifyIcon _icon;
        private readonly Icon _ownedIcon;

        public event Action<System.Windows.Point>? MenuRequested;

        public TrayHost()
        {
            _ownedIcon = BuildIcon();
            _icon = new System.Windows.Forms.NotifyIcon
            {
                Text = "HardwareMonitoR " + AppVersion.Text,
                Icon = _ownedIcon,
                Visible = true,
            };
            _icon.MouseUp += OnMouseUp;
        }

        private static Color Hex(string hex) => ColorTranslator.FromHtml(hex);

        private static Icon BuildIcon()
        {
            using var bmp = new Bitmap(16, 16);
            using (var g = Graphics.FromImage(bmp))
            {
                g.Clear(Hex(Palette.Panel));
                using var brush = new SolidBrush(Hex(Palette.Accent));
                g.FillRectangle(brush, 2, 9, 3, 5);
                g.FillRectangle(brush, 6, 5, 3, 9);
                g.FillRectangle(brush, 10, 2, 3, 12);
            }
            IntPtr h = bmp.GetHicon();
            try
            {
                using var temp = Icon.FromHandle(h);
                return (Icon)temp.Clone();
            }
            finally
            {
                NativeMethods.DestroyIcon(h);
            }
        }

        private void OnMouseUp(object? sender, System.Windows.Forms.MouseEventArgs e)
        {
            if (e.Button != System.Windows.Forms.MouseButtons.Left && e.Button != System.Windows.Forms.MouseButtons.Right) return;
            double scale = 1.0;
            try { scale = NativeMethods.GetDpiForSystem() / 96.0; } catch (Exception) { /* default */ }
            var p = System.Windows.Forms.Cursor.Position;
            MenuRequested?.Invoke(new System.Windows.Point(p.X / scale, p.Y / scale));
        }

        public void Dispose()
        {
            _icon.Visible = false;
            _icon.MouseUp -= OnMouseUp;
            _icon.Dispose();
            _ownedIcon.Dispose();
        }
    }
}
