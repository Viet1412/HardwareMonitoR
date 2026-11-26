using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    public sealed class SettingsWindow : Window
    {
        private readonly Settings _settings;
        private readonly PresetStore _presets;
        private readonly Action _changed;
        private readonly Action _rescan;
        private readonly Func<string, string?> _applyScreenshotKey;
        private readonly TextBlock _notice = UiKit.Text("", Palette.TextDim, 11);
        private readonly TextBlock _message = UiKit.Text("", Palette.Warning, 12);
        // The notice and message lines; collapsed while both are empty so no blank band sits under the title bar.
        private readonly StackPanel _msgRow = new StackPanel { Margin = new Thickness(0, 6, 0, 6), Visibility = Visibility.Collapsed };
        private readonly double _openWidth;
        private readonly double _openHeight;
        private readonly StackPanel _sectionList = new StackPanel();
        private readonly CatalogTreePanel _tree;
        private readonly SectionEditorPanel _editor;
        private readonly DragReorder _reorder;
        private ThemedDropdown _presetBox;
        private IReadOnlyList<SensorInfo> _catalog = new List<SensorInfo>();
        private IReadOnlyList<string> _presetNames = new List<string>();
        private int _sel;

        // A row of the section list is 28 DIP high with a 3 DIP gap.
        private const double SectionRowHeight = 28;
        private const double SectionRowGap = 3;

        public SettingsWindow(Settings settings, PresetStore presets, Action changed, Action rescan, Func<string, string?> applyScreenshotKey)
        {
            _settings = settings;
            _presets = presets;
            _changed = changed;
            _rescan = rescan;
            _applyScreenshotKey = applyScreenshotKey;

            Title = "HardwareMonitoR settings";
            // The remembered size (or the default), held to the primary work area; the position is not remembered.
            double w = SettingsWindowRules.FitTo(_settings.SettingsWidth ?? SettingsWindowRules.DefaultWidth, SettingsWindowRules.MinWidth, SystemParameters.WorkArea.Width);
            double h = SettingsWindowRules.FitTo(_settings.SettingsHeight ?? SettingsWindowRules.DefaultHeight, SettingsWindowRules.MinHeight, SystemParameters.WorkArea.Height);
            Width = w;
            Height = h;
            _openWidth = w;
            _openHeight = h;
            MinWidth = SettingsWindowRules.MinWidth;
            MinHeight = SettingsWindowRules.MinHeight;
            ResizeMode = ResizeMode.CanResize;
            WindowStyle = WindowStyle.None;
            // A frameless window that can be resized keeps a strip of non-client frame along its top edge, which Windows paints
            // in the system caption color (light), so it showed as a white bar above the title bar. WindowChrome makes the
            // client area fill the whole window and puts the sizing edges inside it. CaptionHeight 0: no system caption, the title
            // bar still moves the window through DragMove. GlassFrameThickness must be set: its default is the system frame size.
            System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome
            {
                CaptionHeight = 0,
                ResizeBorderThickness = new Thickness(6),
                GlassFrameThickness = new Thickness(0),
            });
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            Topmost = false;
            ShowInTaskbar = true;
            Background = Theme.Of(Palette.Panel);
            BorderBrush = Theme.Of(Palette.Border);
            BorderThickness = new Thickness(1);

            // Ticking a sensor changes the lines of the section, so the editor beside it is drawn again too.
            _tree = new CatalogTreePanel(settings, () => _sel, SetMessage, () =>
            {
                Changed();
                _editor?.Rebuild();   // the editor does not exist yet while the tree is being built
            });
            _editor = new SectionEditorPanel(settings, () => _sel, () => _catalog, SetMessage,
                () => Changed(), () => _tree.Rebuild(), () => RebuildSectionList());
            _reorder = new DragReorder(_sectionList, SectionRowHeight + SectionRowGap, OnSectionMoved, OnSectionClicked);
            _presetBox = new ThemedDropdown(new[] { "(none)" }, 0, _ => { }, 160);

            var root = new Grid { Margin = new Thickness(14) };
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            _msgRow.Children.Add(_notice);
            _msgRow.Children.Add(_message);
            root.Children.Add(Place(_msgRow, 0));

            var body = new Grid();
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(170) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            body.Children.Add(Column(LeftColumn(), 0));
            body.Children.Add(Column(_tree, 1));
            body.Children.Add(Column(_editor, 2));
            root.Children.Add(Place(body, 1));

            root.Children.Add(Place(PresetRow(), 2));

            // The window has no frame, so a title bar lets it be dragged. Where it is put is not remembered:
            // every time it opens it is centered on the screen again (nothing here is written to the settings).
            var shell = new Grid();
            shell.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            shell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            shell.Children.Add(TitleBar());
            Grid.SetRow(root, 1);
            shell.Children.Add(root);
            Content = shell;

            KeyDown += (s, e) =>
            {
                if (e.Key == Key.Escape) Close();
            };
            Closing += (s, e) => RememberSize();
            RebuildAll();
        }

        // Called after a rescan: the catalog changed.
        public void CatalogUpdated(IReadOnlyList<SensorInfo> catalog)
        {
            _catalog = catalog;
            _notice.Text = Catalog.StatusText(catalog);
            ShowMessages();
            _tree.SetCatalog(catalog);
            _editor.Rebuild();
        }

        private UIElement TitleBar()
        {
            var bar = new Border
            {
                Height = 28,
                Background = Brushes.Transparent,
                BorderBrush = Theme.Of(Palette.Border),
                BorderThickness = new Thickness(0, 0, 0, 1),
                Cursor = Cursors.SizeAll,
            };
            var text = UiKit.Text("HardwareMonitoR settings", Palette.TextDim, 11);
            text.Margin = new Thickness(14, 0, 0, 0);
            text.VerticalAlignment = VerticalAlignment.Center;
            bar.Child = text;
            bar.MouseLeftButtonDown += (s, e) =>
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                try { DragMove(); }
                catch (InvalidOperationException) { /* button released early */ }
            };
            Grid.SetRow(bar, 0);
            return bar;
        }

        private static UIElement Place(UIElement e, int row)
        {
            Grid.SetRow(e, row);
            return e;
        }

        private static UIElement Column(UIElement e, int col)
        {
            var frame = new Border
            {
                Margin = new Thickness(0, 0, col == 2 ? 0 : 8, 0),
                Padding = new Thickness(8),
                BorderBrush = Theme.Of(Palette.Border),
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(4),
                Child = e,
            };
            Grid.SetColumn(frame, col);
            return frame;
        }

        private UIElement LeftColumn()
        {
            var panel = new DockPanel();
            var buttons = new WrapPanel { Margin = new Thickness(0, 8, 0, 0) };
            var add = new ThemedButton("Add Section", () =>
            {
                string? refusal = LayoutRules.AddSection(_settings.Sections);
                SetMessage(refusal ?? "");
                if (refusal == null) _sel = _settings.Sections.Count - 1;
                RebuildAll();
                Changed();
            }, 120);
            add.Margin = new Thickness(0, 0, 4, 4);
            buttons.Children.Add(add);
            var screenshot = new ThemedButton("Screenshot...", ScreenshotSettings, 120);
            screenshot.Margin = new Thickness(0, 0, 4, 4);
            buttons.Children.Add(screenshot);
            DockPanel.SetDock(buttons, Dock.Bottom);
            panel.Children.Add(buttons);
            var scroll = new ScrollList();
            scroll.Content = _sectionList;
            panel.Children.Add(scroll);
            return panel;
        }

        private void OnSectionClicked(int index)
        {
            _sel = index;
            SetMessage("");
            RebuildAll();
        }

        // A section was dragged to another place in the list; the selection stays on the section it was on.
        private void OnSectionMoved(int from, int to)
        {
            _sel = LayoutRules.SelectionAfterMove(_sel, from, to);
            LayoutRules.MoveSection(_settings.Sections, from, to);
            SetMessage("");
            RebuildAll();
            Changed();
        }

        private void DeleteSection(int index)
        {
            string? refusal = LayoutRules.RemoveSection(_settings.Sections, index);
            SetMessage(refusal ?? "");
            if (refusal != null) return;
            _sel = LayoutRules.SelectionAfterRemove(_sel, index, _settings.Sections.Count);
            RebuildAll();
            Changed();
        }

        private UIElement PresetRow()
        {
            // Close sits at the right end with Rescan just left of it; the preset controls fill the rest (the last child of a DockPanel fills).
            var row = new DockPanel { Margin = new Thickness(0, 10, 0, 0) };
            var close = new ThemedButton("Close", Close) { Margin = new Thickness(0) };
            DockPanel.SetDock(close, Dock.Right);
            row.Children.Add(close);
            var rescan = new ThemedButton("Rescan", () => { SetMessage(""); _rescan(); });
            DockPanel.SetDock(rescan, Dock.Right);
            row.Children.Add(rescan);

            var presets = new StackPanel { Orientation = Orientation.Horizontal };
            _presetNames = _presets.Names();
            _presetBox = new ThemedDropdown(PresetItems(), 0, _ => { }, 160);
            presets.Children.Add(_presetBox);
            presets.Children.Add(new ThemedButton("Save as...", SaveAs, 70));
            presets.Children.Add(new ThemedButton("Load", LoadPreset));
            presets.Children.Add(new ThemedButton("Delete", DeletePreset));
            presets.Children.Add(new ThemedButton("Import...", Import, 70));
            presets.Children.Add(new ThemedButton("Export...", Export, 70));
            row.Children.Add(presets);
            return row;
        }

        private IReadOnlyList<string> PresetItems() =>
            _presetNames.Count == 0 ? new List<string> { "(no presets)" } : _presetNames;

        private void RefreshPresets(string? select = null)
        {
            _presetNames = _presets.Names();
            int idx = select == null ? 0 : Math.Max(0, _presetNames.ToList().IndexOf(select));
            _presetBox.SetItems(PresetItems(), idx);
        }

        private string? CurrentPreset()
        {
            if (_presetNames.Count == 0) return null;
            int i = _presetBox.SelectedIndex;
            return i >= 0 && i < _presetNames.Count ? _presetNames[i] : null;
        }

        private static string DesktopPath() =>
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);

        private string? Ask(string title, string label, string initial, IReadOnlyList<string> suggestions)
        {
            var dlg = new PromptDialog(title, label, initial, suggestions) { Owner = this };
            dlg.ShowDialog();
            return dlg.Result;
        }

        private void SaveAs()
        {
            string? name = Ask("Save preset", "Preset name", "", _presetNames);
            if (string.IsNullOrEmpty(name)) return;
            var preset = new Preset(_settings.Sections.Select(s => s.Clone()).ToList());
            string? error = _presets.Save(name, preset);
            SetMessage(error ?? "Saved preset " + name + ".");
            if (error == null) RefreshPresets(name);
        }

        private void LoadPreset()
        {
            string? name = CurrentPreset();
            if (name == null) { SetMessage("No preset chosen."); return; }
            var preset = _presets.Load(name, out string? error);
            if (preset == null) { SetMessage(error ?? PresetStore.BadFile); return; }
            _settings.Sections = preset.Sections.Select(s => s.Clone()).ToList();
            _sel = 0;
            SetMessage("Loaded preset " + name + ".");
            RebuildAll();
            Changed();
        }

        private void DeletePreset()
        {
            string? name = CurrentPreset();
            if (name == null) { SetMessage("No preset chosen."); return; }
            SetMessage(_presets.Delete(name) ? "Deleted preset " + name + "." : "Could not delete the preset.");
            RefreshPresets();
        }

        private void Export()
        {
            string? name = CurrentPreset();
            if (name == null) { SetMessage("No preset chosen."); return; }
            string initial = DesktopPath().TrimEnd('\\') + "\\" + name + ".json";
            string? dest = Ask("Export preset", "Write the preset to this file", initial, new List<string>());
            if (string.IsNullOrEmpty(dest)) return;
            string? error = _presets.Export(name, dest);
            SetMessage(error ?? "Exported to " + dest);
        }

        private void Import()
        {
            string desktop = DesktopPath();
            var found = new List<string>();
            try
            {
                if (Directory.Exists(desktop))
                    found = Directory.EnumerateFiles(desktop)
                        .Where(f => f.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
                                 || f.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                        .Select(f => Path.GetFileName(f))
                        .Take(20).ToList();
            }
            catch (Exception) { found = new List<string>(); }
            string prefix = desktop.TrimEnd('\\') + "\\";
            string? path = Ask("Import preset", "Preset file (.json or .zip). Click a name to fill it in.", prefix,
                found.Select(f => prefix + f).ToList());
            if (string.IsNullOrEmpty(path)) return;
            var result = _presets.Import(path);
            if (result.Error != null) SetMessage(result.Error);
            else SetMessage("Imported " + result.Imported.Count + (result.Skipped > 0 ? ", skipped " + result.Skipped : "") + ".");
            RefreshPresets(result.Imported.Count > 0 ? result.Imported[0] : null);
        }

        private void RebuildAll()
        {
            if (_settings.Sections.Count > 0) _sel = Math.Clamp(_sel, 0, _settings.Sections.Count - 1);
            else _sel = 0;
            RebuildSectionList();
            _tree.Rebuild();
            _editor.Rebuild();
        }

        // The list on the left only (also used while a section name is typed, so the editor keeps its focus).
        private void RebuildSectionList()
        {
            _sectionList.Children.Clear();
            _reorder.Clear();
            int count = _settings.Sections.Count;
            for (int i = 0; i < count; i++)
            {
                int index = i;
                bool on = i == _sel;
                var grid = new Grid();
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var label = UiKit.Text(LayoutRules.SectionLabel(_settings.Sections[i], i), on ? Palette.Text : Palette.TextDim, 12);
                label.TextTrimming = TextTrimming.CharacterEllipsis;
                label.VerticalAlignment = VerticalAlignment.Center;
                Grid.SetColumn(label, 0);
                grid.Children.Add(label);
                // The last section cannot be deleted: its bin is dim, and a click says why.
                var bin = new BinButton(() => DeleteSection(index)) { Opacity = count > 1 ? 1.0 : 0.4 };
                Grid.SetColumn(bin, 1);
                grid.Children.Add(bin);
                var item = new Border
                {
                    Height = SectionRowHeight,
                    Padding = new Thickness(8, 0, 2, 0),
                    Margin = new Thickness(0, 0, 0, SectionRowGap),
                    CornerRadius = new CornerRadius(3),
                    Background = on ? Theme.Of(Palette.Border) : Brushes.Transparent,
                    Cursor = Cursors.SizeNS,
                    Child = grid,
                };
                _reorder.Add(item);
                _sectionList.Children.Add(item);
            }
        }

        private void SetMessage(string text)
        {
            _message.Text = text;
            ShowMessages();
        }

        private void ShowMessages() =>
            _msgRow.Visibility = _notice.Text.Length == 0 && _message.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

        // Called as the window closes: the size is stored only when it was changed here (never while maximized or minimized).
        private void RememberSize()
        {
            if (WindowState != WindowState.Normal) return;
            double w = Math.Round(SettingsWindowRules.ClampWidth(ActualWidth));
            double h = Math.Round(SettingsWindowRules.ClampHeight(ActualHeight));
            if (Math.Abs(w - _openWidth) < 0.5 && Math.Abs(h - _openHeight) < 0.5) return;
            _settings.SettingsWidth = w;
            _settings.SettingsHeight = h;
            _changed();
        }

        // The hotkey is released while the dialog is open (otherwise pressing it there would take a screenshot instead of
        // recording the key), and registered again afterwards with the old or the new value.
        private void ScreenshotSettings()
        {
            _applyScreenshotKey(Hotkey.OffText);
            var dlg = new ScreenshotSettingsDialog(_settings.ScreenshotHotkey, _settings.ScreenshotFolder) { Owner = this };
            dlg.ShowDialog();
            if (dlg.Confirmed)
            {
                _settings.ScreenshotHotkey = dlg.HotkeyText;
                _settings.ScreenshotFolder = dlg.FolderText;
                Changed();
            }
            string? problem = _applyScreenshotKey(_settings.ScreenshotHotkey);
            SetMessage(problem ?? (dlg.Confirmed ? "Screenshot settings saved." : ""));
        }

        private void Changed()
        {
            try { _changed(); }
            catch (Exception) { SetMessage("Could not apply the change."); }
        }
    }
}
