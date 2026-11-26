using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using HardwareMonitoR.Core;
using LibreHardwareMonitor.Hardware;

namespace HardwareMonitoR.App.Platform
{
    // Temperatures, clocks, power, fans, voltages and GPU memory sizes through the sensor library. It needs administrator rights;
    // without them the catalog lists placeholders that explain why. API-UNVERIFIED beyond the README sample
    // (Computer flags, Open, Close, Hardware, SubHardware, Update, Sensors, Name, Value); Identifier, SensorType
    // and HardwareType are used from memory of the library.
    public sealed class HardwareSensors : ISensorSource, IDisposable
    {
        private readonly bool _elevated;
        private readonly Action<string> _log;
        private readonly object _lock = new object();
        private Computer? _computer;
        private readonly Dictionary<string, (IHardware Hw, ISensor Sensor)> _map = new Dictionary<string, (IHardware, ISensor)>();

        public HardwareSensors(bool elevated, Action<string> log)
        {
            _elevated = elevated;
            _log = log;
        }

        private void SafeLog(string code)
        {
            try { _log(code); }
            catch (Exception) { /* logging never breaks the sensors */ }
        }

        private static List<SensorInfo> Placeholders(string reason) => new List<SensorInfo>
        {
            new SensorInfo("hw.cpu.temperature", "Temperatures", "CPU temperature", SensorKind.Celsius, false, reason),
            new SensorInfo("hw.gpu.temperature", "Temperatures", "GPU temperature", SensorKind.Celsius, false, reason),
            new SensorInfo("hw.disk.temperature", "Temperatures", "Drive temperatures", SensorKind.Celsius, false, reason),
            new SensorInfo("hw.cpu.power", "Power and fans", "CPU package power", SensorKind.Watts, false, reason),
            new SensorInfo("hw.board.fan", "Power and fans", "Board fans", SensorKind.Rpm, false, reason),
        };

        private static string MakeId(string identifier)
        {
            var sb = new StringBuilder("hw.");
            foreach (char c in identifier)
            {
                bool ok = (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || (c >= '0' && c <= '9') || c == '.' || c == '_';
                sb.Append(ok ? c : '_');
            }
            return sb.ToString();
        }

        private static bool IsGpu(HardwareType hw) =>
            hw == HardwareType.GpuNvidia || hw == HardwareType.GpuAmd || hw == HardwareType.GpuIntel;

        private static bool Kind(SensorType t, HardwareType hw, out SensorKind kind)
        {
            switch (t)
            {
                // The library reports GPU memory used, free, total and the D3D dedicated and shared usage as SmallData (MB).
                case SensorType.SmallData when IsGpu(hw): kind = SensorKind.Megabytes; return true;
                case SensorType.Temperature: kind = SensorKind.Celsius; return true;
                case SensorType.Clock: kind = SensorKind.Megahertz; return true;
                case SensorType.Power: kind = SensorKind.Watts; return true;
                case SensorType.Fan: kind = SensorKind.Rpm; return true;
                case SensorType.Voltage: kind = SensorKind.Volts; return true;
                default: kind = SensorKind.Percent; return false;
            }
        }

        private static string Category(SensorKind kind, HardwareType hw)
        {
            if (kind == SensorKind.Celsius) return "Temperatures";
            if (kind == SensorKind.Watts || kind == SensorKind.Rpm) return "Power and fans";
            if (kind == SensorKind.Megahertz && hw == HardwareType.Cpu) return "CPU";
            if ((kind == SensorKind.Megahertz || kind == SensorKind.Megabytes) && IsGpu(hw)) return "GPU";
            return "Other";
        }

        private void Collect(IHardware hw, List<SensorInfo> list)
        {
            foreach (ISensor s in hw.Sensors)
            {
                if (!Kind(s.SensorType, hw.HardwareType, out SensorKind kind)) continue;
                string id = MakeId(s.Identifier.ToString() ?? "");
                if (!Catalog.IdOk(id)) { SafeLog("E-CATALOG"); continue; }
                if (_map.ContainsKey(id)) continue;
                _map[id] = (hw, s);
                // The library names the GPU memory clock "GPU Memory", the same as its memory size and load; the suffix tells them apart.
                string name = hw.Name + " " + s.Name + (kind == SensorKind.Megahertz && IsGpu(hw.HardwareType) ? " clock" : "");
                list.Add(new SensorInfo(id, Category(kind, hw.HardwareType), name, kind, true, null));
            }
            foreach (IHardware sub in hw.SubHardware) Collect(sub, list);
        }

        public IReadOnlyList<SensorInfo> Probe()
        {
            lock (_lock)
            {
                CloseComputer();
                _map.Clear();
                if (!_elevated) return Placeholders("Not running as administrator");
                try
                {
                    var c = new Computer
                    {
                        IsCpuEnabled = true,
                        IsGpuEnabled = true,
                        IsMotherboardEnabled = true,
                        IsStorageEnabled = true,
                        IsControllerEnabled = true,
                    };
                    c.Open();
                    _computer = c;
                    var list = new List<SensorInfo>();
                    foreach (IHardware hw in c.Hardware)
                    {
                        hw.Update();
                        Collect(hw, list);
                    }
                    return list.Count > 0 ? list : Placeholders("No sensors found on this computer");
                }
                catch (Exception)
                {
                    SafeLog("E-CATALOG");
                    CloseComputer();
                    _map.Clear();
                    return Placeholders("The sensor driver could not start");
                }
            }
        }

        public IReadOnlyDictionary<string, double?> Read(IReadOnlyCollection<string> ids)
        {
            var result = new Dictionary<string, double?>();
            foreach (string id in ids) result[id] = null;
            lock (_lock)
            {
                if (_computer == null) return result;
                var updated = new HashSet<IHardware>();
                foreach (string id in ids)
                {
                    if (!_map.TryGetValue(id, out var entry)) continue;
                    try
                    {
                        if (updated.Add(entry.Hw)) entry.Hw.Update();
                        float? v = entry.Sensor.Value;
                        result[id] = v.HasValue && float.IsFinite(v.Value) ? v.Value : (double?)null;
                    }
                    catch (Exception)
                    {
                        SafeLog("E-SENSOR");
                    }
                }
            }
            return result;
        }

        private void CloseComputer()
        {
            try { _computer?.Close(); }
            catch (Exception) { /* closing never throws to the caller */ }
            _computer = null;
        }

        public void Dispose()
        {
            lock (_lock) CloseComputer();
        }
    }
}
