using System;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using HardwareMonitoR.App.Platform;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // Starts a screenshot: the whole screen is copied at once, at the moment of the trigger, and shown as a still picture
    // that is selected from. Everything visible is in the picture, the widget included; nothing is hidden or switched off.
    // The one wait is for the tray menu: when the screenshot is started from it, the menu has to disappear first.
    internal sealed class ScreenshotService
    {
        private readonly Settings _settings;
        private readonly Action _save;
        private readonly Action<string> _log;
        private CaptureWindow? _open;
        private DispatcherTimer? _wait;

        public ScreenshotService(Settings settings, Action save, Action<string> log)
        {
            _settings = settings;
            _save = save;
            _log = log;
        }

        public void Start(bool fromMenu)
        {
            if (_open != null)
            {
                _open.Activate();
                return;
            }
            if (_wait != null) return;
            if (!fromMenu)
            {
                Take();
                return;
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            timer.Tick += (s, e) =>
            {
                timer.Stop();
                _wait = null;
                Take();
            };
            _wait = timer;
            timer.Start();
        }

        private void Take()
        {
            try
            {
                RectD area = ScreenCapture.VirtualScreen();
                BitmapSource? image = ScreenCapture.Grab(area);   // first of all, so the picture is of this moment
                if (image == null)
                {
                    _log("E-SHOT");
                    return;
                }
                var window = new CaptureWindow(image, area, ScreenCapture.Windows(), ScreenCapture.Monitors(), _settings, _save, _log);
                _open = window;
                window.Closed += (s, e) => _open = null;
                window.Show();
            }
            catch (Exception)
            {
                _open = null;
                _log("E-SHOT");
            }
        }
    }
}
