using System.Net;

namespace HardwareMonitoR.Core;

public interface IClock
{
    double NowSeconds { get; }
}

public record EngineConfig(string PingSource, string IcmpTarget);

public record Snapshot(double? DownBps, double? UpBps, double? PingMs, bool HasInterface);

public class MeterEngine
{
    private const int ProbeTimeoutMs = 1000;
    private readonly IClock _clock;
    private readonly IInterfaceSource _ifaces;
    private readonly IConnectionSource _conns;
    private readonly IProber _prober;
    private readonly Func<EngineConfig> _config;
    private readonly Action<string> _log;

    private readonly ThroughputSampler _sampler = new();
    private readonly TargetSelector _selector = new();
    private readonly ProbeController _controller = new();

    private InterfaceInfo? _active;
    private double _lastPick = double.NegativeInfinity;
    private double _lastScan = double.NegativeInfinity;
    private bool _forceScan;
    private IPEndPoint? _candidate;
    private bool _hasProbed;
    private double _lastProbe;
    private ProbeResult? _lastResult;
    private Snapshot _last = new(null, null, null, false);

    public MeterEngine(IClock clock, IInterfaceSource ifaces, IConnectionSource conns, IProber prober,
        Func<EngineConfig> config, Action<string> log)
    {
        _clock = clock;
        _ifaces = ifaces;
        _conns = conns;
        _prober = prober;
        _config = config;
        _log = log;
    }

    public Snapshot Tick()
    {
        try
        {
            _last = TickCore();
            return _last;
        }
        catch (Exception)
        {
            SafeLog("E-TICK");
            return _last;
        }
    }

    private void SafeLog(string code)
    {
        try { _log(code); }
        catch (Exception) { /* logging must never break the engine */ }
    }

    private static bool Eligible(InterfaceInfo i) => i.IsUp && !i.IsLoopback && !i.IsTunnel && i.Gateway != null;

    private TickState PickInterface(double now)
    {
        IReadOnlyList<InterfaceInfo> list;
        try { list = _ifaces.List(); }
        catch (Exception)
        {
            SafeLog("E-COUNTER");
            list = Array.Empty<InterfaceInfo>();
        }

        InterfaceInfo? cur = null;
        if (_active != null)
        {
            cur = list.FirstOrDefault(i => i.Index == _active.Index);
            if (cur != null && !Eligible(cur)) cur = null;
        }
        if (cur == null || now - _lastPick >= 5)
        {
            var picked = InterfacePicker.Pick(list);
            _lastPick = now;
            cur = picked;
        }
        _active = cur;
        return new TickState(cur);
    }

    private readonly record struct TickState(InterfaceInfo? Active);

    private Snapshot TickCore()
    {
        double now = _clock.NowSeconds;
        var active = PickInterface(now).Active;

        if (active == null)
        {
            _sampler.Reset();
            return new Snapshot(null, null, null, false);
        }

        Rates? rates = _sampler.Update(active.Index, active.BytesIn, active.BytesOut, now);

        if (_forceScan || now - _lastScan >= 2)
        {
            _forceScan = false;
            _lastScan = now;
            IReadOnlyList<ConnectionInfo> table;
            try { table = _conns.List(); }
            catch (Exception)
            {
                SafeLog("E-CONN");
                table = Array.Empty<ConnectionInfo>();
            }
            _candidate = _selector.Update(table, active.Addresses, e => _controller.IsRejected(e, now));
        }

        var cfg = _config();
        IPAddress icmp = IPAddress.TryParse(cfg.IcmpTarget, out var parsed) && SettingsStore.IsIpLiteral(cfg.IcmpTarget)
            ? parsed
            : IPAddress.Parse("1.1.1.1");
        var target = _controller.Choose(_candidate, cfg.PingSource, icmp, now);
        if (_controller.Changed) _lastResult = null;

        if (!_hasProbed || now - _lastProbe >= 0.95)
        {
            _hasProbed = true;
            _lastProbe = now;
            var (tr, tErr) = SafeProbe(target);
            if (tErr) SafeLog("E-PROBE");
            _lastResult = tr;
            if (_controller.Report(target, tr, now)) _forceScan = true;
        }

        double? pingMs = _lastResult is { Ok: true } lr ? lr.RttMs : null;
        return new Snapshot(rates?.Down, rates?.Up, pingMs, true);
    }

    private (ProbeResult R, bool Err) SafeProbe(ProbeTarget t)
    {
        try { return (_prober.Probe(t, ProbeTimeoutMs), false); }
        catch (Exception) { return (new ProbeResult(false, 0), true); }
    }
}
