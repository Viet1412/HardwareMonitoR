using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using HardwareMonitoR.Core;

namespace HardwareMonitoR.App.Platform
{
    public sealed class SystemClock : IClock
    {
        public double NowSeconds => Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
    }

    public sealed class SystemInterfaces : IInterfaceSource
    {
        public IReadOnlyList<InterfaceInfo> List()
        {
            var result = new List<InterfaceInfo>();
            try
            {
                foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
                {
                    try
                    {
                        var props = ni.GetIPProperties();
                        int index;
                        try { index = props.GetIPv4Properties().Index; }
                        catch (Exception)
                        {
                            try { index = props.GetIPv6Properties().Index; }
                            catch (Exception) { continue; }
                        }
                        IPAddress? gateway = props.GatewayAddresses
                            .Select(g => g.Address)
                            .FirstOrDefault(a => a.AddressFamily == System.Net.Sockets.AddressFamily.InterNetwork
                                && !IPAddress.Any.Equals(a));
                        var stats = ni.GetIPStatistics();
                        var nt = ni.NetworkInterfaceType;
                        result.Add(new InterfaceInfo(
                            index,
                            ni.OperationalStatus == OperationalStatus.Up,
                            nt == NetworkInterfaceType.Loopback,
                            nt == NetworkInterfaceType.Tunnel,
                            nt == NetworkInterfaceType.Wireless80211,
                            nt == NetworkInterfaceType.Ethernet || nt == NetworkInterfaceType.FastEthernetT
                                || nt == NetworkInterfaceType.FastEthernetFx || nt == NetworkInterfaceType.GigabitEthernet,
                            gateway,
                            props.UnicastAddresses.Select(u => u.Address).ToList(),
                            stats.BytesReceived,
                            stats.BytesSent));
                    }
                    catch (Exception)
                    {
                        // skip this adapter
                    }
                }
            }
            catch (Exception)
            {
                return new List<InterfaceInfo>();
            }
            return result;
        }
    }

    public sealed class SystemConnections : IConnectionSource
    {
        public IReadOnlyList<ConnectionInfo> List()
        {
            try
            {
                return IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpConnections()
                    .Select(c => new ConnectionInfo(c.LocalEndPoint, c.RemoteEndPoint, c.State == TcpState.Established))
                    .ToList();
            }
            catch (Exception)
            {
                return new List<ConnectionInfo>();
            }
        }
    }

    public static class Displays
    {
        private static double Scale()
        {
            uint dpi = 96;
            try { dpi = NativeMethods.GetDpiForSystem(); } catch (Exception) { /* default */ }
            return dpi == 0 ? 1.0 : dpi / 96.0;
        }

        private static RectD ToDip(System.Drawing.Rectangle r)
        {
            double s = Scale();
            return new RectD(r.Left / s, r.Top / s, r.Width / s, r.Height / s);
        }

        public static RectD Primary()
        {
            var screen = System.Windows.Forms.Screen.PrimaryScreen;
            return screen != null ? ToDip(screen.WorkingArea) : new RectD(0, 0, 1920, 1040);
        }

        public static IReadOnlyList<RectD> All()
        {
            var list = System.Windows.Forms.Screen.AllScreens.Select(s => ToDip(s.WorkingArea)).ToList();
            if (list.Count == 0) list.Add(Primary());
            return list;
        }
    }
}
