using System.Net;

namespace HardwareMonitoR.Core;

public record ConnectionInfo(IPEndPoint Local, IPEndPoint Remote, bool IsEstablished);

public interface IConnectionSource
{
    IReadOnlyList<ConnectionInfo> List();
}

public static class AddressFilter
{
    public static bool IsPublicUnicast(IPAddress a)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        if (IPAddress.Any.Equals(a) || IPAddress.IPv6Any.Equals(a)) return false;
        if (IPAddress.IsLoopback(a)) return false;
        byte[] b = a.GetAddressBytes();
        if (b.Length == 4)
        {
            if (b[0] == 0) return false;
            if (b[0] == 255 && b[1] == 255 && b[2] == 255 && b[3] == 255) return false;
            if (b[0] >= 224 && b[0] <= 239) return false;
            if (b[0] == 169 && b[1] == 254) return false;
            if (b[0] == 10) return false;
            if (b[0] == 172 && b[1] >= 16 && b[1] <= 31) return false;
            if (b[0] == 192 && b[1] == 168) return false;
            if (b[0] == 100 && (b[1] & 0xC0) == 64) return false;
            return true;
        }
        if (b.Length == 16)
        {
            if (b[0] == 0xFF) return false;
            if (b[0] == 0xFE && (b[1] & 0xC0) == 0x80) return false;
            if ((b[0] & 0xFE) == 0xFC) return false;
            return true;
        }
        return false;
    }
}

public class TargetSelector
{
    private sealed class Tracked
    {
        public Tracked(IPEndPoint ep, long first) { Endpoint = ep; FirstScan = first; }
        public IPEndPoint Endpoint { get; }
        public long FirstScan { get; }
        public int Absent { get; set; }
    }

    private readonly List<Tracked> _tracked = new();
    private long _scan;
    private IPEndPoint? _current;

    public IPEndPoint? Update(IReadOnlyList<ConnectionInfo> table, IReadOnlyList<IPAddress> localAddresses, Func<IPEndPoint, bool> isRejected)
    {
        _scan++;
        var candidates = new List<IPEndPoint>();
        foreach (var c in table)
        {
            if (!c.IsEstablished) continue;
            if (!localAddresses.Any(l => l.Equals(c.Local.Address))) continue;
            if (!AddressFilter.IsPublicUnicast(c.Remote.Address)) continue;
            if (isRejected(c.Remote)) continue;
            if (!candidates.Contains(c.Remote)) candidates.Add(c.Remote);
        }

        foreach (var t in _tracked)
            t.Absent = candidates.Contains(t.Endpoint) ? 0 : t.Absent + 1;
        _tracked.RemoveAll(t => t.Absent >= 5);
        foreach (var ep in candidates)
            if (!_tracked.Any(t => t.Endpoint.Equals(ep)))
                _tracked.Add(new Tracked(ep, _scan));

        if (_current != null && _tracked.Any(t => t.Endpoint.Equals(_current)) && !isRejected(_current))
            return _current;

        Tracked? best = null;
        foreach (var t in _tracked)
        {
            if (t.Absent != 0) continue;
            if (best == null || t.FirstScan < best.FirstScan) best = t;
        }
        _current = best?.Endpoint;
        return _current;
    }
}
