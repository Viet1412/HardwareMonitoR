using System.Net;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.Tests;

public class CollectorTests
{
    private sealed class FakeSource : ISensorSource
    {
        private readonly string[] _ids;
        public bool ThrowOnRead, ThrowOnProbe;
        public List<IReadOnlyCollection<string>> Requested { get; } = new();
        public double Value = 1;
        public FakeSource(params string[] ids) => _ids = ids;
        public IReadOnlyList<SensorInfo> Probe()
        {
            if (ThrowOnProbe) throw new InvalidOperationException("probe");
            return _ids.Select(i => new SensorInfo(i, "Other", i, SensorKind.Percent, true, null)).ToList();
        }
        public IReadOnlyDictionary<string, double?> Read(IReadOnlyCollection<string> ids)
        {
            Requested.Add(ids.ToList());
            if (ThrowOnRead) throw new InvalidOperationException("secret detail that must not be logged");
            return ids.ToDictionary(i => i, i => (double?)Value);
        }
    }

    private sealed class FakeClock : IClock
    {
        public double Now;
        public double NowSeconds => Now;
    }

    private sealed class FakeIfaces : IInterfaceSource
    {
        public List<InterfaceInfo> List_ = new();
        public long In, Out;
        public IReadOnlyList<InterfaceInfo> List() =>
            List_.Select(i => i with { BytesIn = In, BytesOut = Out }).ToList();
    }

    private sealed class NoConns : IConnectionSource
    {
        public IReadOnlyList<ConnectionInfo> List() => new List<ConnectionInfo>();
    }

    private sealed class FakeProber : IProber
    {
        public bool Throw;
        public ProbeResult Probe(ProbeTarget t, int timeoutMs)
        {
            if (Throw) throw new InvalidOperationException("probe failed");
            return new ProbeResult(true, 24);
        }
    }

    private static DateTime Stamp(ref int n) => new DateTime(2026, 1, 2, 10, 0, 0).AddMilliseconds(500 * n++);

    private static SeriesStore Store(int capacity = 3000)
    {
        int n = 0;
        return new SeriesStore(capacity, () => new DateTime(2026, 1, 2, 10, 0, 0).AddMilliseconds(500 * n++));
    }

    private static (MeterEngine Engine, FakeIfaces Ifaces, FakeClock Clock, List<string> Log) NewEngine(FakeProber? prober = null, bool withInterface = true)
    {
        var ifaces = new FakeIfaces();
        if (withInterface)
            ifaces.List_.Add(new InterfaceInfo(1, true, false, false, false, true, IPAddress.Parse("192.168.1.1"),
                new List<IPAddress> { IPAddress.Parse("192.168.1.5") }, 0, 0));
        var clock = new FakeClock();
        var log = new List<string>();
        var engine = new MeterEngine(clock, ifaces, new NoConns(), prober ?? new FakeProber(),
            () => new EngineConfig("icmp", "1.1.1.1"), log.Add);
        return (engine, ifaces, clock, log);
    }

    private static Collector NewCollector(ISensorSource src, List<string> log, out SensorHub hub, out SeriesStore store, out EngineSensors net)
    {
        net = new EngineSensors();
        hub = new SensorHub(new ISensorSource[] { net, src }, log.Add);
        hub.Rescan();
        store = Store();
        var (engine, _, _, _) = NewEngine();
        return new Collector(hub, engine, net, store);
    }

    [Test]
    public void R006_Times()
    {
        var store = Store();
        for (int i = 0; i < 3; i++) store.Append(new Dictionary<string, double?>());
        var t = store.Times(3);
        Assert.Equal(3, t.Count);
        Assert.True(t[0] < t[1] && t[1] < t[2], "in order");
        Assert.Equal(new DateTime(2026, 1, 2, 10, 0, 0), t[0]);
        Assert.Equal(new DateTime(2026, 1, 2, 10, 0, 1), t[2]);
        Assert.Equal(2, store.Times(2).Count);
        Assert.Equal(new DateTime(2026, 1, 2, 10, 0, 0, 500), store.Times(2)[0]);
    }

    [Test]
    public void N003_Capacity()
    {
        var store = Store();
        var v = new Dictionary<string, double?> { ["a"] = 1 };
        for (int i = 0; i < 10000; i++) store.Append(v);
        Assert.Equal(3000, store.Count);
        Assert.Equal(3000, store.Values("a", 5000).Count);
        Assert.Equal(3000, store.Times(5000).Count);
    }

    [Test]
    public void N003_Backfill()
    {
        var store = Store();
        store.Append(new Dictionary<string, double?> { ["a"] = 1 });
        store.Append(new Dictionary<string, double?> { ["a"] = 2 });
        store.Append(new Dictionary<string, double?> { ["a"] = 3, ["b"] = 7 });
        var b = store.Values("b", 3);
        Assert.SeqEqual(new double?[] { null, null, 7 }, b);
        Assert.SeqEqual(new double?[] { null, null, null }, store.Values("nope", 3));
        store.Retain(new[] { "a" });
        Assert.SeqEqual(new double?[] { null, null, null }, store.Values("b", 3));
        // an id that disappears from a round reads null for that round, even after the ring wrapped
        var small = Store(2);
        small.Append(new Dictionary<string, double?> { ["a"] = 1 });
        small.Append(new Dictionary<string, double?> { ["a"] = 2 });
        small.Append(new Dictionary<string, double?>());
        Assert.SeqEqual(new double?[] { 2, null }, small.Values("a", 2));
    }

