using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Platform
{
    // Driverless sensors: Windows performance counters (pdh.dll) and the memory API. API-UNVERIFIED: written from
    // the documented pdh.dll signatures; it could not be run in the build sandbox.
    public sealed class WindowsCounters : ISensorSource, IDisposable
    {
        private const string Unavailable = "Windows counters not available";
        private const uint PdhMoreData = 0x800007D2;
        private const uint PdhFmtDouble = 0x00000200;

        [StructLayout(LayoutKind.Sequential)]
        private struct PdhItem
        {
            public IntPtr Name;
            public uint CStatus;
            public double Value;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MemoryStatusEx
        {
            public uint Length;
            public uint MemoryLoad;
            public ulong TotalPhys;
            public ulong AvailPhys;
            public ulong TotalPageFile;
            public ulong AvailPageFile;
            public ulong TotalVirtual;
            public ulong AvailVirtual;
            public ulong AvailExtendedVirtual;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhOpenQueryW(string? dataSource, IntPtr userData, out IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhAddEnglishCounterW(IntPtr query, string path, IntPtr userData, out IntPtr counter);

        [DllImport("pdh.dll")]
        private static extern uint PdhCollectQueryData(IntPtr query);

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)]
        private static extern uint PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref uint bufferSize, out uint itemCount, IntPtr buffer);

        [DllImport("pdh.dll")]
        private static extern uint PdhCloseQuery(IntPtr query);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GlobalMemoryStatusEx(ref MemoryStatusEx status);

        private sealed class Group
        {
            public IntPtr Query;
            public readonly List<IntPtr> Counters = new List<IntPtr>();
            public bool Primed;
        }

        private readonly Action<string> _log;
        private readonly object _lock = new object();
        private Group? _cpu, _gpuEngine, _gpuMem, _disk;
        private bool _open;
        private List<string> _luids = new List<string>();

        public WindowsCounters(Action<string> log) => _log = log;

        private void SafeLog(string code)
        {
            try { _log(code); }
            catch (Exception) { /* logging never breaks the sensors */ }
        }

        // ---- PDH helpers ----

        private static Group? OpenGroup(params string[] paths)
        {
            if (PdhOpenQueryW(null, IntPtr.Zero, out IntPtr q) != 0) return null;
            var g = new Group { Query = q };
            foreach (string path in paths)
            {
                if (PdhAddEnglishCounterW(q, path, IntPtr.Zero, out IntPtr c) != 0) continue;
                g.Counters.Add(c);
            }
            if (g.Counters.Count == 0)
            {
                PdhCloseQuery(q);
                return null;
            }
            return g;
        }

        private static void CloseGroup(Group? g)
        {
            if (g != null) PdhCloseQuery(g.Query);
        }

        // One collect for the whole group; a rate counter has no value until the second collect.
        private static bool Collect(Group g)
        {
            bool ok = PdhCollectQueryData(g.Query) == 0;
            g.Primed = true;
            return ok;
        }

        // Instance name and value of every valid instance of a wildcard counter.
        private static List<KeyValuePair<string, double>> ReadArray(IntPtr counter)
        {
            var result = new List<KeyValuePair<string, double>>();
            for (int attempt = 0; attempt < 3; attempt++)
            {
                uint size = 0, count = 0;
                uint rc = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, out count, IntPtr.Zero);
                if (rc != PdhMoreData || size == 0) return result;
                IntPtr buf = Marshal.AllocHGlobal((int)size);
                try
                {
                    rc = PdhGetFormattedCounterArrayW(counter, PdhFmtDouble, ref size, out count, buf);
                    if (rc == PdhMoreData) continue; // the instance list grew between the two calls
                    if (rc != 0) return result;
                    int step = Marshal.SizeOf<PdhItem>();
                    for (int i = 0; i < count; i++)
                    {
                        PdhItem item = Marshal.PtrToStructure<PdhItem>(IntPtr.Add(buf, i * step));
                        string? name = Marshal.PtrToStringUni(item.Name);
                        if (name == null) continue;
                        if (item.CStatus != 0 && item.CStatus != 1) continue; // valid data or new data only
                        if (!double.IsFinite(item.Value)) continue;
                        result.Add(new KeyValuePair<string, double>(name, item.Value));
                    }
                    return result;
                }
                finally
                {
                    Marshal.FreeHGlobal(buf);
                }
            }
            return result;
        }

        // ---- instance name parsing ----

        // "pid_123_luid_0x00000000_0x0000E7B5_phys_0_eng_0_engtype_3D" -> luid "0x00000000_0x0000E7B5", type "3D"
        private static bool ParseEngine(string name, out string luid, out string type)
        {
            luid = "";
            type = "";
            int l = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            int p = name.IndexOf("_phys", StringComparison.OrdinalIgnoreCase);
            int t = name.IndexOf("engtype_", StringComparison.OrdinalIgnoreCase);
            if (l < 0 || p <= l || t < 0) return false;
            luid = name.Substring(l + 5, p - (l + 5));
            type = name.Substring(t + 8);
            return luid.Length > 0 && type.Length > 0;
        }

        // "luid_0x00000000_0x0000E7B5_phys_0" -> "0x00000000_0x0000E7B5"
        private static bool ParseAdapter(string name, out string luid)
        {
            luid = "";
            int l = name.IndexOf("luid_", StringComparison.OrdinalIgnoreCase);
            int p = name.IndexOf("_phys", StringComparison.OrdinalIgnoreCase);
            if (l < 0 || p <= l) return false;
            luid = name.Substring(l + 5, p - (l + 5));
            return luid.Length > 0;
        }

        // "0 C:" -> 0 ; "_Total" -> not a disk
        private static bool ParseDisk(string name, out int n)
        {
            n = 0;
            string first = name.Split(' ')[0];
            return int.TryParse(first, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        }

        private static bool ParseCpu(string name, out int n)
        {
            n = 0;
            return int.TryParse(name, NumberStyles.None, CultureInfo.InvariantCulture, out n);
        }

        // ---- ISensorSource ----

        public IReadOnlyList<SensorInfo> Probe()
        {
            lock (_lock)
            {
                CloseAll();
                var list = new List<SensorInfo>();
                _cpu = OpenGroup(@"\Processor(*)\% Processor Time");
                _gpuEngine = OpenGroup(@"\GPU Engine(*)\Utilization Percentage");
                _gpuMem = OpenGroup(@"\GPU Adapter Memory(*)\Dedicated Usage");
                _disk = OpenGroup(@"\PhysicalDisk(*)\Disk Read Bytes/sec", @"\PhysicalDisk(*)\Disk Write Bytes/sec");
                _open = _cpu != null;

                if (!_open) SafeLog("E-CATALOG");
                string? why = _open ? null : Unavailable;

                list.Add(new SensorInfo("cpu.total", "CPU", "CPU total", SensorKind.Percent, _open, why));
                for (int i = 0; i < Environment.ProcessorCount; i++)
                    list.Add(new SensorInfo("cpu.thread." + i.ToString(CultureInfo.InvariantCulture), "CPU",
                        "CPU thread " + i.ToString(CultureInfo.InvariantCulture), SensorKind.Percent, _open, why));

                list.Add(new SensorInfo("ram.used.mb", "Memory", "Memory used", SensorKind.Megabytes, true, null));
                list.Add(new SensorInfo("ram.used.pct", "Memory", "Memory used (percent)", SensorKind.Percent, true, null));

                if (_open)
                {
                    // Two collects a moment apart, so rate counters have a value and the instance names are known.
                    foreach (var g in new[] { _cpu, _gpuEngine, _gpuMem, _disk })
                        if (g != null) Collect(g);
                    System.Threading.Thread.Sleep(150);
                    foreach (var g in new[] { _cpu, _gpuEngine, _gpuMem, _disk })
                        if (g != null) Collect(g);

                    var luids = new SortedSet<string>(StringComparer.Ordinal);
                    var gpuWithMem = new HashSet<string>(StringComparer.Ordinal);
                    if (_gpuEngine != null)
                        foreach (var kv in ReadArray(_gpuEngine.Counters[0]))
                            if (ParseEngine(kv.Key, out string luid, out _)) luids.Add(luid);
                    if (_gpuMem != null)
                        foreach (var kv in ReadArray(_gpuMem.Counters[0]))
                            if (ParseAdapter(kv.Key, out string luid)) { luids.Add(luid); gpuWithMem.Add(luid); }
                    // The LUID is new at every start, so GPU N is numbered by adapter name (GpuOrder); the name is shown too.
                    var names = GpuAdapters.Names();
                    var order = GpuOrder.Sort(luids.Select(l => new GpuOrder.Adapter(l, names.TryGetValue(l, out string? nm) ? nm : null)));
                    _luids = order.Select(a => a.Luid).ToList();
                    for (int n = 0; n < order.Count; n++)
                    {
                        string ns = n.ToString(CultureInfo.InvariantCulture);
                        string clean = GpuOrder.CleanName(order[n].Name);
                        string who = clean.Length > 0 ? "GPU " + ns + " (" + clean + ")" : "GPU " + ns;
                        list.Add(new SensorInfo("gpu." + ns + ".usage", "GPU", who + " usage", SensorKind.Percent, true, null));
                        if (gpuWithMem.Contains(order[n].Luid))
                            list.Add(new SensorInfo("gpu." + ns + ".mem.mb", "GPU", who + " dedicated memory", SensorKind.Megabytes, true, null));
                    }

                    var disks = new SortedSet<int>();
                    if (_disk != null)
                        foreach (var kv in ReadArray(_disk.Counters[0]))
                            if (ParseDisk(kv.Key, out int d)) disks.Add(d);
                    foreach (int d in disks)
                    {
                        string ds = d.ToString(CultureInfo.InvariantCulture);
                        list.Add(new SensorInfo("disk." + ds + ".read", "Disk", "Disk " + ds + " read", SensorKind.BytesPerSec, true, null));
                        list.Add(new SensorInfo("disk." + ds + ".write", "Disk", "Disk " + ds + " write", SensorKind.BytesPerSec, true, null));
                    }
                }
                return list;
            }
        }

        public IReadOnlyDictionary<string, double?> Read(IReadOnlyCollection<string> ids)
        {
            var result = new Dictionary<string, double?>();
            foreach (string id in ids) result[id] = null;
            lock (_lock)
            {
                bool wantCpu = ids.Any(i => i.StartsWith("cpu.", StringComparison.Ordinal));
                bool wantUsage = ids.Any(i => i.StartsWith("gpu.", StringComparison.Ordinal) && i.EndsWith(".usage", StringComparison.Ordinal));
                bool wantMem = ids.Any(i => i.StartsWith("gpu.", StringComparison.Ordinal) && i.EndsWith(".mem.mb", StringComparison.Ordinal));
                bool wantDisk = ids.Any(i => i.StartsWith("disk.", StringComparison.Ordinal));

                if (wantCpu && _cpu != null) Guard(() => ReadCpu(result));
                if (wantUsage && _gpuEngine != null) Guard(() => ReadGpuUsage(result));
                if (wantMem && _gpuMem != null) Guard(() => ReadGpuMemory(result));
                if (wantDisk && _disk != null) Guard(() => ReadDisks(result));
            }
            if (ids.Any(i => i.StartsWith("ram.", StringComparison.Ordinal))) Guard(() => ReadRam(result));
            return result;
        }

        private void Guard(Action a)
        {
            try { a(); }
            catch (Exception) { SafeLog("E-SENSOR"); }
        }

        private static void Put(Dictionary<string, double?> result, string id, double v)
        {
            if (result.ContainsKey(id)) result[id] = v;
        }

        private void ReadCpu(Dictionary<string, double?> result)
        {
            var g = _cpu!;
            if (!Collect(g)) return;
            foreach (var kv in ReadArray(g.Counters[0]))
            {
                double v = Math.Min(100, Math.Max(0, kv.Value));
                if (string.Equals(kv.Key, "_Total", StringComparison.OrdinalIgnoreCase)) Put(result, "cpu.total", v);
                else if (ParseCpu(kv.Key, out int n)) Put(result, "cpu.thread." + n.ToString(CultureInfo.InvariantCulture), v);
            }
        }

        private void ReadGpuUsage(Dictionary<string, double?> result)
        {
            var g = _gpuEngine!;
            if (!Collect(g)) return;
            // sum per adapter and engine type; the adapter shows the busiest engine type
            var sums = new Dictionary<string, Dictionary<string, double>>(StringComparer.Ordinal);
            foreach (var kv in ReadArray(g.Counters[0]))
            {
                if (!ParseEngine(kv.Key, out string luid, out string type)) continue;
                if (!sums.TryGetValue(luid, out var byType)) sums[luid] = byType = new Dictionary<string, double>(StringComparer.OrdinalIgnoreCase);
                byType[type] = (byType.TryGetValue(type, out double old) ? old : 0) + kv.Value;
            }
            for (int n = 0; n < _luids.Count; n++)
            {
                if (!sums.TryGetValue(_luids[n], out var byType)) { Put(result, "gpu." + n.ToString(CultureInfo.InvariantCulture) + ".usage", 0); continue; }
                Put(result, "gpu." + n.ToString(CultureInfo.InvariantCulture) + ".usage", Math.Min(100, byType.Values.DefaultIfEmpty(0).Max()));
            }
        }

        private void ReadGpuMemory(Dictionary<string, double?> result)
        {
            var g = _gpuMem!;
            if (!Collect(g)) return;
            foreach (var kv in ReadArray(g.Counters[0]))
            {
                if (!ParseAdapter(kv.Key, out string luid)) continue;
                int n = _luids.IndexOf(luid);
                if (n >= 0) Put(result, "gpu." + n.ToString(CultureInfo.InvariantCulture) + ".mem.mb", kv.Value / 1048576.0);
            }
        }

        private void ReadDisks(Dictionary<string, double?> result)
        {
            var g = _disk!;
            if (!Collect(g)) return;
            for (int c = 0; c < g.Counters.Count; c++)
            {
                string suffix = c == 0 ? ".read" : ".write";
                foreach (var kv in ReadArray(g.Counters[c]))
                    if (ParseDisk(kv.Key, out int n)) Put(result, "disk." + n.ToString(CultureInfo.InvariantCulture) + suffix, Math.Max(0, kv.Value));
            }
        }

        private static void ReadRam(Dictionary<string, double?> result)
        {
            var m = new MemoryStatusEx { Length = (uint)Marshal.SizeOf<MemoryStatusEx>() };
            if (!GlobalMemoryStatusEx(ref m)) return;
            Put(result, "ram.used.mb", (m.TotalPhys - m.AvailPhys) / 1048576.0);
            Put(result, "ram.used.pct", m.MemoryLoad);
        }

        private void CloseAll()
        {
            CloseGroup(_cpu);
            CloseGroup(_gpuEngine);
            CloseGroup(_gpuMem);
            CloseGroup(_disk);
            _cpu = _gpuEngine = _gpuMem = _disk = null;
            _open = false;
        }

        public void Dispose()
        {
            lock (_lock) CloseAll();
        }
    }
}
