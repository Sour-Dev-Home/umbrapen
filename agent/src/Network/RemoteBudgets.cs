using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using Umbrapen.Core;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network;

/// <summary>
/// What each remote address has open and may still send before the server has accepted a packet from it, and what
/// everyone together may. It outlives connections, so reconnecting gives nothing back. Safe to use from several
/// threads.
/// </summary>
internal sealed class RemoteBudgets(IClock clock, ListenerLimits limits)
{
    /// <summary>Addresses remembered at once; far more than the connections that can be open.</summary>
    public const int MaxRemotes = 256;

    private readonly Lock _turn = new();
    private readonly Dictionary<UInt128, Remote> _remotes = [];
    private TokenBucket _all = new(limits.UnprovenBurstTotal, limits.UnprovenPerSecondTotal, clock.NowMicros);

    public int Remotes
    {
        get
        {
            lock (_turn)
                return _remotes.Count;
        }
    }

    /// <summary>False when the address has as many connections as it may.</summary>
    public bool TryConnect(IPAddress address)
    {
        lock (_turn)
        {
            if (Find(address) is not { } remote || remote.Connections >= limits.MaxConnectionsPerAddress)
                return false;
            remote.Connections++;
            return true;
        }
    }

    public void Disconnected(IPAddress address)
    {
        lock (_turn)
        {
            if (_remotes.TryGetValue(Group(address), out var remote))
                remote.Connections--;
        }
    }

    public bool TryOpenSocket(IPAddress address)
    {
        lock (_turn)
        {
            if (Find(address) is not { } remote || remote.Sockets >= limits.MaxWebSocketsPerAddress)
                return false;
            remote.Sockets++;
            return true;
        }
    }

    public void SocketClosed(IPAddress address)
    {
        lock (_turn)
        {
            if (_remotes.TryGetValue(Group(address), out var remote))
                remote.Sockets--;
        }
    }

    /// <summary>One message from a connection that hasn't proven itself, taken from both budgets or neither.</summary>
    public bool TryTakeUnproven(IPAddress address)
    {
        lock (_turn)
        {
            var nowUs = clock.NowMicros;
            if (Find(address) is not { } remote || !remote.Unproven.Has(nowUs) || !_all.Has(nowUs))
                return false;
            remote.Unproven.Take();
            _all.Take();
            return true;
        }
    }

    /// <summary>
    /// What counts as one sender: an IPv4 address, or an IPv6 /64, since one device can use any number of addresses in
    /// its link's /64.
    /// </summary>
    internal static UInt128 Group(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();
        var bytes = address.GetAddressBytes();
        // The marker above the 32 bits keeps IPv4 apart from the IPv6 groups, whose low half is all zero.
        return address.AddressFamily == AddressFamily.InterNetwork
            ? BinaryPrimitives.ReadUInt32BigEndian(bytes) | (1UL << 32)
            : (UInt128)BinaryPrimitives.ReadUInt64BigEndian(bytes) << 64;
    }

    /// <summary>Null only when every remembered address has something open.</summary>
    private Remote? Find(IPAddress address)
    {
        var group = Group(address);
        var nowUs = clock.NowMicros;
        if (!_remotes.TryGetValue(group, out var remote))
        {
            if (_remotes.Count >= MaxRemotes && !ForgetOldest())
                return null;
            var bucket = new TokenBucket(limits.UnprovenBurstPerAddress, limits.UnprovenPerSecondPerAddress, nowUs);
            _remotes.Add(group, remote = new Remote { Unproven = bucket });
        }

        remote.UsedUs = nowUs;
        return remote;
    }

    private bool ForgetOldest()
    {
        var idle = _remotes.Where(r => r.Value is { Connections: 0, Sockets: 0 }).ToList();
        if (idle.Count == 0)
            return false;
        _remotes.Remove(idle.MinBy(r => r.Value.UsedUs).Key);
        return true;
    }

    private sealed class Remote
    {
        public TokenBucket Unproven;

        public int Connections { get; set; }

        public int Sockets { get; set; }

        public long UsedUs { get; set; }
    }
}
