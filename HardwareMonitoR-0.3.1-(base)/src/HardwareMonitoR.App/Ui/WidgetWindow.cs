using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using HardwareMonitoR.App.Platform;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Ui
{
    public sealed class WidgetWindow : Window
    {
        // What the loop thread needs from the layout, copied on the UI thread so the loop never reads a list that is being edited.
        private sealed record SectionPlan(IReadOnlyList<LineConfig> Lines, double? FixedScale, string Unit, int Height);
        private sealed record Plan(IReadOnlyList<SectionPlan> Sections, IReadOnlyList<string> Ids, bool NeedNet);
        private sealed record ViewFrame(Plan Plan, IReadOnlyList<SectionView> Views, IReadOnlyList<IReadOnlyList<NumberItem>> Items,
            IReadOnlyList<double> Maxes, IReadOnlyList<DateTime> Times, int Slots);

        private sealed class Row
        {
            public Grid Host = new Grid();
            public ColumnDefinition NumberColumn = new ColumnDefinition();
            public SectionChart Chart = new SectionChart();
            public NumbersColumn Numbers = new NumbersColumn();
        }

        private readonly Settings _settings;
        private readonly Collector _collector;
        private readonly DebugLog _log;

        private readonly Border _root = new Border();
        private readonly StackPanel _stack = new StackPanel();
        private readonly List<Row> _rows = new List<Row>();
        private readonly TimeAxisControl _axis = new TimeAxisControl();
        private readonly Grid _axisHost = new Grid();
        private readonly Grid _editLayer = new Grid();
        private readonly Rectangle _outline = new Rectangle();
        private readonly Rectangle _frameLine = new Rectangle();
        private readonly Line _divider = new Line();
        private readonly DispatcherTimer _pollTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };

        private CancellationTokenSource? _cts;
        private Task? _loop;
        private bool _editVisuals;
        private volatile Plan _plan = new Plan(Array.Empty<SectionPlan>(), Array.Empty<string>(), false);
        private volatile IReadOnlyDictionary<string, SensorKind> _kinds = new Dictionary<string, SensorKind>();
        private volatile IReadOnlyDictionary<string, string> _names = new Dictionary<string, string>();
        private double _widthDip = HeightRules.DefaultWidth;
        private double _columnWidth = HeightRules.NumberPartWidth;   // the number column right of the charts
        private double _widestName;                                  // DIP, the longest sensor name shown, at its font

        public event Action<Point>? MenuRequested;
        public event Action? SettingsRequested;

        // The width of the number column in use (automatic, or the one set by dragging its line).
        public double ColumnWidth => _columnWidth;

        public ButtonStrip Strip { get; } = new ButtonStrip();
        public WindowControl? Control { get; set; }
        public EditMode? Edit { get; set; }

        public WidgetWindow(Settings settings, Collector collector, DebugLog log)
        {
            _settings = settings;
            _collector = collector;
            _log = log;

            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            ResizeMode = ResizeMode.NoResize;
            Topmost = false;
            Focusable = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Title = "HardwareMonitoR";
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);

            BuildFrame();
            SizeChanged += (s, e) => OnResized();
            _pollTimer.Tick += (s, e) => PollClickThrough();
            IsVisibleChanged += (s, e) =>
            {
                if (IsVisible) _pollTimer.Start(); else _pollTimer.Stop();
            };
            Strip.MenuClicked += OnMenuClicked;
            Strip.SettingsClicked += () => SettingsRequested?.Invoke();
        }

        private void BuildFrame()
        {
            _root.Background = Theme.Panel(_settings.Opacity);
            _root.CornerRadius = new CornerRadius(6);
            _root.SnapsToDevicePixels = true;

            // The bottom row: time labels, with the three buttons at the right end of the same row.
            _axisHost.Height = HeightRules.AxisHeight;
            _axisHost.Children.Add(_axis);
            _axisHost.Children.Add(Strip);
            _axis.RightReserve = ButtonStrip.Reserved;

            var layers = new Grid();
            layers.Children.Add(_stack);

            _frameLine.Stroke = Theme.Of(Palette.Border);
            _frameLine.StrokeThickness = 1;
            _frameLine.RadiusX = 6;
            _frameLine.RadiusY = 6;
            _frameLine.IsHitTestVisible = false;
            layers.Children.Add(_frameLine);

            _editLayer.IsHitTestVisible = false;
            _editLayer.Visibility = Visibility.Collapsed;
            _outline.Stroke = Theme.Of(Palette.Accent);
            _outline.StrokeThickness = 1;
            _outline.StrokeDashArray = new DoubleCollection { 4, 3 };
            _outline.RadiusX = 6;
            _outline.RadiusY = 6;
            _outline.IsHitTestVisible = false;
            // The line between the charts and the number column; EditMode lets it be dragged.
            _divider.Stroke = Theme.Of(Palette.Accent);
            _divider.StrokeThickness = 1.5;
            _divider.StrokeDashArray = new DoubleCollection { 2, 2 };
            _divider.X1 = 0;
            _divider.X2 = 0;
            _divider.Y1 = 0;
            _divider.Y2 = 0;
            _divider.HorizontalAlignment = HorizontalAlignment.Left;
            _divider.VerticalAlignment = VerticalAlignment.Top;
            _divider.IsHitTestVisible = false;
            _divider.Visibility = Visibility.Collapsed;
            _editLayer.Children.Add(_outline);
            _editLayer.Children.Add(_divider);
            layers.Children.Add(_editLayer);

            _root.Child = layers;
            Content = _root;
        }

        // The sections to draw. Until the first layout exists (first start, while the sensors are still being found)
        // one empty section stands in; it is not written to the settings.
        private IReadOnlyList<SectionConfig> Shown() =>
            _settings.Sections.Count > 0 ? _settings.Sections : new[] { new SectionConfig() };

        // Rebuilds one grid per section (the chart, then the number column), each with its own height, then the bottom row.
        private void BuildSections()
        {
            _stack.Children.Clear();
            _rows.Clear();
            foreach (var section in Shown())
            {
                var row = new Row();
                row.Host.Height = LayoutRules.ClampHeight(section.Height);
                row.Host.Margin = new Thickness(HeightRules.HPad / 2.0, 0, HeightRules.HPad / 2.0, 0);
                row.Host.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                row.NumberColumn.Width = new GridLength(_columnWidth);
                row.Host.ColumnDefinitions.Add(row.NumberColumn);
                Grid.SetColumn(row.Chart, 0);
                Grid.SetColumn(row.Numbers, 1);
                row.Host.Children.Add(row.Chart);
                row.Host.Children.Add(row.Numbers);
                _stack.Children.Add(row.Host);
                _rows.Add(row);
            }
            _stack.Children.Add(_axisHost);
        }

        // The width of the number column: the one set by dragging its line (Settings.ColumnWidth), or else the number
        // part plus the longest sensor name shown, held to a share of the widget.
        private double ComputeColumn(double widgetWidth) =>
            HeightRules.ColumnWidthFor(_settings.ColumnWidth, _widestName, widgetWidth);

        private void UpdateColumns()
        {
            _columnWidth = ComputeColumn(_widthDip);
            foreach (var row in _rows) row.NumberColumn.Width = new GridLength(_columnWidth);
            _axis.Slots = HeightRules.Slots(_widthDip, _columnWidth);
            PositionDivider();
        }

        // Called by EditMode while the line is dragged (and when a double click gives the automatic width back).
        public void ApplyColumnWidth() => UpdateColumns();

        // The dotted line sits on the left edge of the number column, over the section rows only.
        private void PositionDivider()
        {
            double x = ActualWidth - HeightRules.HPad / 2.0 - _columnWidth;
            double sections = Math.Max(0, ActualHeight - HeightRules.AxisHeight);
            _divider.Margin = new Thickness(Math.Max(0, x), 0, 0, 0);
            _divider.Y2 = sections;
            _divider.Visibility = _editVisuals && sections > 0 ? Visibility.Visible : Visibility.Collapsed;
        }

        // Measures every sensor name that is shown at the font its section uses, and keeps the widest.
        private void MeasureNames()
        {
            double ppd = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            var names = _names;
            double widest = 0;
            foreach (var section in Shown())
            {
                int n = section.Lines.Count;
                if (n == 0) continue;
                int height = LayoutRules.ClampHeight(section.Height);
                double font = n <= 4 ? NumberLayout.FixedFont(height, n) : NumberLayout.MovingFont(height);
                double nameFont = NumberLayout.NameFont(font);
                foreach (var line in section.Lines)
                {
                    string name = names.TryGetValue(line.Id, out string? known) ? known : line.Id;
                    widest = Math.Max(widest, NumbersColumn.NameWidth(name, nameFont, ppd));
                }
            }
            _widestName = widest;
        }

        private void OnResized()
        {
            _widthDip = ActualWidth > 0 ? ActualWidth : Width;
            UpdateColumns();
            PositionDivider();
        }

        public void SetEditVisuals(bool on)
        {
            _editVisuals = on;
            _editLayer.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            PositionDivider();
        }

        // The kind and the name of every sensor id, so numbers and scales use the right unit and each number can be
        // labeled. Unknown ids count as Percent and show their id. The widest name decides the width of the number column.
        public void SetCatalog(IReadOnlyList<SensorInfo> catalog)
        {
            var kinds = new Dictionary<string, SensorKind>();
            var names = new Dictionary<string, string>();
            foreach (var s in catalog)
            {
                kinds[s.Id] = s.Kind;
                names[s.Id] = s.Name;
            }
            _kinds = kinds;
            _names = names;
            MeasureNames();
            UpdateColumns();
        }

        public void ApplySettings()
        {
            var sections = Shown();
            double w = HeightRules.ClampWidth(_settings.Width);
            double h = HeightRules.WidgetHeight(sections.Select(s => LayoutRules.ClampHeight(s.Height)));
            MeasureNames();
            _columnWidth = ComputeColumn(Edit != null && Edit.Active && ActualWidth > 0 ? ActualWidth : w);
            BuildSections();
            SnapshotPlan();
            if (Edit == null || !Edit.Active)
            {
                if (double.IsNaN(Width) || Math.Abs(Width - w) > 0.01) Width = w;
                Left = _settings.Left;
                Top = _settings.Top;
            }
            Height = h;
            _widthDip = Edit != null && Edit.Active && ActualWidth > 0 ? ActualWidth : w;
            UpdateColumns();
            _root.Background = Theme.Panel(_settings.Opacity);
            Strip.SetState(_settings.Locked);
            if (_settings.Hidden)
            {
                if (IsVisible) Hide();
            }
            else if (!IsVisible)
            {
                Show();
            }
        }

        private void SnapshotPlan()
        {
            var sections = Shown()
                .Select(s => new SectionPlan(s.Lines.ToList(), s.FixedScale, s.Unit, LayoutRules.ClampHeight(s.Height)))
                .ToList();
            var ids = sections.SelectMany(s => s.Lines.Select(l => l.Id)).Distinct().ToList();
            bool needNet = ids.Any(i => i.StartsWith("net.", StringComparison.Ordinal));
            _plan = new Plan(sections, ids, needNet);
        }

        private void OnMenuClicked()
        {
            var r = Strip.ScreenRect();
            double scale = VisualTreeHelper.GetDpi(this).DpiScaleX;
            if (r.HasValue) MenuRequested?.Invoke(new Point(r.Value.Left / scale, r.Value.Bottom / scale));
        }

        private void PollClickThrough()
        {
            try
            {
                var wc = Control;
                if (wc == null || !IsVisible) return;
                if (Edit != null && Edit.Active)
                {
                    wc.SetClickThrough(false);
                    return;
                }
                if (!NativeMethods.TryGetCursor(out double x, out double y)) return;
                var rect = Strip.ScreenRect();
                bool inStrip = false;
                if (rect.HasValue)
                {
                    var r = rect.Value;
                    inStrip = x >= r.Left - 2 && x <= r.Right + 2 && y >= r.Top - 2 && y <= r.Bottom + 2;
                }
                Strip.Hover = inStrip ? Strip.HitTest(new Point(x, y)) : -1;
                wc.SetClickThrough(!inStrip);
            }
            catch (Exception)
            {
                _log.Event("E-UI");
            }
        }

        // ---- reading loop ----

        public void StartLoop()
        {
            if (_cts != null) return;
            var cts = new CancellationTokenSource();
            _cts = cts;
            _loop = Task.Run(() => RunLoop(cts.Token));
        }

        public void StopLoop()
        {
            var cts = _cts;
            if (cts == null) return;
            _cts = null;
            try { cts.Cancel(); } catch (Exception) { /* ignore */ }
            try { _loop?.Wait(2000); } catch (Exception) { /* ignore */ }
            cts.Dispose();
        }

        private void RunLoop(CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                var sw = Stopwatch.StartNew();
                try
                {
                    var plan = _plan;
                    _collector.Tick(plan.Ids, plan.NeedNet);
                    int slots = HeightRules.Slots(_widthDip, _columnWidth);
                    var frame = BuildViewData(plan, slots);
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => Apply(frame)));
                }
                catch (Exception)
                {
                    _log.Event("E-LOOP");
                    token.WaitHandle.WaitOne(1000);
                    continue;
                }
                int delay = (int)Math.Max(50, _settings.PollMs - sw.ElapsedMilliseconds);
                token.WaitHandle.WaitOne(delay);
            }
        }

        private SensorKind KindOf(string id) => _kinds.TryGetValue(id, out SensorKind k) ? k : SensorKind.Percent;

        private string NameOf(string id) => _names.TryGetValue(id, out string? n) ? n : id;

        private ViewFrame BuildViewData(Plan plan, int slots)
        {
            bool label = _widthDip >= 400;
            var store = _collector.Store;
            var views = new List<SectionView>();
            var items = new List<IReadOnlyList<NumberItem>>();
            var maxes = new List<double>();
            foreach (var sec in plan.Sections)
            {
                var lineViews = new List<LineView>();
                var numbers = new List<NumberItem>();
                var series = new List<ScaleRules.SeriesInfo>();
                SensorKind? firstCharted = null;
                foreach (var line in sec.Lines)
                {
                    // A number-only line has no chart line: only its newest reading is needed.
                    var values = store.Values(line.Id, line.NumberOnly ? 1 : slots);
                    SensorKind kind = KindOf(line.Id);
                    double largest = 0;
                    foreach (double? v in values)
                        if (v.HasValue && v.Value > largest) largest = v.Value;
                    series.Add(new ScaleRules.SeriesInfo(kind, line.NumberOnly, largest));
                    if (!line.NumberOnly)
                    {
                        firstCharted ??= kind;
                        lineViews.Add(new LineView(line.Color, values));
                    }
                    double? newest = values.Count > 0 ? values[values.Count - 1] : null;
                    numbers.Add(new NumberItem(line.Color, Format.Value(kind, newest, sec.Unit), newest, NameOf(line.Id), line.NumberOnly));
                }
                double max = ScaleRules.SectionMax(sec.FixedScale, series, sec.Unit);
                string maxLabel = firstCharted.HasValue ? Format.Value(firstCharted.Value, max, sec.Unit) : "";
                views.Add(new SectionView(lineViews, max, maxLabel, slots, label));
                items.Add(numbers);
                maxes.Add(max);
            }
            return new ViewFrame(plan, views, items, maxes, store.Times(slots), slots);
        }

        private void Apply(ViewFrame f)
        {
            try
            {
                if (!ReferenceEquals(f.Plan, _plan) || f.Views.Count != _rows.Count) return;
                for (int i = 0; i < _rows.Count; i++)
                {
                    _rows[i].Chart.Update(f.Views[i]);
                    _rows[i].Numbers.Update(f.Items[i], f.Plan.Sections[i].Height, f.Maxes[i]);
                }
                _axis.Slots = f.Slots;
                _axis.Update(f.Times, _settings.PollMs);
            }
            catch (Exception)
            {
                _log.Event("E-UI");
            }
        }
    }
}
