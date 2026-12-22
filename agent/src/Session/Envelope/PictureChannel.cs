using System.Buffers.Binary;
using System.Security.Cryptography;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Envelope;

/// <summary>
/// The packets of one picture connection (spec-v0 §5, "Mirroring"), apart from <see cref="SecureChannel"/>: its own
/// keys, its own sizes, and no replay window, because every counter must be exactly the next one. The caller gives
/// the buffers, so no length from the wire reserves memory, and closes the connection when <see cref="TryOpen"/> is
/// false. Make only one channel per offer: a second would start its counters again, which breaks the encryption.
/// Nothing in the running program makes one yet (ADR 0016, step 2).
/// </summary>
internal sealed class PictureChannel : IDisposable
{
    public const int HeaderBytes = Datagram.SealedHeaderBytes;
    public const int OverheadBytes = HeaderBytes + SealingKey.TagBytes;
    public const int MaxFromAgentBytes = 1_000_000;
    public const int MaxFromClientBytes = Datagram.MaxBytes;

    private readonly uint _mirroring;
    private readonly SealingKey _send;
    private readonly SealingKey _receive;
    private readonly int _maxSend;
    private readonly int _maxReceive;
    private readonly Lock _sending = new();
    private readonly Lock _receiving = new();
    private ulong _nextSend;
    private ulong _nextReceive;
    private bool _opened;
    private bool _broken;

    private PictureChannel(
        uint mirroring, ReadOnlySpan<byte> sendKey, ReadOnlySpan<byte> receiveKey, int maxSend, int maxReceive,
        ulong firstCounter)
    {
        // Neither message may hold a byte of a key.
        if (sendKey.Length != SealingKey.KeyBytes || receiveKey.Length != SealingKey.KeyBytes)
            throw new ArgumentException("A mirroring key is 32 bytes.");
        if (CryptographicOperations.FixedTimeEquals(sendKey, receiveKey))
            throw new ArgumentException("The two directions need different keys.");
        _mirroring = mirroring;
        _send = new SealingKey(sendKey);
        _receive = new SealingKey(receiveKey);
        (_maxSend, _maxReceive) = (maxSend, maxReceive);
        _nextSend = _nextReceive = firstCounter;
    }

    /// <summary>The agent's end. Only tests give a first counter.</summary>
    public static PictureChannel ForAgent(
        uint mirroring, ReadOnlySpan<byte> agentKey, ReadOnlySpan<byte> clientKey, ulong firstCounter = 0) =>
        new(mirroring, agentKey, clientKey, MaxFromAgentBytes, MaxFromClientBytes, firstCounter);

    /// <summary>The client's end, for tests.</summary>
    public static PictureChannel ForClient(
        uint mirroring, ReadOnlySpan<byte> agentKey, ReadOnlySpan<byte> clientKey, ulong firstCounter = 0) =>
        new(mirroring, clientKey, agentKey, MaxFromClientBytes, MaxFromAgentBytes, firstCounter);

    /// <summary>False when every counter has been used: the mirroring must end.</summary>
    /// <exception cref="ArgumentException">Nothing to send, too much for this direction, or too small a buffer.</exception>
    public bool TrySeal(ReadOnlySpan<byte> plaintext, Span<byte> destination, out int length)
    {
        length = 0;
        var needed = plaintext.Length + OverheadBytes;
        if (plaintext.IsEmpty || needed > _maxSend || destination.Length < needed)
            throw new ArgumentException($"{plaintext.Length} bytes can't be sent.", nameof(plaintext));

        lock (_sending)
        {
            // Noise reserves the last counter. Stopping there also means the counter can never wrap to 0.
            if (_nextSend == ulong.MaxValue)
                return false;

            var counter = _nextSend++;
            var header = destination[..HeaderBytes];
            header[0] = (byte)PacketKind.SealedPicture;
            BinaryPrimitives.WriteUInt32LittleEndian(header[1..], _mirroring);
            BinaryPrimitives.WriteUInt64LittleEndian(header[(1 + sizeof(uint))..], counter);
            _send.Seal(counter, header, plaintext, destination[HeaderBytes..needed]);
            length = needed;
            return true;
        }
    }

    /// <summary>
    /// False for anything but the unaltered packet with the next counter. Never throws because of the packet. After a
    /// packet was taken, one that isn't ends the channel; before that it changes nothing, so a stranger's connection
    /// can't spend the offer.
    /// </summary>
    /// <param name="packet">The bytes as received.</param>
    /// <param name="destination">Room for the largest packet of the other side, less <see cref="OverheadBytes"/>.</param>
    /// <param name="length">How many bytes of it were written.</param>
    public bool TryOpen(ReadOnlySpan<byte> packet, Span<byte> destination, out int length)
    {
        length = 0;
        if (destination.Length < _maxReceive - OverheadBytes)
            throw new ArgumentException("The buffer may be too small.", nameof(destination));

        lock (_receiving)
        {
            if (_broken)
                return false;
            if (!TryOpenNext(packet, destination, out length))
            {
                _broken = _opened;
                return false;
            }

            _opened = true;
            _nextReceive++;
            return true;
        }
    }

    public void Dispose()
    {
        lock (_sending)
        {
            lock (_receiving)
            {
                _send.Dispose();
                _receive.Dispose();
            }
        }
    }

    private bool TryOpenNext(ReadOnlySpan<byte> packet, Span<byte> destination, out int length)
    {
        length = 0;
        // The size first: nothing is decrypted that is over it. At least one byte inside.
        if (packet.Length <= OverheadBytes || packet.Length > _maxReceive
            || packet[0] != (byte)PacketKind.SealedPicture
            || BinaryPrimitives.ReadUInt32LittleEndian(packet[1..]) != _mirroring
            || BinaryPrimitives.ReadUInt64LittleEndian(packet[(1 + sizeof(uint))..]) != _nextReceive)
        {
            return false;
        }

        var plaintext = destination[..(packet.Length - OverheadBytes)];
        if (!_receive.TryOpen(_nextReceive, packet[..HeaderBytes], packet[HeaderBytes..], plaintext))
            return false;
        length = plaintext.Length;
        return true;
    }
}
