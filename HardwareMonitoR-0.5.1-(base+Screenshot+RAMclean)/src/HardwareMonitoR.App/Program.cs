using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using HardwareMonitoR.App.Platform;
using HardwareMonitoR.App.Ui;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App
{
    internal static class Program
    {
        [STAThread]
        private static int Main(string[] args)
        {
            // Per-monitor DPI awareness is set here, before any window exists. (It used to be in app.manifest, which the
            // Windows Forms analyzer warns about, WFO0003.)
            System.Windows.Forms.Application.SetHighDpiMode(System.Windows.Forms.HighDpiMode.PerMonitorV2);

            string root = Environment.GetEnvironmentVariable("HARDWAREMONITOR_ROOT") ?? "";
            if (string.IsNullOrWhiteSpace(root))
            {
                string baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                root = Path.GetDirectoryName(baseDir) ?? baseDir;
            }
            root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            var paths = new AppPaths(root);

            // The one-time setup run by the launcher: needs administrator rights, shows nothing. --install-task creates the
            // start task, --install-driver installs the PawnIO driver; both may be given, so there is one permission prompt.
            // Exit codes: 0 done, 3 start task failed, 4 not elevated, 5 driver install failed.
            bool installTask = args.Any(a => a == "--install-task");
            bool installDriver = args.Any(a => a == "--install-driver");
            if (installTask || installDriver)
            {
                if (!Elevation.IsElevated()) return 4;
                return RunSetup(paths, installTask, installDriver);
            }

            Mutex mutex;
            bool createdNew;
            try
            {
                mutex = new Mutex(true, @"Local\HardwareMonitoR.SingleInstance", out createdNew);
            }
            catch (UnauthorizedAccessException)
            {
                return 0;
            }
            if (!createdNew)
            {
                mutex.Dispose();
                return 0;
            }
            try
            {
                return Run(paths);
            }
            finally
            {
                try { mutex.ReleaseMutex(); } catch (ApplicationException) { /* not owned */ }
                mutex.Dispose();
            }
        }

        private static int RunSetup(AppPaths paths, bool installTask, bool installDriver)
        {
            Ledger ledger;
            try
            {
                ledger = new Ledger(paths);
            }
            catch (Exception)
            {
                return 3;
            }

            int code = 0;
            if (installTask)
            {
                try
                {
                    bool ok = TaskSetup.Install(ledger, new SchtasksStore(paths.Data), new AclStore(),
                        paths.Root, Environment.ProcessPath ?? "", Elevation.CurrentUserSid());
                    if (!ok) code = 3;
                }
                catch (Exception)
                {
                    code = 3;
                }
            }
            if (installDriver)
            {
                try
                {
                    if (DriverSetup.Install(ledger, new DriverPackageStore()) == DriverResult.Failed && code == 0) code = 5;
                }
                catch (Exception)
                {
                    if (code == 0) code = 5;
                }
            }
            return code;
        }

        private static int Run(AppPaths paths)
        {
            var wa = SystemParameters.WorkArea;
            Settings settings = SettingsStore.Load(paths, new RectD(wa.Left, wa.Top, wa.Width, wa.Height));
            // The very first start shows the widget unlocked (movable, on top), so it is easy to find
            // and place. Every later start begins locked.
            bool firstStart = settings.IsFirstStart;

            // Clamp the saved bounds onto a visible screen; edit mode is never active at start.
            RectD clamped = HeightRules.ClampToScreen(
                new RectD(settings.Left, settings.Top, HeightRules.ClampWidth(settings.Width),
                    HeightRules.WidgetHeight(settings.Sections.Count > 0
                        ? settings.Sections.Select(sec => LayoutRules.ClampHeight(sec.Height))
                        : new[] { LayoutRules.DefaultHeight })),
                Displays.All(), Displays.Primary());
            settings.Left = clamped.Left;
            settings.Top = clamped.Top;
            settings.Width = clamped.Width;
            settings.Locked = !firstStart;

            var app = new System.Windows.Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };

            var log = new DebugLog(paths, () => settings.DebugLog, () => DateTime.Now);
            bool elevated = Elevation.IsElevated();
            var engine = new MeterEngine(new SystemClock(), new SystemInterfaces(), new SystemConnections(),
                new SystemProber(), () => new EngineConfig(settings.PingSource, settings.PingTarget), log.Event);
            var counters = new WindowsCounters(log.Event);
            var hardware = new HardwareSensors(elevated, log.Event);
            var net = new EngineSensors();
            var hub = new SensorHub(new ISensorSource[] { counters, hardware, net }, log.Event);
            var store = new SeriesStore(HeightRules.HistoryCapacity, () => DateTime.Now);
            var collector = new Collector(hub, engine, net, store);

            var window = new WidgetWindow(settings, collector, log);
            var wc = new WindowControl(window);
            window.Control = wc;
            var edit = new EditMode(window, wc, settings);
            window.Edit = edit;
            var tray = new TrayHost();
            var ledger = new Ledger(paths);
            var presets = new PresetStore(paths);
            var services = new ServiceStore();
            var tasks = new SchtasksStore(paths.Data);

            bool noSave = false;
            bool closed = false;
            SettingsWindow? settingsWindow = null;
            IReadOnlyList<SensorInfo> catalog = new List<SensorInfo>();
            int probing = 0;

            app.DispatcherUnhandledException += (s, e) =>
            {
                log.Event("E-UI");
                e.Handled = true;
            };
            AppDomain.CurrentDomain.UnhandledException += (s, e) => log.Event("E-UI");

            void Save()
            {
                if (noSave) return;
                try { SettingsStore.Save(paths, settings); }
                catch (Exception) { log.Event("E-UI"); }
            }

            void CopyBounds()
            {
                settings.Left = window.Left;
                settings.Top = window.Top;
                settings.Width = window.Width;
            }

            void Shutdown(bool save)
            {
                if (closed) return;
                closed = true;
                if (!save) noSave = true;
                if (save)
                {
                    if (edit.Active) edit.Exit();
                    CopyBounds();
                    Save();
                }
                try { window.StopLoop(); } catch (Exception) { log.Event("E-UI"); }
                try { counters.Dispose(); } catch (Exception) { log.Event("E-UI"); }
                try { hardware.Dispose(); } catch (Exception) { log.Event("E-UI"); }
                wc.Dispose();
                tray.Dispose();
                app.Shutdown();
            }

            void ShowForEdit()
            {
                if (settings.Hidden)
                {
                    settings.Hidden = false;
                    window.ApplySettings();
                    Save();
                }
            }

            void ToggleEdit()
            {
                ShowForEdit();
                edit.Toggle();
            }

            // Screenshot: the hotkey is registered again whenever it changes. Returns a message when Windows refuses the key.
            var shots = new ScreenshotService(settings, () => Save(), code => log.Event(code));
            bool shotKeyOk = true;

            string? ApplyScreenshotKey(string text)
            {
                Hotkey? key;
                if (!Hotkey.TryParse(text, out key)) key = null;
                bool ok = wc.SetScreenshotHotkey(key, () => shots.Start(false));
                shotKeyOk = ok;
                if (ok || !key.HasValue) return null;
                return "The screenshot hotkey " + text + " is used by another program. Choose another one in Screenshot settings.";
            }

            string ScreenshotLabel() =>
                settings.ScreenshotHotkey == Hotkey.OffText ? "Screenshot"
                : shotKeyOk ? "Screenshot (" + settings.ScreenshotHotkey + ")"
                : "Screenshot (" + settings.ScreenshotHotkey + " is taken)";

            // Quick RAM clean (the rocket button): the rocket blinks while it runs (at least MinBusyMs, so a fast clean is
            // seen), then a balloon under the widget shows the result for BalloonMs. One clean at a time.
            var cleaner = new MemoryCleaner();
            int cleaning = 0;

            async void RamClean()
            {
                if (Interlocked.Exchange(ref cleaning, 1) == 1) return;
                window.Strip.SetBusy(true);
                string text;
                try
                {
                    Task<CleanResult> work = Task.Run(() => cleaner.Run());
                    await Task.WhenAll(work, Task.Delay(MemoryCleanRules.MinBusyMs));
                    CleanResult r = work.Result;
                    text = MemoryCleanRules.Message(r.Worked, r.UsedBeforeMb, r.UsedAfterMb, r.StandbyPurged);
                }
                catch (Exception)
                {
                    log.Event("E-RAM");
                    text = MemoryCleanRules.Message(false, 0, 0, false);
                }
                window.Strip.SetBusy(false);
                Interlocked.Exchange(ref cleaning, 0);
                if (closed) return;
                try { RamBalloon.ShowFor(window, text); }
                catch (Exception) { log.Event("E-UI"); }
            }

            string? exe = Environment.ProcessPath;
            bool taskKnown() => ledger.Has(Names.KindTask, Names.TaskName);
            bool canAutostart() => elevated && taskKnown() && exe != null;

            // Looks for sensors in the background; the widget is already on screen.
            void Probe()
            {
                if (Interlocked.Exchange(ref probing, 1) == 1) return;
                Task.Run(() =>
                {
                    IReadOnlyList<SensorInfo> found = new List<SensorInfo>();
                    try
                    {
                        IReadOnlyList<string> before = elevated ? services.DriverNames() : new List<string>();
                        found = hub.Rescan();
                        if (elevated)
                        {
                            IReadOnlyList<string> after = services.DriverNames();
                            DriverWatch.Record(ledger, before, after);
                        }
                    }
                    catch (Exception)
                    {
                        log.Event("E-UI");
                    }
                    app.Dispatcher.BeginInvoke(new Action(() =>
                    {
                        try
                        {
                            Interlocked.Exchange(ref probing, 0);
                            catalog = found;
                            window.SetCatalog(found);
                            if (settings.IsFirstStart)
                            {
                                settings.Sections = LayoutRules.DefaultLayout(found);
                                settings.IsFirstStart = false;
                                window.ApplySettings();
                                Save();
                            }
                            settingsWindow?.CatalogUpdated(found);
                        }
                        catch (Exception)
                        {
                            log.Event("E-UI");
                        }
                    }));
                });
            }

            void OpenSettings()
            {
                try
                {
                    if (settingsWindow != null)
                    {
                        settingsWindow.Activate();
                        return;
                    }
                    var w = new SettingsWindow(settings, presets, () =>
                    {
                        window.ApplySettings();
                        Save();
                    }, Probe, ApplyScreenshotKey);
                    settingsWindow = w;
                    w.Closed += (s, e) => settingsWindow = null;
                    w.CatalogUpdated(catalog);
                    w.Show();
                }
                catch (Exception)
                {
                    settingsWindow = null;
                    log.Event("E-UI");
                }
            }

            // Start (the window styles are set before the first Show so Alt+Tab never lists it)
            wc.Apply(settings.KeepAtBottom);
            window.ApplySettings();
            wc.SetClickThrough(settings.Locked);
            wc.RegisterHotkey(ToggleEdit);
            ApplyScreenshotKey(settings.ScreenshotHotkey);
            if (firstStart) edit.Enter();
            window.StartLoop();
            Probe();

            LogRetention.Purge(paths.LogsDir, DateTime.UtcNow);
            var retentionTimer = new DispatcherTimer { Interval = TimeSpan.FromHours(24) };
            retentionTimer.Tick += (s, e) => LogRetention.Purge(paths.LogsDir, DateTime.UtcNow);
            retentionTimer.Start();

            void Change(Action a)
            {
                a();
                window.ApplySettings();
                Save();
            }

            MenuItemModel Opacity(int pct) =>
                new MenuItemModel(pct + "%", settings.Opacity == pct, () => Change(() => settings.Opacity = pct), null);

            MenuItemModel Poll(int ms) =>
                new MenuItemModel(ms + " ms", settings.PollMs == ms, () => Change(() => settings.PollMs = ms), null);

            MenuItemModel AutostartItem()
            {
                if (!canAutostart())
                    return new MenuItemModel("Start with Windows (not running as administrator)", false, null, null);
                return new MenuItemModel("Start with Windows", settings.Autostart, () =>
                {
                    bool want = !settings.Autostart;
                    try
                    {
                        if (Autostart.Set(ledger, tasks, exe!, Elevation.CurrentUserSid(), want)) settings.Autostart = want;
                    }
                    catch (Exception)
                    {
                        log.Event("E-UI");
                    }
                    Save();
                }, null);
            }

            List<MenuItemModel> BuildMenu()
            {
                var items = new List<MenuItemModel>
                {
                    new MenuItemModel("HardwareMonitoR " + AppVersion.Text, false, null, null),
                    new MenuItemModel("Move / resize widget", edit.Active, ToggleEdit, null),
                    new MenuItemModel(ScreenshotLabel(), false, () => shots.Start(true), null),
                    new MenuItemModel("Settings...", false, OpenSettings, null),
                    new MenuItemModel(settings.Hidden ? "Show widget" : "Hide widget", false, () =>
                    {
                        if (!settings.Hidden && edit.Active) edit.Exit();
                        Change(() => settings.Hidden = !settings.Hidden);
                    }, null),
                    new MenuItemModel("Opacity", false, null, new[] { Opacity(10), Opacity(30), Opacity(50), Opacity(75), Opacity(100) }),
                    new MenuItemModel("Polling period", false, null, new[] { Poll(300), Poll(500), Poll(1000), Poll(2000), Poll(3000), Poll(4000) }),
                    new MenuItemModel("Ping source", false, null, new[]
                    {
                        new MenuItemModel("Active connections", settings.PingSource == "active", () => Change(() => settings.PingSource = "active"), null),
                        new MenuItemModel("Fixed target (ICMP)", settings.PingSource == "icmp", () => Change(() => settings.PingSource = "icmp"), null),
                    }),
                    new MenuItemModel("ICMP target", false, null, new[]
                    {
                        new MenuItemModel("1.1.1.1", settings.PingTarget == "1.1.1.1", () => Change(() => settings.PingTarget = "1.1.1.1"), null),
                        new MenuItemModel("8.8.8.8", settings.PingTarget == "8.8.8.8", () => Change(() => settings.PingTarget = "8.8.8.8"), null),
                    }),
                };
                if (settings.Locked)
                    items.Add(new MenuItemModel("Keep at bottom when locked", settings.KeepAtBottom, () => Change(() =>
                    {
                        settings.KeepAtBottom = !settings.KeepAtBottom;
                        wc.SetKeepAtBottom(settings.KeepAtBottom);
                    }), null));
                items.Add(AutostartItem());
                items.Add(new MenuItemModel("Write debug log", settings.DebugLog, () => Change(() => settings.DebugLog = !settings.DebugLog), null));
                items.Add(new MenuItemModel("Remove everything...", false, RemoveEverything, null));
                items.Add(new MenuItemModel("Exit", false, () => Shutdown(true), null));
                return items;
            }

            void ShowMenu(Point p)
            {
                try { new ThemedMenu(BuildMenu()).ShowAt(p); }
                catch (Exception) { log.Event("E-UI"); }
            }

            void RemoveEverything()
            {
                try
                {
                    bool hasData = File.Exists(paths.SettingsFile)
                        || (Directory.Exists(paths.LogsDir) && Directory.EnumerateFiles(paths.LogsDir).Any())
                        || (Directory.Exists(paths.PresetsDir) && Directory.EnumerateFiles(paths.PresetsDir).Any());
                    var drivers = ledger.Entries.Where(e => e.Kind == Names.KindService).Select(e => e.Name).ToList();
                    var dlg = new RemoveDialog(paths.Root, hasData, drivers);
                    dlg.ShowDialog();
                    if (!dlg.Confirmed) return;

                    string script = Path.Combine(paths.Root, "Uninstall.ps1");
                    var psi = new ProcessStartInfo
                    {
                        FileName = "powershell.exe",
                        UseShellExecute = false,
                        CreateNoWindow = true,
                        WorkingDirectory = Path.GetTempPath(),
                    };
                    psi.ArgumentList.Add("-NoProfile");
                    psi.ArgumentList.Add("-ExecutionPolicy");
                    psi.ArgumentList.Add("Bypass");
                    psi.ArgumentList.Add("-File");
                    psi.ArgumentList.Add(script);
                    psi.ArgumentList.Add("-Root");
                    psi.ArgumentList.Add(paths.Root);
                    psi.ArgumentList.Add("-Yes");
                    if (dlg.SaveCopy) psi.ArgumentList.Add("-SaveBackup");

                    string tempNow = Path.GetFullPath(Path.GetTempPath()).TrimEnd(Path.DirectorySeparatorChar);
                    string rootFull = Path.GetFullPath(paths.Root).TrimEnd(Path.DirectorySeparatorChar);
                    if (tempNow.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)
                        || string.Equals(tempNow, rootFull, StringComparison.OrdinalIgnoreCase))
                    {
                        string safe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Temp");
                        psi.Environment["TEMP"] = safe;
                        psi.Environment["TMP"] = safe;
                        psi.WorkingDirectory = safe;
                    }

                    Process.Start(psi);
                    Shutdown(false);
                }
                catch (Exception)
                {
                    log.Event("E-UI");
                }
            }

            tray.MenuRequested += ShowMenu;
            window.MenuRequested += ShowMenu;

            window.Strip.LockClicked += ToggleEdit;
            window.Strip.ScreenshotClicked += () => shots.Start(false);
            window.Strip.RamCleanClicked += RamClean;
            window.SettingsRequested += OpenSettings;
            edit.Left += () =>
            {
                CopyBounds();
                Save();
            };

            app.SessionEnding += (s, e) => Shutdown(true);
            app.Run();
            return 0;
        }
    }
}