    [Test]
    public void N003_UnusedNotRead()
    {
        var src = new FakeSource("a", "b", "c");
        var log = new List<string>();
        var c = NewCollector(src, log, out _, out _, out _);
        c.Tick(new[] { "a" }, false);
        Assert.Equal(1, src.Requested.Count);
        Assert.SeqEqual(new[] { "a" }, src.Requested[0]);
        c.Tick(Array.Empty<string>(), false);
        Assert.Equal(1, src.Requested.Count);
    }

    [Test]
    public void S008_ThrowingSource()
    {
        var bad = new FakeSource("a") { ThrowOnRead = true };
        var good = new FakeSource("b");
        var log = new List<string>();
        var net = new EngineSensors();
        var hub = new SensorHub(new ISensorSource[] { net, bad, good }, log.Add);
        hub.Rescan();
        var (engine, _, _, _) = NewEngine();
        var store = Store();
        var c = new Collector(hub, engine, net, store);
        c.Tick(new[] { "a", "b" }, false);
        Assert.SeqEqual(new[] { "E-SENSOR" }, log);
        Assert.SeqEqual(new double?[] { null }, store.Values("a", 1));
        Assert.SeqEqual(new double?[] { 1 }, store.Values("b", 1));
        Assert.Equal(1, good.Requested.Count);

        var badProbe = new FakeSource("x") { ThrowOnProbe = true };
        var okProbe = new FakeSource("y");
        var log2 = new List<string>();
        var hub2 = new SensorHub(new ISensorSource[] { badProbe, okProbe }, log2.Add);
        var cat = hub2.Rescan();
        Assert.SeqEqual(new[] { "E-CATALOG" }, log2);
        Assert.SeqEqual(new[] { "y" }, cat.Select(s => s.Id));
    }

    [Test]
    public void R002_EngineSensors()
    {
        var es = new EngineSensors();
        es.Update(new Snapshot(1000, 500, 24, true));
        var r = es.Read(new[] { "net.down", "net.up", "net.ping" });
        Assert.Near(1000, r["net.down"]!.Value);
        Assert.Near(500, r["net.up"]!.Value);
        Assert.Near(24, r["net.ping"]!.Value);
        es.Update(new Snapshot(1, 2, 3, false));
        Assert.Equal(null, es.Read(new[] { "net.down" })["net.down"]);
        Assert.Equal(3, es.Probe().Count);
        Assert.Equal(null, new EngineSensors().Read(new[] { "net.up" })["net.up"]);
    }

    [Test]
    public void R021_EngineRates()
    {
        var (engine, ifaces, clock, _) = NewEngine();
        clock.Now = 10.0;
        ifaces.In = 0;
        ifaces.Out = 0;
        engine.Tick();
        clock.Now = 11.0;
        ifaces.In = 1000;
        ifaces.Out = 500;
        var s = engine.Tick();
        Assert.True(s.HasInterface);
        Assert.Near(1000, s.DownBps!.Value, 1e-6);
        Assert.Near(500, s.UpBps!.Value, 1e-6);
        Assert.Near(24, s.PingMs!.Value);
    }

    [Test]
    public void R021_EngineNoInterface()
    {
        var (engine, _, clock, _) = NewEngine(withInterface: false);
        clock.Now = 5;
        var s = engine.Tick();
        Assert.True(!s.HasInterface);
        Assert.Equal(null, s.DownBps);
    }

    [Test]
    public void R021_EngineProbeError()
    {
        var (engine, _, clock, log) = NewEngine(new FakeProber { Throw = true });
        clock.Now = 5;
        var s = engine.Tick();
        Assert.True(log.Contains("E-PROBE"), "E-PROBE logged");
        Assert.True(s != null);
    }

    [Test]
    public void R002_Smoke()
    {
        var a = new FakeSource("a");
        var b = new FakeSource("b");
        var log = new List<string>();
        var net = new EngineSensors();
        var hub = new SensorHub(new ISensorSource[] { net, a, b }, log.Add);
        hub.Rescan();
        var (engine, _, clock, _) = NewEngine();
        var store = Store();
        var c = new Collector(hub, engine, net, store);
        for (int i = 0; i < 5; i++)
        {
            clock.Now = 10 + i;
            c.Tick(new[] { "a", "b", "net.ping" }, true);
        }
        Assert.Equal(5, store.Count);
        Assert.Equal(0, log.Count);
        Assert.SeqEqual(new double?[] { 1, 1, 1, 1, 1 }, store.Values("a", 5));
        Assert.Equal(5, store.Values("net.ping", 5).Count);
    }
}
