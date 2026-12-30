using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace Umbrapen.Attack;

/// <summary>
/// The only addresses this program ever sends to, and the check that it is in its own containers. They are constants from
/// 198.18.0.0/15, which RFC 2544 sets aside for tests of network devices: no home and no server on the internet has them.
/// No command takes an address, so nothing here can be pointed at another target.
/// </summary>
internal static class TestNetwork
{
    public const int Port = 40001;

    /// <summary>The PC's second listener, which is given the outside device's subnet as its own (control 2).</summary>
    public const int ControlPort = 40002;

    /// <summary>The router's own port, behind which it hides the sender.</summary>
    public const int RelayPort = 40003;

    /// <summary>An Umbrapen of its own on the same PC, whose 10 minutes pass in half a minute.</summary>
    public const int TimedPort = 40004;

    /// <summary>Another one, whose look at the network takes too long once.</summary>
    public const int SlowPort = 40005;

    /// <summary>One that shows an iPad made-up pictures. The rows about <c>/mirror</c> have ports of their own.</summary>
    public const int MirrorPort = 40006;

    /// <summary>The same, for others behind the iPad's own address.</summary>
    public const int MirrorOwnPort = 40007;

    /// <summary>The same, whose look at the network takes too long once.</summary>
    public const int MirrorSlowPort = 40008;

    /// <summary>The same, on a fast clock, for an iPad that is left alone.</summary>
    public const int MirrorTimedPort = 40009;

    public const int PrefixBits = 24;

    public static readonly IPAddress Pc = IPAddress.Parse("198.18.1.10");
    public static readonly IPAddress RouterAtHome = IPAddress.Parse("198.18.1.2");
    public static readonly IPAddress IPad = IPAddress.Parse("198.18.1.20");
    public static readonly IPAddress Stranger = IPAddress.Parse("198.18.1.40");
    public static readonly IPAddress Stranger2 = IPAddress.Parse("198.18.1.41");
    public static readonly IPAddress Stranger3 = IPAddress.Parse("198.18.1.42");
    public static readonly IPAddress RouterOutside = IPAddress.Parse("198.18.2.2");
    public static readonly IPAddress Outside = IPAddress.Parse("198.18.2.30");
    public static readonly IPAddress PcSecond = IPAddress.Parse("198.18.3.10");
    public static readonly IPAddress Second = IPAddress.Parse("198.18.3.50");

    // Where a way out would lead: the internet (documentation addresses, RFC 5737 and 3849), Docker's and WSL's hosts, and
    // the ranges of home networks. Nothing is sent there: connecting a UDP socket only looks for a route.
    private static readonly string[] Elsewhere =
        ["192.0.2.1", "10.0.0.1", "172.17.0.1", "172.31.255.254", "192.168.0.1", "192.168.65.254", "2001:db8::1"];

    /// <summary>The devices on the iPad's own network, by the names of their containers.</summary>
    public static IPAddress AtHome(string role) => role switch
    {
        "ipad" => IPad,
        "stranger" => Stranger,
        "stranger2" => Stranger2,
        "stranger3" => Stranger3,
        _ => throw new ArgumentException("No such device at home.", nameof(role)),
    };

    /// <summary>Which of the PC's ports a step is about, by its name.</summary>
    public static int PortOf(string what)
    {
        return Has("mirror-own") ? MirrorOwnPort
            : Has("mirror-slow") ? MirrorSlowPort
            : Has("mirror-timed") ? MirrorTimedPort
            : Has("mirror") ? MirrorPort
            : Has("timed") ? TimedPort
            : Port;

        bool Has(string part) => what.Contains(part, StringComparison.Ordinal);
    }

    /// <summary>Whether an address lies in one of the test's three networks.</summary>
    public static bool Contains(IPAddress address) =>
        address.AddressFamily == AddressFamily.InterNetwork && address.GetAddressBytes() is [198, 18, >= 1 and <= 3, _];

    /// <summary>
    /// Whether a line of Linux' /proc/net/route stays inside the test's networks: one of the three, whole or in part, and
    /// by a router that is in them.
    /// </summary>
    public static bool IsOwnRoute(string line)
    {
        var fields = line.Split('\t', StringSplitOptions.TrimEntries);
        return fields.Length > 7 && TryAddress(fields[1], out var to) && TryAddress(fields[2], out var router)
            && TryAddress(fields[7], out var mask) && Contains(to)
            && (router.Equals(IPAddress.Any) || Contains(router)) && mask.GetAddressBytes() is [255, 255, 255, _];
    }

    /// <summary>
    /// Stops the program unless it is in a container that has <paramref name="own"/>, has no address and no route outside
    /// the test's networks, and would send only to <paramref name="targets"/> inside them.
    /// </summary>
    /// <exception cref="InvalidOperationException">Something doesn't fit. Nothing has been sent.</exception>
    public static void Check(IPAddress own, params IPAddress[] targets)
    {
        Demand(OperatingSystem.IsLinux() && File.Exists("/.dockerenv"), "This runs in the test's containers only.");
        Demand(Array.TrueForAll(targets, Contains), "A target is outside the test's networks.");

        var addresses = NetworkInterface.GetAllNetworkInterfaces()
            .SelectMany(adapter => adapter.GetIPProperties().UnicastAddresses)
            .Select(unicast => unicast.Address)
            .Where(address => !IPAddress.IsLoopback(address))
            .ToList();
        Demand(addresses.Contains(own), "This container has another role.");
        Demand(addresses.TrueForAll(Contains), "This container is on a network that isn't the test's.");
        Demand(
            File.ReadLines("/proc/net/route").Skip(1).All(IsOwnRoute), "This container has a route out of the test.");
        foreach (var address in Elsewhere)
            Demand(!HasRoute(IPAddress.Parse(address)), "This container has a way out.");
    }

    private static void Demand(bool isTrue, string otherwise)
    {
        if (!isTrue)
            throw new InvalidOperationException(otherwise + " Stopped before anything was sent.");
    }

    private static bool HasRoute(IPAddress address)
    {
        try
        {
            using var socket = new Socket(address.AddressFamily, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(address, 9);
            return true;
        }
        catch (SocketException none) when (none.SocketErrorCode
            is SocketError.NetworkUnreachable or SocketError.HostUnreachable or SocketError.AddressNotAvailable
                or SocketError.AddressFamilyNotSupported)
        {
            return false;
        }
    }

    // Linux writes the number as this processor stores it.
    private static bool TryAddress(string hex, out IPAddress address)
    {
        address = IPAddress.None;
        if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var number))
            return false;
        Span<byte> bytes = stackalloc byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(bytes, number);
        address = new IPAddress(bytes);
        return true;
    }
}
