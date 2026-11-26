namespace HardwareMonitoR.Core;

// One shared timeline of the newest readings plus one value ring per sensor id, aligned to it.
public class SeriesStore
{
    private readonly int _capacity;
    private readonly Func<DateTime> _now;
    private readonly DateTime[] _times;
    private readonly Dictionary<string, double?[]> _rings = new();
    private readonly object _lock = new();
    private int _start;
    private int _count;

    public SeriesStore(int capacity, Func<DateTime> localNow)
    {
        if (capacity < 1) throw new ArgumentOutOfRangeException(nameof(capacity));
        _capacity = capacity;
        _now = localNow;
        _times = new DateTime[capacity];
    }

    public int Count
    {
        get { lock (_lock) return _count; }
    }

    // Stamps the local time once and stores one value (or null) per known id. An id seen first is
    // back-filled with nulls for the earlier rounds because its ring starts empty.
    public void Append(IReadOnlyDictionary<string, double?> values)
    {
        DateTime stamp = _now();
        lock (_lock)
        {
            int slot;
            if (_count < _capacity)
            {
                slot = (_start + _count) % _capacity;
                _count++;
            }
            else
            {
                slot = _start;
                _start = (_start + 1) % _capacity;
            }
            _times[slot] = stamp;
            foreach (var id in values.Keys)
                if (!_rings.ContainsKey(id)) _rings[id] = new double?[_capacity];
            foreach (var kv in _rings)
                kv.Value[slot] = values.TryGetValue(kv.Key, out double? v) && v.HasValue && double.IsFinite(v.Value) ? v : null;
        }
    }

    public IReadOnlyList<DateTime> Times(int n)
    {
        lock (_lock)
        {
            int take = Math.Max(0, Math.Min(n, _count));
            var result = new DateTime[take];
            for (int k = 0; k < take; k++) result[k] = _times[(_start + _count - take + k) % _capacity];
            return result;
        }
    }

    public IReadOnlyList<double?> Values(string id, int n)
    {
        lock (_lock)
        {
            int take = Math.Max(0, Math.Min(n, _count));
            var result = new double?[take];
            if (!_rings.TryGetValue(id, out var ring)) return result;
            for (int k = 0; k < take; k++) result[k] = ring[(_start + _count - take + k) % _capacity];
            return result;
        }
    }

    public void Retain(IReadOnlyCollection<string> ids)
    {
        lock (_lock)
        {
            var keep = new HashSet<string>(ids);
            foreach (string id in _rings.Keys.ToList())
                if (!keep.Contains(id)) _rings.Remove(id);
        }
    }
}

// Asks every source what it can read (Rescan) and reads only the sensors a line uses.
public class SensorHub
{
    private readonly IReadOnlyList<ISensorSource> _sources;
    private readonly Action<string> _log;
    private readonly Dictionary<string, ISensorSource> _owner = new();
    private readonly object _lock = new();

    public SensorHub(IReadOnlyList<ISensorSource> sources, Action<string> log)
    {
        _sources = sources;
        _log = log;
    }

    private void SafeLog(string code)
    {
        try { _log(code); }
        catch (Exception) { /* logging never breaks the hub */ }
    }

    public IReadOnlyList<SensorInfo> Rescan()
    {
        var all = new List<SensorInfo>();
        var owners = new Dictionary<string, ISensorSource>();
        foreach (var src in _sources)
        {
            IReadOnlyList<SensorInfo> found;
            try { found = src.Probe(); }
            catch (Exception)
            {
                SafeLog("E-CATALOG");
                continue;
            }
            foreach (var s in found)
            {
                if (owners.ContainsKey(s.Id)) continue;
                owners[s.Id] = src;
                all.Add(s);
            }
        }
        lock (_lock)
        {
            _owner.Clear();
            foreach (var kv in owners) _owner[kv.Key] = kv.Value;
        }
        return all;
    }

    public IReadOnlyDictionary<string, double?> Read(IReadOnlyCollection<string> ids)
    {
        var result = new Dictionary<string, double?>();
        var groups = new Dictionary<ISensorSource, List<string>>();
        lock (_lock)
        {
            foreach (string id in ids)
            {
                result[id] = null;
                if (_owner.TryGetValue(id, out var src))
                {
                    if (!groups.TryGetValue(src, out var list)) groups[src] = list = new List<string>();
                    list.Add(id);
                }
            }
        }
        foreach (var g in groups)
        {
            try
            {
                var values = g.Key.Read(g.Value);
                foreach (string id in g.Value)
                    if (values.TryGetValue(id, out double? v)) result[id] = v;
            }
            catch (Exception)
            {
                SafeLog("E-SENSOR");
            }
        }
        return result;
    }
}

// The network sensors come from the meter engine; the collector hands each new snapshot to this source.
public class EngineSensors : ISensorSource
{
    private readonly object _lock = new();
    private Snapshot? _last;

    public void Update(Snapshot s)
    {
        lock (_lock) _last = s;
    }

    public IReadOnlyList<SensorInfo> Probe() => new List<SensorInfo>
    {
        new("net.down", "Network", "Download", SensorKind.BytesPerSec, true, null),
        new("net.up", "Network", "Upload", SensorKind.BytesPerSec, true, null),
        new("net.ping", "Network", "Ping", SensorKind.Milliseconds, true, null),
    };

    public IReadOnlyDictionary<string, double?> Read(IReadOnlyCollection<string> ids)
    {
        Snapshot? s;
        lock (_lock) s = _last;
        var result = new Dictionary<string, double?>();
        foreach (string id in ids)
        {
            double? v = null;
            if (s != null && s.HasInterface)
            {
                if (id == "net.down") v = s.DownBps;
                else if (id == "net.up") v = s.UpBps;
                else if (id == "net.ping") v = s.PingMs;
            }
            result[id] = v;
        }
        return result;
    }
}

public class Collector
{
    private static readonly IReadOnlyDictionary<string, double?> NoValues = new Dictionary<string, double?>();
    private readonly SensorHub _hub;
    private readonly MeterEngine _engine;
    private readonly EngineSensors _net;
    private readonly SeriesStore _store;

    public Collector(SensorHub hub, MeterEngine engine, EngineSensors net, SeriesStore store)
    {
        _hub = hub;
        _engine = engine;
        _net = net;
        _store = store;
    }

    public SeriesStore Store => _store;

    // One round: the network engine only when something needs it, only the sensors in ids, one stored reading.
    public Snapshot? Tick(IReadOnlyCollection<string> ids, bool needNet)
    {
        Snapshot? snap = null;
        if (needNet)
        {
            snap = _engine.Tick();
            _net.Update(snap);
        }
        var values = ids.Count == 0 ? NoValues : _hub.Read(ids);
        _store.Append(values);
        _store.Retain(ids);
        return snap;
    }
}
