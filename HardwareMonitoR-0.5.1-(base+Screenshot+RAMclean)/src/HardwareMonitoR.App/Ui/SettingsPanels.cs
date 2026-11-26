using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    // The middle column: every sensor of this computer, one checkbox each, for the selected section.
    public sealed class CatalogTreePanel : Border
    {
        private readonly Settings _settings;
        private readonly Func<int> _selected;
        private readonly Action<string> _status;
        private readonly Action _changed;
        private readonly ScrollList _list = new ScrollList();
        private IReadOnlyList<SensorInfo> _catalog = new List<SensorInfo>();

        public CatalogTreePanel(Settings settings, Func<int> selected, Action<string> status, Action changed)
        {
            _settings = settings;
            _selected = selected;
            _status = status;
            _changed = changed;
            Child = _list;
        }

        public void SetCatalog(IReadOnlyList<SensorInfo> catalog)
        {
            _catalog = catalog;
            Rebuild();
        }

        public void Rebuild()
        {
            _list.Clear();
            int sel = _selected();
            SectionConfig? section = sel >= 0 && sel < _settings.Sections.Count ? _settings.Sections[sel] : null;
            if (_catalog.Count == 0)
            {
                _list.Add(UiKit.Text("Looking for sensors...", Palette.TextDim));
                return;
            }
            foreach (var group in Catalog.Group(_catalog))
            {
                var head = UiKit.Text(group.Key, Palette.Accent, 12, FontWeights.SemiBold);
                head.Margin = new Thickness(0, 8, 0, 3);
                _list.Add(head);
                foreach (var info in group.Value)
                    _list.Add(Row(info, section));
            }
        }

        private UIElement Row(SensorInfo info, SectionConfig? section)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(8, 0, 0, 0) };
            bool has = section != null && section.Lines.Any(l => l.Id == info.Id);
            var check = new ThemedCheck(info.Name, has, on =>
            {
                if (section == null) return;
                if (on)
                {
                    string? refusal = LayoutRules.AddLine(section, info.Id);
                    _status(refusal ?? "");
                }
                else
                {
                    LayoutRules.RemoveLine(section, info.Id);
                    _status("");
                }
                _changed();
            });
            if (!info.Available || section == null)
            {
                check.SetEnabled(false);
                if (!info.Available && !has) check.IsChecked = false;
            }
            row.Children.Add(check);
            if (!info.Available && !string.IsNullOrEmpty(info.Reason))
            {
                var why = UiKit.Text("  " + info.Reason, Palette.TextDim, 11);
                why.VerticalAlignment = VerticalAlignment.Center;
                row.Children.Add(why);
            }
            return row;
        }
    }

    // The right column: scale, unit, height and lines of the selected section.
    public sealed class SectionEditorPanel : Border
    {
        private const double LineRowHeight = 28;
        private const double LineRowGap = 3;

        private readonly Settings _settings;
        private readonly Func<int> _selected;
        private readonly Action<string> _status;
        private readonly Action _changed;
        private readonly Action _linesChanged;
        private readonly Action? _nameChanged;
        private readonly Func<IReadOnlyList<SensorInfo>> _catalog;
        private readonly ScrollList _list = new ScrollList();
        private readonly StackPanel _lines = new StackPanel();
        private readonly DragReorder _reorder;

        public SectionEditorPanel(Settings settings, Func<int> selected, Func<IReadOnlyList<SensorInfo>> catalog,
            Action<string> status, Action changed, Action linesChanged, Action? nameChanged = null)
        {
            _settings = settings;
            _selected = selected;
            _catalog = catalog;
            _status = status;
            _changed = changed;
            _linesChanged = linesChanged;
            _nameChanged = nameChanged;
            _reorder = new DragReorder(_lines, LineRowHeight + LineRowGap, OnLineMoved, null);
            Child = _list;
        }

        public void Rebuild()
        {
            _list.Clear();
            _lines.Children.Clear();
            _reorder.Clear();
            int sel = _selected();
            if (sel < 0 || sel >= _settings.Sections.Count) return;
            var section = _settings.Sections[sel];

            var title = UiKit.Text(LayoutRules.SectionLabel(section, sel), Palette.Text, 14, FontWeights.SemiBold);
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            _list.Add(title);

            // The name is kept as it is typed (the heading and the list follow at once); it is saved when the box
            // loses focus or Enter is pressed. An empty name shows "Section N" again.
            var nameRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var nameLabel = UiKit.Text("Name  ", Palette.TextDim);
            nameLabel.VerticalAlignment = VerticalAlignment.Center;
            nameRow.Children.Add(nameLabel);
            var nameField = new ThemedField(section.Name, 170);
            nameField.Box.MaxLength = LayoutRules.MaxNameLength;
            nameField.Box.TextChanged += (s, e) =>
            {
                section.Name = LayoutRules.CleanName(nameField.Text);
                title.Text = LayoutRules.SectionLabel(section, sel);
                _nameChanged?.Invoke();
            };
            nameField.Box.LostFocus += (s, e) => CommitName(section, nameField);
            nameField.Box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) CommitName(section, nameField);
            };
            nameRow.Children.Add(nameField);
            _list.Add(nameRow);
            var nameHint = UiKit.Text("Empty shows Section " + (sel + 1) + ". Up to " + LayoutRules.MaxNameLength + " characters.", Palette.TextDim, 11);
            nameHint.Margin = new Thickness(0, 2, 0, 0);
            _list.Add(nameHint);

            var scaleRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            var scaleLabel = UiKit.Text("Scale  ", Palette.TextDim);
            scaleLabel.VerticalAlignment = VerticalAlignment.Center;
            scaleRow.Children.Add(scaleLabel);
            var field = new ThemedField(section.FixedScale.HasValue
                ? section.FixedScale.Value.ToString("0.###", CultureInfo.InvariantCulture) : "", 90);
            field.IsEnabled = section.FixedScale.HasValue;
            var mode = new ThemedDropdown(new[] { "Auto", "Fixed" }, section.FixedScale.HasValue ? 1 : 0, i =>
            {
                if (i == 0)
                {
                    section.FixedScale = null;
                    field.IsEnabled = false;
                    field.Text = "";
                }
                else
                {
                    section.FixedScale ??= 100;
                    field.IsEnabled = true;
                    field.Text = section.FixedScale.Value.ToString("0.###", CultureInfo.InvariantCulture);
                }
                _status("");
                _changed();
            }, 80);
            scaleRow.Children.Add(mode);
            field.Box.LostFocus += (s, e) => CommitScale(section, field);
            field.Box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) CommitScale(section, field);
            };
            scaleRow.Children.Add(field);
            _list.Add(scaleRow);

            var unitRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var unitLabel = UiKit.Text("Unit  ", Palette.TextDim);
            unitLabel.VerticalAlignment = VerticalAlignment.Center;
            unitRow.Children.Add(unitLabel);
            string[] units = { "auto", "MB", "GB" };
            int ui = Math.Max(0, Array.IndexOf(units, section.Unit));
            unitRow.Children.Add(new ThemedDropdown(new[] { "Auto", "MB", "GB" }, ui, i =>
            {
                section.Unit = units[Math.Clamp(i, 0, 2)];
                _changed();
            }, 80));
            _list.Add(unitRow);

            var heightRow = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
            var heightLabel = UiKit.Text("Height  ", Palette.TextDim);
            heightLabel.VerticalAlignment = VerticalAlignment.Center;
            heightRow.Children.Add(heightLabel);
            var heightField = new ThemedField(section.Height.ToString(CultureInfo.InvariantCulture), 70);
            heightField.Box.LostFocus += (s, e) => CommitHeight(section, heightField);
            heightField.Box.KeyDown += (s, e) =>
            {
                if (e.Key == Key.Enter) CommitHeight(section, heightField);
            };
            heightRow.Children.Add(heightField);
            var heightHint = UiKit.Text("px, " + LayoutRules.MinHeight + " to " + LayoutRules.MaxHeight, Palette.TextDim, 11);
            heightHint.VerticalAlignment = VerticalAlignment.Center;
            heightRow.Children.Add(heightHint);
            _list.Add(heightRow);

            var linesHead = UiKit.Text("Lines", Palette.Accent, 12, FontWeights.SemiBold);
            linesHead.Margin = new Thickness(0, 14, 0, 2);
            _list.Add(linesHead);

            if (section.Lines.Count == 0)
            {
                _list.Add(UiKit.Text("No lines. Tick sensors in the list.", Palette.TextDim));
                return;
            }
            var hint = UiKit.Text("Drag to reorder. Untick Show line to keep only the number.", Palette.TextDim, 11);
            hint.Margin = new Thickness(0, 0, 0, 6);
            hint.TextWrapping = TextWrapping.Wrap;
            _list.Add(hint);

            var names = _catalog().GroupBy(s => s.Id).ToDictionary(g => g.Key, g => g.First().Name);
            for (int i = 0; i < section.Lines.Count; i++)
            {
                var row = LineRow(section, i, names);
                _reorder.Add(row);
                _lines.Children.Add(row);
            }
            _list.Add(_lines);
        }

        private void CommitName(SectionConfig section, ThemedField field)
        {
            section.Name = LayoutRules.CleanName(field.Text);
            if (field.Text != section.Name) field.Text = section.Name;
            _status("");
            _changed();
        }

        private void CommitScale(SectionConfig section, ThemedField field)
        {
            if (!section.FixedScale.HasValue) return;
            if (double.TryParse(field.Text.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
                && v > 0 && v < 1e15)
            {
                section.FixedScale = v;
                _status("");
                _changed();
            }
            else
            {
                field.Text = section.FixedScale.Value.ToString("0.###", CultureInfo.InvariantCulture);
                _status("Scale must be a number above 0.");
            }
        }

        // Any whole number is taken and held between the minimum and the maximum; the box shows what was used.
        private void CommitHeight(SectionConfig section, ThemedField field)
        {
            int height = section.Height;
            if (int.TryParse(field.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int typed))
                height = LayoutRules.ClampHeight(typed);
            field.Text = height.ToString(CultureInfo.InvariantCulture);
            if (height == section.Height) return;
            section.Height = height;
            _status("");
            _changed();
        }

        private Border LineRow(SectionConfig section, int index, Dictionary<string, string> names)
        {
            var line = section.Lines[index];
            var grid = new Grid();
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var swatch = new Border
            {
                Width = 26,
                Height = 20,
                Margin = new Thickness(0, 0, 8, 0),
                CornerRadius = new CornerRadius(3),
                Background = Theme.Of(line.Color),
                BorderBrush = Theme.Of(Palette.Border),
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
            };
            // The press is taken here so the row does not start a drag.
            swatch.MouseLeftButtonDown += (s, e) => e.Handled = true;
            swatch.MouseLeftButtonUp += (s, e) =>
            {
                e.Handled = true;
                PickColor(section, index);
            };
            Grid.SetColumn(swatch, 0);
            grid.Children.Add(swatch);

            string name = names.TryGetValue(line.Id, out string? n) ? n : line.Id;
            var label = UiKit.Text(name, Palette.Text);
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            label.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(label, 1);
            grid.Children.Add(label);

            var showLine = new ThemedCheck("Show line", !line.NumberOnly, on =>
            {
                LayoutRules.SetNumberOnly(section, line.Id, !on);
                _status("");
                _changed();
            });
            showLine.Margin = new Thickness(8, 0, 4, 0);
            showLine.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(showLine, 2);
            grid.Children.Add(showLine);

            var bin = new BinButton(() =>
            {
                LayoutRules.RemoveLine(section, line.Id);
                Refresh();
            });
            Grid.SetColumn(bin, 3);
            grid.Children.Add(bin);

            return new Border
            {
                Height = LineRowHeight,
                Margin = new Thickness(0, 0, 0, LineRowGap),
                Padding = new Thickness(0, 0, 2, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeNS,
                Child = grid,
            };
        }

        private void OnLineMoved(int from, int to)
        {
            int sel = _selected();
            if (sel < 0 || sel >= _settings.Sections.Count) return;
            LayoutRules.MoveLine(_settings.Sections[sel], from, to);
            Refresh();
        }

        // Every change to the lines redraws this panel (so a new color, order or line shows at once) and the sensor list.
        private void Refresh()
        {
            _status("");
            _changed();
            _linesChanged();
            Rebuild();
        }

        private void PickColor(SectionConfig section, int index)
        {
            if (index < 0 || index >= section.Lines.Count) return;
            var line = section.Lines[index];
            var popup = new ColorPopup(line.Color);
            var owner = Window.GetWindow(this);
            if (owner != null) popup.Owner = owner;
            popup.ShowDialog();
            if (popup.Result == null) return;
            section.Lines[index] = line with { Color = popup.Result };
            Refresh();
        }
    }
}
