namespace Umbrapen.Session.Sessions;

/// <summary>
/// Which connections have proven that they hold which device's key, or the code that paired it, so that removing the
/// device can close them all. The transport says when one is over, and it is forgotten then. Safe to use from several
/// threads: that end comes without the server's lock, which a hung pen may hold.
/// </summary>
internal sealed class ProvenPeers
{
    private readonly Lock _turn = new();
    private readonly List<(byte[] KeyId, IPeer Peer)> _peers = [];

    public int Count
    {
        get
        {
            lock (_turn)
                return _peers.Count;
        }
    }

    public void Add(byte[] keyId, IPeer peer)
    {
        lock (_turn)
        {
            if (!_peers.Exists(p => p.Peer == peer && keyId.AsSpan().SequenceEqual(p.KeyId)))
                _peers.Add((keyId, peer));
        }
    }

    /// <summary>The connection is over, whatever it has proven.</summary>
    public void Forget(IPeer peer)
    {
        lock (_turn)
            _peers.RemoveAll(p => p.Peer == peer);
    }

    /// <summary>A device was paired with a code: what proved the code counts as the device's.</summary>
    public void Rename(ReadOnlySpan<byte> codeKeyId, byte[] keyId)
    {
        lock (_turn)
        {
            for (var i = 0; i < _peers.Count; i++)
            {
                if (codeKeyId.SequenceEqual(_peers[i].KeyId))
                    _peers[i] = (keyId, _peers[i].Peer);
            }
        }
    }

    /// <summary>Closes every connection that has proven to hold this key, whatever else it has proven.</summary>
    public void Close(ReadOnlySpan<byte> keyId)
    {
        lock (_turn)
        {
            for (var i = _peers.Count - 1; i >= 0; i--)
            {
                if (!keyId.SequenceEqual(_peers[i].KeyId))
                    continue;
                _peers[i].Peer.Close();
                _peers.RemoveAt(i);
            }
        }
    }
}
