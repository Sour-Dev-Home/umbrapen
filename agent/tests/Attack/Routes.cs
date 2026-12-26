using System.Buffers.Binary;
using System.ComponentModel;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace Umbrapen.Attack;

/// <summary>
/// Adds one of the test's own routes inside a container, because the image has no program for it. Needs NET_ADMIN, which
/// only the containers that call it have.
/// </summary>
internal static partial class Routes
{
    private const nuint AddRoute = 0x890B; // SIOCADDRT, linux/sockios.h

    // struct rtentry, linux/route.h, on a 64-bit processor.
    private const int EntryBytes = 120;
    private const int DestinationAt = 8;
    private const int RouterAt = 24;
    private const int MaskAt = 40;
    private const int FlagsAt = 56;
    private const ushort UpByRouter = 0x0001 | 0x0002; // RTF_UP and RTF_GATEWAY

    /// <summary>The PC finds the outside device by the router, and the other two find the PC.</summary>
    /// <exception cref="ArgumentException">No such container.</exception>
    public static void AddFor(string role)
    {
        switch (role)
        {
            case "pc":
                Add("198.18.2.0", TestNetwork.RouterAtHome);
                break;
            case "outside":
                Add("198.18.1.0", TestNetwork.RouterOutside);
                break;
            case "second":
                Add("198.18.1.0", TestNetwork.PcSecond);
                break;
            default:
                throw new ArgumentException("No route for this container.", nameof(role));
        }
    }

    private static void Add(string network, IPAddress router)
    {
        var entry = new byte[EntryBytes];
        Write(entry.AsSpan(DestinationAt), IPAddress.Parse(network));
        Write(entry.AsSpan(RouterAt), router);
        Write(entry.AsSpan(MaskAt), IPAddress.Parse("255.255.255.0"));
        BinaryPrimitives.WriteUInt16LittleEndian(entry.AsSpan(FlagsAt), UpByRouter);
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
        if (Control((int)socket.Handle, AddRoute, entry) != 0)
            throw new Win32Exception(Marshal.GetLastPInvokeError());
    }

    // struct sockaddr_in: the family, the port and the address.
    private static void Write(Span<byte> socketAddress, IPAddress address)
    {
        const ushort Internet = 2; // AF_INET
        BinaryPrimitives.WriteUInt16LittleEndian(socketAddress, Internet);
        address.TryWriteBytes(socketAddress[4..], out _);
    }

    [LibraryImport("libc", EntryPoint = "ioctl", SetLastError = true)]
    private static partial int Control(int file, nuint request, byte[] entry);
}
