using System;
using System.Runtime.InteropServices;

namespace HardwareMonitoR.App.Platform
{
    [StructLayout(LayoutKind.Sequential)]
    internal struct POINT
    {
        public int X;
        public int Y;
    }

    internal static class NativeMethods
    {
        internal const int GWL_EXSTYLE = -20;
        internal const long WS_EX_TRANSPARENT = 0x20;
        internal const long WS_EX_TOOLWINDOW = 0x80;
        internal const long WS_EX_NOACTIVATE = 0x08000000;
        internal static readonly IntPtr HWND_BOTTOM = new IntPtr(1);
        internal static readonly IntPtr HWND_TOPMOST = new IntPtr(-1);
        internal static readonly IntPtr HWND_NOTOPMOST = new IntPtr(-2);
        internal const uint SWP_NOSIZE = 1;
        internal const uint SWP_NOMOVE = 2;
        internal const uint SWP_NOACTIVATE = 0x10;
        internal const uint MOD_ALT = 1;
        internal const uint MOD_CONTROL = 2;
        internal const uint MOD_NOREPEAT = 0x4000;
        internal const int WM_HOTKEY = 0x312;
        internal const uint VK_M = 0x4D;

        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
        internal static extern IntPtr GetWindowLongPtr(IntPtr hwnd, int index);

        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")]
        internal static extern IntPtr SetWindowLongPtr(IntPtr hwnd, int index, IntPtr value);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr insertAfter, int x, int y, int cx, int cy, uint flags);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool GetCursorPos(out POINT p);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool RegisterHotKey(IntPtr hwnd, int id, uint mods, uint vk);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool UnregisterHotKey(IntPtr hwnd, int id);

        [DllImport("user32.dll")]
        internal static extern uint GetDpiForSystem();

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        internal static extern bool DestroyIcon(IntPtr h);

        internal static bool TryGetCursor(out double xPx, out double yPx)
        {
            xPx = 0;
            yPx = 0;
            try
            {
                if (!GetCursorPos(out POINT p)) return false;
                xPx = p.X;
                yPx = p.Y;
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }
    }
}
