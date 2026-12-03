using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Majik.Client.Session.Online;

/// <summary>An address a host can share, with what it is.</summary>
public sealed record HostAddress(string Address, string Label);

/// <summary>This computer's addresses a friend might reach: Tailscale and ZeroTier first (they
/// work across the internet with no router setup), then the local network. Nothing is looked up
/// outside the computer.</summary>
public static class LocalAddresses
{
    public const string Tailscale = "Tailscale";
    public const string ZeroTier = "ZeroTier";
    public const string LocalNetwork = "Local network";

    public static IReadOnlyList<HostAddress> Find()
    {
        var found = new List<(IPAddress, string, string)>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up || nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                foreach (var u in nic.GetIPProperties().UnicastAddresses) found.Add((u.Address, nic.Name, nic.Description));
            }
        }
        catch (NetworkInformationException)
        {
        }
        return Order(found);
    }

    /// <summary>Labels and orders candidate addresses (pure, for tests).</summary>
    public static IReadOnlyList<HostAddress> Order(IEnumerable<(IPAddress Address, string Name, string Description)> candidates)
    {
        var list = new List<(int Rank, HostAddress Host)>();
        foreach (var (ip, name, description) in candidates)
        {
            if (IPAddress.IsLoopback(ip)) continue;
            if (ip.AddressFamily == AddressFamily.InterNetworkV6 && (ip.IsIPv6LinkLocal || ip.IsIPv6Multicast)) continue;
            if (ip.AddressFamily == AddressFamily.InterNetwork && ip.GetAddressBytes() is [169, 254, ..]) continue;
            var label = IsTailscale(ip, name, description) ? Tailscale
                : description.Contains("ZeroTier", StringComparison.OrdinalIgnoreCase) || name.Contains("ZeroTier", StringComparison.OrdinalIgnoreCase) ? ZeroTier
                : LocalNetwork;
            var rank = (label == Tailscale ? 0 : label == ZeroTier ? 2 : 4) + (ip.AddressFamily == AddressFamily.InterNetwork ? 0 : 1);
            list.Add((rank, new HostAddress(ip.ToString(), label)));
        }
        return list.OrderBy(x => x.Rank).Select(x => x.Host).DistinctBy(h => h.Address).ToList();
    }

    private static bool IsTailscale(IPAddress ip, string name, string description)
    {
        if (name.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) || description.Contains("Tailscale", StringComparison.OrdinalIgnoreCase)) return true;
        // 100.64.0.0/10, the shared address space Tailscale uses.
        return ip.AddressFamily == AddressFamily.InterNetwork && ip.GetAddressBytes() is [100, var b, ..] && b is >= 64 and <= 127;
    }
}
