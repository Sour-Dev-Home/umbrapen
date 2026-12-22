using System.Diagnostics.CodeAnalysis;
using Umbrapen.Session.Envelope;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Handshakes that the agent has answered, whose client hasn't sent a valid message yet (spec-v0 §5, "Handshakes under
/// attack"). It owns their channels until one is taken. Not safe to use from several threads: its owner takes turns.
/// </summary>
internal sealed class HalfOpenHandshakes : IDisposable
{
    private const long LifetimeUs = 5_000_000;
    private const int MaxPerKey = 8;

    private readonly List<Entry> _entries = []; // Oldest first.

    /// <summary>The reply that was already made for exactly this packet, so that a repeat costs nothing.</summary>
    public bool TryGetReply(ReadOnlySpan<byte> initDatagram, long nowUs, [NotNullWhen(true)] out byte[]? reply)
    {
        Expire(nowUs);
        reply = null;
        foreach (var entry in _entries)
        {
            if (initDatagram.SequenceEqual(entry.Init))
                reply = entry.Reply;
        }

        return reply is not null;
    }

    /// <summary>Keeps an answered handshake, and drops the oldest of the same key id when that has too many.</summary>
    public void Add(ReadOnlySpan<byte> initDatagram, byte[] reply, SecureChannel channel, long nowUs)
    {
        Expire(nowUs);
        var entry = new Entry(initDatagram.ToArray(), reply, channel, nowUs);
        var sameKey = _entries.Where(e => e.HasKey(entry.KeyId)).ToList();
        if (sameKey.Count >= MaxPerKey)
            Drop(sameKey[0]);
        _entries.Add(entry);
    }

    /// <summary>
    /// The channel with this session id. It stays here until <see cref="Take"/>. Open its first packet only once,
    /// through the <see cref="SessionLink"/>: a second try is refused as a replay.
    /// </summary>
    public bool TryFind(uint sessionId, long nowUs, [NotNullWhen(true)] out SecureChannel? channel)
    {
        Expire(nowUs);
        channel = _entries.Find(e => e.Channel.SessionId == sessionId)?.Channel;
        return channel is not null;
    }

    /// <summary>The key id that a waiting channel was opened with.</summary>
    public byte[] KeyIdOf(SecureChannel channel) => _entries.Single(e => e.Channel == channel).KeyId.ToArray();

    /// <summary>Hands over a channel whose client has proven itself. The caller disposes it from now on.</summary>
    public void Take(SecureChannel channel) => _entries.RemoveAll(e => e.Channel == channel);

    /// <summary>Drops every handshake of a key id: its secret was spent, or its device removed.</summary>
    public void Discard(ReadOnlySpan<byte> keyId)
    {
        foreach (var entry in _entries.ToArray())
        {
            if (entry.HasKey(keyId))
                Drop(entry);
        }
    }

    public void Dispose()
    {
        foreach (var entry in _entries.ToArray())
            Drop(entry);
    }

    private void Expire(long nowUs)
    {
        while (_entries.Count > 0 && nowUs - _entries[0].AddedUs > LifetimeUs)
            Drop(_entries[0]);
    }

    private void Drop(Entry entry)
    {
        _entries.Remove(entry);
        entry.Channel.Dispose();
    }

    private sealed class Entry(byte[] init, byte[] reply, SecureChannel channel, long addedUs)
    {
        public byte[] Init { get; } = init;

        public byte[] Reply { get; } = reply;

        public SecureChannel Channel { get; } = channel;

        public long AddedUs { get; } = addedUs;

        public ReadOnlySpan<byte> KeyId =>
            Datagram.TryReadInit(Init, out var packet) ? packet.KeyId : throw new InvalidOperationException("No init");

        public bool HasKey(ReadOnlySpan<byte> keyId) => KeyId.SequenceEqual(keyId);
    }
}
