using System.Diagnostics.CodeAnalysis;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Envelope;

/// <summary>
/// One encrypted session: seals what this side sends and opens what the other side sent. It owns the counters and the
/// replay window. Safe to use from several threads. Make only one channel from a set of keys: a second would start its
/// counters again, which breaks the encryption.
/// </summary>
internal sealed class SecureChannel : IDisposable
{
    private readonly NoiseKeys _keys;
    private readonly SealingKey _send;
    private readonly SealingKey _receive;
    private readonly ReplayWindow _window = new();
    private readonly Lock _sending = new();
    private readonly Lock _receiving = new();
    private ulong _nextCounter;

    private SecureChannel(uint sessionId, NoiseKeys keys, SealingKey send, SealingKey receive, ulong firstCounter) =>
        (SessionId, _keys, _send, _receive, _nextCounter) = (sessionId, keys, send, receive, firstCounter);

    public uint SessionId { get; }

    /// <summary>The agent's end. It takes over the keys and disposes them.</summary>
    public static SecureChannel ForAgent(uint sessionId, NoiseKeys keys, ulong firstCounter = 0) =>
        new(sessionId, keys, keys.FromResponder, keys.FromInitiator, firstCounter);

    /// <summary>The client's end, for tests. It takes over the keys and disposes them.</summary>
    public static SecureChannel ForClient(uint sessionId, NoiseKeys keys, ulong firstCounter = 0) =>
        new(sessionId, keys, keys.FromInitiator, keys.FromResponder, firstCounter);

    /// <summary>False when every counter has been used: the session must end.</summary>
    /// <exception cref="ArgumentException">The message has no header, or doesn't fit in one datagram.</exception>
    public bool TrySeal(ReadOnlySpan<byte> message, [NotNullWhen(true)] out byte[]? datagram)
    {
        datagram = null;
        var length = Datagram.SealedHeaderBytes + message.Length + SealingKey.TagBytes;
        if (length is < Datagram.MinSealedBytes or > Datagram.MaxBytes)
            throw new ArgumentException($"A message of {message.Length} bytes can't be sent.", nameof(message));

        lock (_sending)
        {
            // Noise reserves the last counter. Stopping there also means the counter can never wrap to 0.
            if (_nextCounter == ulong.MaxValue)
                return false;
            var counter = _nextCounter++;
            var packet = new byte[length];
            var header = packet.AsSpan(0, Datagram.SealedHeaderBytes);
            Datagram.WriteSealedHeader(SessionId, counter, header);
            _send.Seal(counter, header, message, packet.AsSpan(Datagram.SealedHeaderBytes));
            datagram = packet;
            return true;
        }
    }

    /// <summary>
    /// False for anything that isn't a new, unaltered packet of this session. Never throws because of the packet.
    /// </summary>
    public bool TryOpen(ReadOnlySpan<byte> datagram, [NotNullWhen(true)] out byte[]? message)
    {
        message = null;
        if (!Datagram.TryReadSealed(datagram, out var packet) || packet.SessionId != SessionId)
            return false;

        lock (_receiving)
        {
            if (!_window.IsNew(packet.Counter))
                return false;
            var opened = new byte[packet.Ciphertext.Length - SealingKey.TagBytes];
            if (!_receive.TryOpen(packet.Counter, packet.Header, packet.Ciphertext, opened))
                return false;
            _window.Accept(packet.Counter);
            message = opened;
            return true;
        }
    }

    public void Dispose()
    {
        lock (_sending)
        {
            lock (_receiving)
                _keys.Dispose();
        }
    }
}
