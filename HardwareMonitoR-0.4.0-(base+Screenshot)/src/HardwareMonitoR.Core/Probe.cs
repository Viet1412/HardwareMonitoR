using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace HardwareMonitoR.Core;

public record ProbeTarget(IPAddress Address, int Port);

public readonly record struct ProbeResult(bool Ok, double RttMs);

public interface IProber
{
    ProbeResult Probe(ProbeTarget t, int timeoutMs);
}

public class TcpConnectProber : IProber
{
    public ProbeResult Probe(ProbeTarget t, int timeoutMs)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var socket = new Socket(t.Address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
            using var cts = new CancellationTokenSource(timeoutMs);
            socket.ConnectAsync(new IPEndPoint(t.Address, t.Port), cts.Token).AsTask().GetAwaiter().GetResult();
            sw.Stop();
            return new ProbeResult(true, sw.Elapsed.TotalMilliseconds);
        }
        catch (Exception)
        {
            return new ProbeResult(false, 0);
        }
    }
}

public class IcmpProber : IProber
{
    public ProbeResult Probe(ProbeTarget t, int timeoutMs)
    {
        try
        {
            using var ping = new Ping();
            var reply = ping.Send(t.Address, timeoutMs);
            if (reply.Status == IPStatus.Success) return new ProbeResult(true, reply.RoundtripTime);
            return new ProbeResult(false, 0);
        }
        catch (Exception)
        {
            return new ProbeResult(false, 0);
        }
    }
}

public class SystemProber : IProber
{
    private readonly IcmpProber _icmp = new();
    private readonly TcpConnectProber _tcp = new();

    public ProbeResult Probe(ProbeTarget t, int timeoutMs) =>
        t.Port == 0 ? _icmp.Probe(t, timeoutMs) : _tcp.Probe(t, timeoutMs);
}

public class ProbeController
{
    public const int RejectAfterLosses = 10;
    public const double RejectSeconds = 600;

    private ProbeTarget? _previous;
    private ProbeTarget? _lossTarget;
    private int _losses;
    private readonly Dictionary<IPEndPoint, double> _rejectUntil = new();

    public bool Changed { get; private set; }

    public ProbeTarget Choose(IPEndPoint? candidate, string pingSource, IPAddress icmpTarget, double nowSec)
    {
        ProbeTarget chosen = pingSource == "active" && candidate != null && !IsRejected(candidate, nowSec)
            ? new ProbeTarget(candidate.Address, candidate.Port)
            : new ProbeTarget(icmpTarget, 0);
        Changed = !chosen.Equals(_previous);
        _previous = chosen;
        return chosen;
    }

    public bool Report(ProbeTarget t, ProbeResult r, double nowSec)
    {
        if (t.Port <= 0) return false;
        if (!t.Equals(_lossTarget))
        {
            _lossTarget = t;
            _losses = 0;
        }
        if (r.Ok)
        {
            _losses = 0;
            return false;
        }
        _losses++;
        if (_losses >= RejectAfterLosses)
        {
            _losses = 0;
            _rejectUntil[new IPEndPoint(t.Address, t.Port)] = nowSec + RejectSeconds;
            return true;
        }
        return false;
    }

    public bool IsRejected(IPEndPoint e, double nowSec) =>
        _rejectUntil.TryGetValue(e, out double until) && nowSec < until;
}
