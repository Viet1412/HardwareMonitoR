using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // The screenshot settings: the global hotkey (press the keys in the box) and the folder of the quick save.
    // Confirmed is false when cancelled; nothing is stored here, the caller copies the two values.
    public sealed class ScreenshotSettingsDialog : Window
    {
        private readonly TextBlock _hotkeyLabel;
        private readonly ThemedField _folderField;
        private readonly TextBlock _problem = UiKit.Text("", Palette.Warning, 12);
        private string _hotkey;

        public bool Confirmed { get; private set; }
        public string HotkeyText => _hotkey;
        public string FolderText => _folderField.Text.Trim();

        public ScreenshotSettingsDialog(string hotkey, string folder)
        {
            _hotkey = Hotkey.Normalize(hotkey) ?? "Alt+S";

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
            panel.Children.Add(UiKit.Text("Screenshot settings", Palette.Text, 15, FontWeights.SemiBold));

            panel.Children.Add(Label("Hotkey"));
            _hotkeyLabel = UiKit.Text(_hotkey, Palette.Text);
            _hotkeyLabel.Margin = new Thickness(8, 0, 8, 0);
            var recorder = new Border
            {
                Width = 200,
                Height = 26,
                HorizontalAlignment = HorizontalAlignment.Left,
                CornerRadius = new CornerRadius(4),
                BorderThickness = new Thickness(1),
                BorderBrush = Theme.Of(Palette.Border),
                Background = Theme.Of(Palette.Panel),
                Focusable = true,
                FocusVisualStyle = null,
                Cursor = Cursors.Hand,
                Child = _hotkeyLabel,
            };
            recorder.MouseLeftButtonDown += (s, e) =>
            {
                recorder.Focus();
                e.Handled = true;
            };
            recorder.GotKeyboardFocus += (s, e) => recorder.BorderBrush = Theme.Of(Palette.Accent);
            recorder.LostKeyboardFocus += (s, e) => recorder.BorderBrush = Theme.Of(Palette.Border);
            recorder.PreviewKeyDown += OnRecorderKey;
            panel.Children.Add(recorder);
            panel.Children.Add(Hint("Click the box, then press the keys: Ctrl, Alt or Shift with a letter, a digit or F1 to F12. Delete turns the hotkey off."));

            panel.Children.Add(Label("Quick save folder"));
            _folderField = new ThemedField(folder, 440) { Margin = new Thickness(0), HorizontalAlignment = HorizontalAlignment.Left };
            panel.Children.Add(_folderField);
            panel.Children.Add(Hint("Leave empty for the Desktop. The folder is created when it is missing. Save as... asks for a folder each time."));

            _problem.Margin = new Thickness(0, 8, 0, 0);
            panel.Children.Add(_problem);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 14, 0, 0) };
            buttons.Children.Add(new ThemedButton("OK", Accept));
            buttons.Children.Add(new ThemedButton("Cancel", Close));
            panel.Children.Add(buttons);
            Content = panel;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Close();
                else if (e.Key == Key.Enter) Accept();
            };
        }

        private static TextBlock Label(string text)
        {
            TextBlock t = UiKit.Text(text, Palette.TextDim);
            t.Margin = new Thickness(0, 12, 0, 4);
            return t;
        }

        private static TextBlock Hint(string text)
        {
            TextBlock t = UiKit.Text(text, Palette.TextDim, 11);
            t.TextWrapping = TextWrapping.Wrap;
            t.TextTrimming = TextTrimming.None;
            t.Margin = new Thickness(0, 4, 0, 0);
            return t;
        }

        private void Accept()
        {
            if (!ScreenshotRules.IsFolderText(FolderText))
            {
                _problem.Text = "That folder name is not valid.";
                return;
            }
            Confirmed = true;
            Close();
        }

        private void SetHotkey(string text)
        {
            _hotkey = text;
            _hotkeyLabel.Text = text;
        }

        private void OnRecorderKey(object sender, KeyEventArgs e)
        {
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Tab || key == Key.Escape || key == Key.Enter) return;   // these stay with the dialog
            e.Handled = true;
            if (key == Key.Delete || key == Key.Back)
            {
                _problem.Text = "";
                SetHotkey(Hotkey.OffText);
                return;
            }
            string? name = KeyName(key);
            if (name == null) return;   // a modifier on its own, or a key that cannot be used
            var parts = new List<string>();
            ModifierKeys mods = Keyboard.Modifiers;
            if ((mods & ModifierKeys.Control) != 0) parts.Add("Ctrl");
            if ((mods & ModifierKeys.Alt) != 0) parts.Add("Alt");
            if ((mods & ModifierKeys.Shift) != 0) parts.Add("Shift");
            parts.Add(name);
            string? normal = Hotkey.Normalize(string.Join("+", parts));
            if (normal == null)
            {
                _problem.Text = "Use Ctrl, Alt or Shift together with the key.";
                return;
            }
            _problem.Text = "";
            SetHotkey(normal);
        }

        private static string? KeyName(Key key)
        {
            if (key >= Key.A && key <= Key.Z) return ((char)('A' + (key - Key.A))).ToString();
            if (key >= Key.D0 && key <= Key.D9) return ((char)('0' + (key - Key.D0))).ToString();
            if (key >= Key.F1 && key <= Key.F12) return "F" + (key - Key.F1 + 1).ToString(CultureInfo.InvariantCulture);
            return null;
        }
    }
}
