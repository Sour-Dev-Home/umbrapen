using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The agent's end of one active session, whatever it is for: messages in and out, pings, the client's clock and the
/// idle limit (spec-v0 §5, "Session lifetime"). Not safe to use from several threads: its owner takes turns.
/// Every time comes from a clock that never goes back, read when the packet is handled, after any waiting. The link
/// hands over every kind of message, so the owner checks which kinds its session allows.
/// </summary>
internal sealed class SessionLink(SecureChannel channel, long nowUs) : IDisposable
{
    private const long PingEveryUs = 1_000_000;
    private const long MaxSilenceUs = 3_000_000;
    private const long MaxUnansweredUs = 10_000_000;
    private const long MaxInputAgeUs = 250_000;

    private readonly ClientClock _clock = new();
    private long _lastHeardUs = nowUs;
    private long _lastAnswerUs = nowUs;
    private long _nextPingUs = nowUs;
    private uint _nextSeq;

    public uint SessionId => channel.SessionId;

    /// <summary>The time in the ping that the client answered last, or 0.</summary>
    public ulong AnsweredPingUs { get; private set; }

    /// <summary>Valid packets whose message couldn't be decoded, for diagnostics (spec-v0 §3, decoding rules).</summary>
    public int UnreadableMessages { get; private set; }

    /// <summary>
    /// False for a packet that isn't a new, unaltered one of this session. When true, <paramref name="message"/> is
    /// what the owner must handle, or null when there is nothing left to do; <paramref name="reply"/> is a packet to
    /// send back, or null.
    /// </summary>
    public bool TryReceive(ReadOnlySpan<byte> datagram, long nowUs, out Message? message, out byte[]? reply)
    {
        message = null;
        reply = null;
        // The owner's timer can be late, after the PC slept for example. A packet mustn't revive the session then.
        if (MustEnd(nowUs) || !channel.TryOpen(datagram, out var bytes))
            return false;

        // A message that can't be read, such as a newer client's, still shows that the client is there.
        _lastHeardUs = nowUs;
        if (!Codec.TryDecode(bytes, out var decoded, out _))
        {
            UnreadableMessages++;
            return true;
        }

        switch (decoded)
        {
            case Message.Ping ping:
                reply = Send(seq => new Message.Pong(seq, ping.SentUs, (ulong)nowUs, (ulong)nowUs));
                break;
            case Message.Pong pong:
                AnsweredPingUs = pong.PingUs;
                if (_clock.Add(pong, nowUs))
                    _lastAnswerUs = nowUs;
                break;
            // The agent sends offers and takes PictureShown on the picture connection only: here these have no place.
            case Message.MirrorOffer or Message.PictureShown:
                break;
            default:
                message = decoded;
                break;
        }

        return true;
    }

    /// <summary>The packet for a message. Null when the session has used every counter, and must end.</summary>
    public byte[]? Send(Func<uint, Message> create)
    {
        Span<byte> bytes = stackalloc byte[Codec.MaxMessageBytes];
        var length = Codec.Encode(create(unchecked(_nextSeq++)), bytes);
        var isSealed = channel.TrySeal(bytes[..length], out var datagram);
        // A device key or a mirroring's keys may have been in it.
        bytes.Clear();
        return isSealed ? datagram : null;
    }

    /// <summary>The next ping when one is due: at once, then every second. Otherwise null.</summary>
    public byte[]? DuePing(long nowUs)
    {
        if (nowUs < _nextPingUs)
            return null;
        _nextPingUs = nowUs + PingEveryUs;
        return Send(seq => new Message.Ping(seq, (ulong)nowUs));
    }

    /// <summary>
    /// True after 3 s without a valid packet, or 10 s without an answer to a ping that came in time. The second limit
    /// stops someone who holds packets back and releases them one by one, long after the client left.
    /// </summary>
    public bool MustEnd(long nowUs) => nowUs - _lastHeardUs > MaxSilenceUs || nowUs - _lastAnswerUs > MaxUnansweredUs;

    /// <summary>
    /// True when pen input with this client time may be used at this moment: ask just before using it. False without a
    /// mapping of the clock. An honest mapping is off by 250 ms at most, so a time further ahead means that the
    /// client's clock jumped.
    /// </summary>
    public bool IsFresh(ulong clientUs, long nowUs) => IsFresh(clientUs, nowUs, out _);

    /// <summary>The same, and gives the age it judged by.</summary>
    public bool IsFresh(ulong clientUs, long nowUs, out long ageUs) =>
        _clock.TryGetAge(clientUs, nowUs, out ageUs) && ageUs is >= -MaxInputAgeUs and <= MaxInputAgeUs;

    /// <summary>True when the client's clock is known. For input that carries no time of its own.</summary>
    public bool KnowsClock(long nowUs) => _clock.TryGetAge(0, nowUs, out _);

    /// <summary>How far the estimate of the client's clock may be off, or 0 without one.</summary>
    public long ClockErrorUs => _clock.ErrorUs;

    public void Dispose() => channel.Dispose();
}
