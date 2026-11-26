using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Platform
{
    public sealed class WindowControl : IDisposable
    {
        private const int HotkeyId = 1;
        private const int ScreenshotHotkeyId = 2;
        private readonly Window _window;
        private IntPtr _hwnd = IntPtr.Zero;
        private DispatcherTimer? _timer;
        private HwndSource? _source;
        private Action? _onHotkey;
        private bool _hookAdded;
        private bool _hotkeyRegistered;
        private Action? _onScreenshot;
        private bool _screenshotRegistered;
        private bool _keepAtBottom;
        private bool _editing;

        public WindowControl(Window w)
        {
            _window = w;
        }

        private IntPtr Handle()
        {
            if (_hwnd == IntPtr.Zero) _hwnd = new WindowInteropHelper(_window).EnsureHandle();
            return _hwnd;
        }

        public void Apply(bool keepAtBottom)
        {
            IntPtr h = Handle();
            long ex = NativeMethods.GetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE).ToInt64();
            ex |= NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE;
            NativeMethods.SetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
            SetKeepAtBottom(keepAtBottom);
        }

        private void Push(IntPtr insertAfter)
        {
            NativeMethods.SetWindowPos(Handle(), insertAfter, 0, 0, 0, 0,
                NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
        }

        public void SetKeepAtBottom(bool on)
        {
            _keepAtBottom = on;
            ApplyZOrder();
        }

        // Unlocked (move / resize mode): always on top, so the widget can be reached.
        public void SetEditing(bool on)
        {
            _editing = on;
            ApplyZOrder();
        }

        // Unlocked: topmost, set again every 250 ms (see Tick). Locked: bottom while Keep at bottom is on (set again every
        // second), else a normal window.
        private void ApplyZOrder()
        {
            if (_editing)
            {
                Push(NativeMethods.HWND_TOPMOST);
                StartTimer(TimeSpan.FromMilliseconds(250));
            }
            else if (_keepAtBottom)
            {
                Push(NativeMethods.HWND_BOTTOM);
                StartTimer(TimeSpan.FromSeconds(1));
            }
            else
            {
                _timer?.Stop();
                Push(NativeMethods.HWND_NOTOPMOST);
            }
        }

        private void StartTimer(TimeSpan interval)
        {
            if (_timer == null)
            {
                _timer = new DispatcherTimer();
                _timer.Tick += (s, e) => Tick();
            }
            _timer.Interval = interval;
            _timer.Start();
        }

        // One Push is not enough: Hide/Show, DragMove, or another topmost window raised later can leave the widget under
        // something. While unlocked the widget is raised again, unless one of this app's own topmost windows (tray menu,
        // color picker, dialogs) is open, which must stay above it.
        private void Tick()
        {
            if (!_window.IsVisible) return;
            if (_editing)
            {
                if (!OwnTopmostWindowOpen()) Push(NativeMethods.HWND_TOPMOST);
            }
            else if (_keepAtBottom)
            {
                Push(NativeMethods.HWND_BOTTOM);
            }
        }

        private bool OwnTopmostWindowOpen()
        {
            System.Windows.Application? app = System.Windows.Application.Current;
            if (app == null) return false;
            foreach (Window w in app.Windows)
                if (!ReferenceEquals(w, _window) && w.IsVisible && w.Topmost) return true;
            return false;
        }

        public void SetClickThrough(bool on)
        {
            IntPtr h = Handle();
            long ex = NativeMethods.GetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE).ToInt64();
            bool has = (ex & NativeMethods.WS_EX_TRANSPARENT) != 0;
            if (has == on) return;
            ex = on ? ex | NativeMethods.WS_EX_TRANSPARENT : ex & ~NativeMethods.WS_EX_TRANSPARENT;
            NativeMethods.SetWindowLongPtr(h, NativeMethods.GWL_EXSTYLE, new IntPtr(ex));
        }

        public bool RegisterHotkey(Action onPressed)
        {
            try
            {
                IntPtr h = Handle();
                _onHotkey = onPressed;
                EnsureHook(h);
                _hotkeyRegistered = NativeMethods.RegisterHotKey(h, HotkeyId,
                    NativeMethods.MOD_CONTROL | NativeMethods.MOD_ALT | NativeMethods.MOD_NOREPEAT, NativeMethods.VK_M);
                return _hotkeyRegistered;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void EnsureHook(IntPtr h)
        {
            _source = HwndSource.FromHwnd(h);
            if (_source != null && !_hookAdded)
            {
                _source.AddHook(WndProc);
                _hookAdded = true;
            }
        }

        // The screenshot hotkey: registered again whenever it changes. A null key means Off. False when Windows refuses
        // the key (another program has it); the old key is already released then.
        public bool SetScreenshotHotkey(Hotkey? key, Action onPressed)
        {
            try
            {
                IntPtr h = Handle();
                if (_screenshotRegistered)
                {
                    NativeMethods.UnregisterHotKey(h, ScreenshotHotkeyId);
                    _screenshotRegistered = false;
                }
                _onScreenshot = onPressed;
                if (!key.HasValue) return true;
                EnsureHook(h);
                _screenshotRegistered = NativeMethods.RegisterHotKey(h, ScreenshotHotkeyId,
                    key.Value.Modifiers | NativeMethods.MOD_NOREPEAT, key.Value.VirtualKey);
                return _screenshotRegistered;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt64() == HotkeyId)
            {
                handled = true;
                try { _onHotkey?.Invoke(); }
                catch (Exception) { /* never disturb the message loop */ }
            }
            else if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt64() == ScreenshotHotkeyId)
            {
                handled = true;
                try { _onScreenshot?.Invoke(); }
                catch (Exception) { /* never disturb the message loop */ }
            }
            return IntPtr.Zero;
        }

        public void Dispose()
        {
            try
            {
                if (_hotkeyRegistered && _hwnd != IntPtr.Zero) NativeMethods.UnregisterHotKey(_hwnd, HotkeyId);
                _hotkeyRegistered = false;
                if (_screenshotRegistered && _hwnd != IntPtr.Zero) NativeMethods.UnregisterHotKey(_hwnd, ScreenshotHotkeyId);
                _screenshotRegistered = false;
                _timer?.Stop();
                if (_hookAdded && _source != null) _source.RemoveHook(WndProc);
                _hookAdded = false;
            }
            catch (Exception)
            {
                // shutting down
            }
        }
    }
}
