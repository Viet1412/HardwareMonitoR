using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Platform
{
    // Copies the screen. Read only: no system setting, file or driver is touched (nothing for the footprint rules).
    // All rectangles are in device pixels of the virtual screen (the process is PerMonitorV2 aware), so the picture and
    // the rectangles use one coordinate system, whatever the DPI of each monitor is.
    internal static class ScreenCapture
    {
        // The rectangle that holds every monitor. Its left and top are negative when a monitor sits left of or above the primary one.
        public static RectD VirtualScreen() => new RectD(
            NativeMethods.GetSystemMetrics(NativeMethods.SM_XVIRTUALSCREEN),
            NativeMethods.GetSystemMetrics(NativeMethods.SM_YVIRTUALSCREEN),
            NativeMethods.GetSystemMetrics(NativeMethods.SM_CXVIRTUALSCREEN),
            NativeMethods.GetSystemMetrics(NativeMethods.SM_CYVIRTUALSCREEN));

        public static IReadOnlyList<RectD> Monitors()
        {
            var list = System.Windows.Forms.Screen.AllScreens
                .Select(s => new RectD(s.Bounds.Left, s.Bounds.Top, s.Bounds.Width, s.Bounds.Height))
                .ToList();
            return list;
        }

        // Visible top-level windows, front to back, as the rectangles you see (the invisible resize border of Windows 10 and
        // 11 is left out). Minimized, cloaked (other virtual desktop) and click-through windows are skipped.
        public static IReadOnlyList<RectD> Windows()
        {
            var list = new List<RectD>();
            EnumWindowsProc proc = (hwnd, lParam) =>
            {
                try { AddWindow(hwnd, list); }
                catch (Exception) { /* skip this window */ }
                return true;
            };
            NativeMethods.EnumWindows(proc, IntPtr.Zero);
            GC.KeepAlive(proc);
            return list;
        }

        private static void AddWindow(IntPtr hwnd, List<RectD> list)
        {
            if (!NativeMethods.IsWindowVisible(hwnd) || NativeMethods.IsIconic(hwnd)) return;
            if (NativeMethods.DwmGetWindowInt(hwnd, NativeMethods.DWMWA_CLOAKED, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return;
            long ex = NativeMethods.GetWindowLongPtr(hwnd, NativeMethods.GWL_EXSTYLE).ToInt64();
            if ((ex & NativeMethods.WS_EX_TRANSPARENT) != 0) return;
            RECT r;
            if (NativeMethods.DwmGetWindowRect(hwnd, NativeMethods.DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf<RECT>()) != 0
                && !NativeMethods.GetWindowRect(hwnd, out r)) return;
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 8 || h < 8) return;
            list.Add(new RectD(r.Left, r.Top, w, h));
        }

        // One picture of the whole virtual screen, taken now, in one call: 32 bits per pixel, no alpha (Bgr32), frozen.
        // CAPTUREBLT includes layered windows (the widget is one). Null when the copy fails.
        public static BitmapSource? Grab(RectD area)
        {
            int x = (int)area.Left, y = (int)area.Top, w = (int)area.Width, h = (int)area.Height;
            if (w <= 0 || h <= 0) return null;
            IntPtr screen = NativeMethods.GetDC(IntPtr.Zero);
            if (screen == IntPtr.Zero) return null;
            IntPtr mem = IntPtr.Zero, dib = IntPtr.Zero, old = IntPtr.Zero;
            try
            {
                mem = NativeMethods.CreateCompatibleDC(screen);
                if (mem == IntPtr.Zero) return null;
                var info = new BITMAPINFOHEADER
                {
                    biSize = (uint)Marshal.SizeOf<BITMAPINFOHEADER>(),
                    biWidth = w,
                    biHeight = -h,          // negative: rows run from the top
                    biPlanes = 1,
                    biBitCount = 32,
                    biCompression = 0,      // BI_RGB
                };
                dib = NativeMethods.CreateDIBSection(screen, ref info, 0, out IntPtr bits, IntPtr.Zero, 0);
                if (dib == IntPtr.Zero || bits == IntPtr.Zero) return null;
                old = NativeMethods.SelectObject(mem, dib);
                if (!NativeMethods.BitBlt(mem, 0, 0, w, h, screen, x, y, NativeMethods.SRCCOPY | NativeMethods.CAPTUREBLT)) return null;
                NativeMethods.GdiFlush();
                int stride = w * 4;
                var pixels = new byte[stride * h];
                Marshal.Copy(bits, pixels, 0, pixels.Length);
                BitmapSource image = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgr32, null, pixels, stride);
                image.Freeze();
                return image;
            }
            finally
            {
                if (old != IntPtr.Zero) NativeMethods.SelectObject(mem, old);
                if (dib != IntPtr.Zero) NativeMethods.DeleteObject(dib);
                if (mem != IntPtr.Zero) NativeMethods.DeleteDC(mem);
                NativeMethods.ReleaseDC(IntPtr.Zero, screen);
            }
        }
    }
}
