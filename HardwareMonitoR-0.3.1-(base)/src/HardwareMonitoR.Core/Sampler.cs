using System.Net;

namespace HardwareMonitoR.Core;

public record InterfaceInfo(int Index, bool IsUp, bool IsLoopback, bool IsTunnel, bool IsWireless, bool IsEthernet,
    IPAddress? Gateway, IReadOnlyList<IPAddress> Addresses, long BytesIn, long BytesOut);

public interface IInterfaceSource
{
    IReadOnlyList<InterfaceInfo> List();
}

public static class InterfacePicker
{
    public static InterfaceInfo? Pick(IReadOnlyList<InterfaceInfo> all)
    {
        InterfaceInfo? best = null;
        int bestClass = int.MaxValue;
        foreach (var i in all)
        {
            if (!i.IsUp || i.IsLoopback || i.IsTunnel || i.Gateway == null) continue;
            int cls = i.IsWireless ? 0 : i.IsEthernet ? 1 : 2;
            if (best == null || cls < bestClass || (cls == bestClass && i.Index < best.Index))
            {
                best = i;
                bestClass = cls;
            }
        }
        return best;
    }
}

public readonly record struct Rates(double Down, double Up);

public class ThroughputSampler
{
    private bool _has;
    private int _ifIndex;
    private long _in, _out;
    private double _time;

    public Rates? Update(int ifIndex, long bytesIn, long bytesOut, double nowSec)
    {
        if (!_has || ifIndex != _ifIndex)
        {
            Store(ifIndex, bytesIn, bytesOut, nowSec);
            return null;
        }
        double dt = nowSec - _time;
        long pIn = _in, pOut = _out;
        Store(ifIndex, bytesIn, bytesOut, nowSec);
        if (dt <= 0 || dt > 8 || bytesIn < pIn || bytesOut < pOut) return null;
        return new Rates((bytesIn - pIn) / dt, (bytesOut - pOut) / dt);
    }

    private void Store(int ifIndex, long bytesIn, long bytesOut, double nowSec)
    {
        _has = true;
        _ifIndex = ifIndex;
        _in = bytesIn;
        _out = bytesOut;
        _time = nowSec;
    }

    public void Reset() => _has = false;
}
