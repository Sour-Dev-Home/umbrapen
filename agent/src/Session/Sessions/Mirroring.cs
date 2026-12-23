#if DEBUG
using System.Security.Cryptography;
using Umbrapen.Core;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// One mirroring (spec-v0 §5, "Mirroring"; ADR 0016): its picture channel, the one connection it is bound to, what is
/// on its way and when it is over. It starts once and never again. Any thread may use it. Its lock covers only
/// checking, sealing and opening, never the making of a picture. <see cref="IsEnded"/>, <see cref="CanBind"/>,
/// <see cref="IsOver"/>, <see cref="MustStop"/>, <see cref="Ticked"/>, <see cref="Touched"/>, <see cref="SignSeen"/>,
/// <see cref="Mark"/> and <see cref="End"/> never take it, so the pen's threads never wait.
/// </summary>
// The token source and the event are never disposed: another thread may be waiting on either when it ends. One
// mirroring is made per agreement on the PC, and the channel's keys are wiped at its end.
#pragma warning disable CA1001
internal sealed class Mirroring
#pragma warning restore CA1001
{
    public const int MaxOnTheirWay = 2;
    public const long MaxUnansweredUs = 3_000_000;
    public const long OfferLastsUs = 10_000_000;

    // Both decided by the maintainer (ADR 0016, "Chosen"): short, because the pen can type.
    public const long MaxUs = 30 * 60_000_000L;
    public const long MaxWithoutTouchUs = 2 * 60_000_000L;

    // As the server's own LongestTickGapUs: after that long without a tick the PC may have slept, or the pen hangs.
    private const long MaxWithoutTickUs = 1_000_000;

    // As for an answer. Long enough for a window that is held by its title bar, and shorter than the 5 s after which
    // Windows may replace a window that doesn't answer with a copy of its own [NEEDS VERIFICATION].
    private const long MaxWithoutSignUs = 3_000_000;
    private const long KeepAliveEveryUs = 1_000_000;
    private const long PictureEveryUs = 1_000_000 / 60; // ADR 0016: at most 60 a second.

    // ADR 0016, "Ending": the socket is aborted this long after the mark, even if the lift hasn't returned.
    private const int AbortAfterMs = 100;

    private readonly Lock _turn = new();
    private readonly IClock _clock;
    private readonly MirrorTimings? _timings;
    private readonly PictureChannel _channel;
    private readonly CancellationTokenSource _abort = new();
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _ended;
    private volatile bool _wiped;
    private int _isMarked;
    private int _isAborted;
    private object? _connection;

    // Past this it is over: the offer's limit, then 3 s after the oldest packet that waits for its answer.
    private long _deadlineUs;

    // By the clock that counts sleep. Nothing moves the start.
    private readonly long _startUs;
    private long _touchUs;
    private long _tickUs;
    private long _signUs;
    private ulong _sent;
    private ulong _answered;
    private long _oldestUs;
    private long _newestUs;
    private long? _drawnUs;
    private bool _isOldestPicture;
    private bool _isNewestPicture;

    private Mirroring(uint number, IClock clock, MirrorTimings? timings, MirrorScope agreed, PictureChannel channel)
    {
        (Number, _clock, _timings, Agreed, _channel) = (number, clock, timings, agreed, channel);
        _startUs = _touchUs = _tickUs = _signUs = clock.NowMicros;
        _deadlineUs = _startUs + OfferLastsUs;
    }

    public uint Number { get; }

    /// <summary>The monitor and the drawing area that the user agreed to show. It never changes.</summary>
    public MirrorScope Agreed { get; }

    /// <summary>For the thread that sends, which clears them at the end.</summary>
    public PictureBuffers Buffers { get; } = new();

    /// <summary>The device it was offered to.</summary>
    public byte[]? KeyId { get; private init; }

    /// <summary>Cancelled when the connection must be cut.</summary>
    public CancellationToken Ended => _abort.Token;

    /// <summary>Set when an answer came or the mirroring ended.</summary>
    public WaitHandle Wake => _wake;

    public bool IsEnded => _ended;

    /// <summary>Whether the keys were cleared, which happens shortly after the end.</summary>
    public bool IsWiped => _wiped;

    /// <summary>Whether a connection may still try to take the offer.</summary>
    public bool CanBind => !_ended && Volatile.Read(ref _connection) is null;

    /// <summary>A new number and two new keys. The caller clears the keys once they are in the offer.</summary>
    /// <param name="clock">The server's clock.</param>
    /// <param name="timings">Where the times go, or null.</param>
    /// <param name="agreed">What the user agreed to show.</param>
    /// <param name="agentKey">Seals what the agent sends.</param>
    /// <param name="clientKey">Seals what the iPad sends.</param>
    /// <param name="keyId">The device it is offered to. Null in a test without one.</param>
    public static Mirroring Create(
        IClock clock, MirrorTimings? timings, MirrorScope agreed, out byte[] agentKey, out byte[] clientKey,
        byte[]? keyId = null)
    {
        var number = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint)));
        agentKey = RandomNumberGenerator.GetBytes(SealingKey.KeyBytes);
        clientKey = RandomNumberGenerator.GetBytes(SealingKey.KeyBytes);
        return new Mirroring(number, clock, timings, agreed, PictureChannel.ForAgent(number, agentKey, clientKey))
        {
            KeyId = keyId,
        };
    }

    /// <summary>
    /// One packet of a connection. False when that connection must close. The first packet that is accepted binds the
    /// mirroring to its connection; no other one's bytes reach the channel after that.
    /// </summary>
    public bool TryReceive(ReadOnlySpan<byte> packet, object from)
    {
        if (_ended || (Volatile.Read(ref _connection) is { } other && other != from))
            return false;
        lock (_turn)
        {
            if (_ended || (_connection is not null && _connection != from))
                return false;
            var nowUs = _clock.NowMicros;
            // A packet that arrives after a limit never revives it.
            if (MustStop(nowUs))
                return Fail();
            Span<byte> inside = stackalloc byte[PictureChannel.MaxFromClientBytes - PictureChannel.OverheadBytes];
            if (!_channel.TryOpen(packet, inside, out var length))
                // Before the binding a stranger's packet changes nothing.
                return _connection is null ? false : Fail();
            var expected = _connection is null ? 0 : _answered + 1;
            if (!Codec.TryDecode(inside[..length], out var message, out _)
                || message is not Message.PictureShown answer || answer.Shown != expected || answer.Shown > _sent)
            {
                return Fail();
            }

            Volatile.Write(ref _connection, from);
            Answer(answer.Shown, nowUs);
            return true;
        }
    }

    public bool MayMakePicture(long nowUs)
    {
        lock (_turn)
            return HasRoom() && (_drawnUs is not { } lastUs || nowUs - lastUs >= PictureEveryUs);
    }

    /// <summary>
    /// The source is asked to draw now. The next picture counts from here, also when this one shows nothing new and
    /// isn't sent: the screen isn't read more often than pictures may go.
    /// </summary>
    public void Drawing(long nowUs)
    {
        lock (_turn)
            _drawnUs = nowUs;
    }

    public bool KeepAliveDue(long nowUs)
    {
        lock (_turn)
            return HasRoom() && nowUs - _newestUs >= KeepAliveEveryUs;
    }

    /// <summary>Seals one packet, or refuses: ended, over, not bound, or two on their way already.</summary>
    public bool TrySeal(ReadOnlySpan<byte> plaintext, Span<byte> destination, long? pictureFromUs, out int length)
    {
        var isPicture = pictureFromUs is not null;
        length = 0;
        lock (_turn)
        {
            var nowUs = _clock.NowMicros;
            if (!HasRoom() || MustStop(nowUs))
                return false;
            if (!_channel.TrySeal(plaintext, destination, out length))
                return Fail();
            if (_sent == _answered)
            {
                (_oldestUs, _isOldestPicture) = (nowUs, isPicture);
                Interlocked.Exchange(ref _deadlineUs, nowUs + MaxUnansweredUs);
            }

            _sent++;
            (_newestUs, _isNewestPicture) = (nowUs, isPicture);
            if (pictureFromUs is { } fromUs)
                _timings?.AddPicture(fromUs);

            return true;
        }
    }

    /// <summary>
    /// Whether a limit has passed: of the offer, an answer, the whole, the time without touch, or the time since the
    /// sign was last seen in its place.
    /// </summary>
    public bool IsOver(long nowUs) => nowUs > Interlocked.Read(ref _deadlineUs)
        || nowUs - _startUs >= MaxUs || nowUs - Interlocked.Read(ref _touchUs) >= MaxWithoutTouchUs
        || nowUs - Interlocked.Read(ref _signUs) > MaxWithoutSignUs;

    /// <summary>
    /// For the thread that sends: over, or the server's ticks stopped. Whatever holds those up would also hold up an
    /// end.
    /// </summary>
    public bool MustStop(long nowUs) => IsOver(nowUs) || nowUs - Interlocked.Read(ref _tickUs) > MaxWithoutTickUs;

    /// <summary>The server's tick is alive.</summary>
    public void Ticked(long nowUs) => Interlocked.Exchange(ref _tickUs, nowUs);

    /// <summary>The sign was found in its place. Seeing it after a limit never revives it.</summary>
    public void SignSeen(long nowUs)
    {
        if (!IsOver(nowUs))
            Interlocked.Exchange(ref _signUs, nowUs);
    }

    /// <summary>The pen touched the glass. A touch after a limit never revives it.</summary>
    public void Touched(long nowUs)
    {
        if (!IsOver(nowUs))
            Interlocked.Exchange(ref _touchUs, nowUs);
    }

    /// <summary>From now on nothing is sealed or taken. The connection is cut 100 ms later at the latest.</summary>
    public void Mark()
    {
        _ended = true;
        if (Interlocked.Exchange(ref _isMarked, 1) == 0)
            _abort.CancelAfter(AbortAfterMs);
    }

    /// <summary>Cuts the connection and clears the keys, both on other threads.</summary>
    public void End()
    {
        Mark();
        if (Interlocked.Exchange(ref _isAborted, 1) != 0)
            return;
        _ = _abort.CancelAsync();
        _wake.Set();
        _ = Task.Run(Wipe);
    }

    private bool HasRoom() => !_ended && _connection is not null && _sent - _answered < MaxOnTheirWay;

    private bool Fail()
    {
        End();
        return false;
    }

    /// <summary><paramref name="shown"/> is exactly the next one, or 0 for the packet that opened the connection.</summary>
    private void Answer(ulong shown, long nowUs)
    {
        if (shown > 0)
        {
            if (_isOldestPicture)
                _timings?.Add(MirrorStage.Answered, nowUs - _oldestUs);
            _answered = shown;
            // Only one can still be on its way, and it is the newest.
            (_oldestUs, _isOldestPicture) = (_newestUs, _isNewestPicture);
        }

        var deadlineUs = _sent == _answered ? long.MaxValue : _oldestUs + MaxUnansweredUs;
        Interlocked.Exchange(ref _deadlineUs, deadlineUs);
        _wake.Set();
    }

    private void Wipe()
    {
        lock (_turn)
            _channel.Dispose();
        _wiped = true;
    }
}
#endif
