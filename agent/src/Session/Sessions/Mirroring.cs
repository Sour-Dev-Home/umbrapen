using System.Security.Cryptography;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Noise;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// One mirroring (spec-v0 §5, "Mirroring"; ADR 0016): its picture channel, the one connection it is bound to and what is
/// on its way. How long the user's yes lasts is the <see cref="MirrorAgreement"/>'s; going on after a lost connection
/// is a new mirroring. Any thread may use it. Its lock covers only checking, sealing and opening, never the making of a
/// picture. <see cref="IsEnded"/>, <see cref="CanBind"/>, <see cref="IsOver"/>, <see cref="MustStop"/>,
/// <see cref="Mark"/>, <see cref="End"/> and <see cref="Stop"/> never take it, so the pen's threads never wait.
/// </summary>
// The token source and the event are never disposed: another thread may be waiting on either when it ends. One
// mirroring is made per offer, at most one a second, and the channel's keys are wiped at its end.
#pragma warning disable CA1001
internal sealed partial class Mirroring
#pragma warning restore CA1001
{
    public const int MaxOnTheirWay = 2;
    public const long MaxUnansweredUs = 3_000_000;
    public const long OfferLastsUs = 10_000_000;

    // Also how often "paused" is repeated, so that a dead connection is noticed then too.
    private const long KeepAliveEveryUs = 1_000_000;
    private const long PictureEveryUs = 1_000_000 / 60; // ADR 0016: at most 60 a second.
    private const long BackdropEveryUs = 500_000;

    // ADR 0016, "Ending": the socket is aborted this long after the mark, even if the lift hasn't returned.
    private const int AbortAfterMs = 100;

    private readonly Lock _turn = new();
    private readonly IClock _clock;
    private readonly PictureChannel _channel;
    private readonly CancellationTokenSource _abort = new();
    private readonly AutoResetEvent _wake = new(false);
    private volatile bool _ended;
    private volatile bool _wiped;
    private volatile bool _isPlaceBack;
    private int _isMarked;
    private int _isAborted;
    private object? _connection;
    private long _boundUs;

    // Past this it is over: the offer's limit, then 3 s after the oldest packet that waits for its answer.
    private long _deadlineUs;
    private ulong _sent;
    private ulong _answered;
    private long _oldestUs;
    private long _newestUs;
    private long? _drawnUs;
    private long? _backdropUs;
    private Content _oldest;
    private Content _newest;

    private Mirroring(
        uint number, IClock clock, MirrorAgreement agreement, PictureChannel channel, bool takesTiles)
    {
        (Number, _clock, Agreement, _channel, TakesTiles) = (number, clock, agreement, channel, takesTiles);
        _deadlineUs = clock.NowMicros + OfferLastsUs;
    }

    private enum Content
    {
        /// <summary>A keep-alive or a backdrop. Its answer doesn't say that the iPad shows the view.</summary>
        Other,
        Picture,
        Paused,

        /// <summary>Only what changed. It counts for the figures as a picture, but its answer never gives the pen back.</summary>
        Tiles,

        /// <summary>
        /// A keep-alive that went while nothing waited for its answer. It counts as <see cref="Other"/>, but its answer is
        /// timed: that is the network's and the app's own part, without a picture.
        /// </summary>
        LoneKeepAlive,
    }

    /// <summary>Whether a picture may be made now, or why not.</summary>
    private enum Turn
    {
        Yes,

        /// <summary>It is paused, ended or not bound.</summary>
        Off,
        NotDue,
        NoRoom,
    }

    public uint Number { get; }

    /// <summary>The yes that it belongs to, which can outlive it.</summary>
    public MirrorAgreement Agreement { get; }

    /// <summary>The monitor that the user agreed to show.</summary>
    public MirrorScope Agreed => Agreement.Agreed;

    /// <summary>Whether the client may get only what changed. Another one would answer it and show nothing.</summary>
    public bool TakesTiles { get; }

    /// <summary>For the thread that sends, which clears them at the end.</summary>
    public PictureBuffers Buffers { get; } = new();

    /// <summary>Cancelled when the connection must be cut.</summary>
    public CancellationToken Ended => _abort.Token;

    /// <summary>Set when an answer came or the mirroring ended.</summary>
    public WaitHandle Wake => _wake;

    public bool IsEnded => _ended;

    /// <summary>Whether the keys were cleared, which happens shortly after the end.</summary>
    public bool IsWiped => _wiped;

    /// <summary>Whether a connection may still try to take the offer.</summary>
    public bool CanBind => !_ended && !IsBound;

    /// <summary>Whether it has its connection: from then until the end, pictures may go out.</summary>
    public bool IsConnected => !_ended && IsBound;

    /// <summary>
    /// Whether the connection that took the offer still counts among those of its address, also after the end. One that
    /// proved nothing never holds a place here, so a stranger's can't delay the next offer.
    /// </summary>
    public bool HoldsPlace => IsBound && !_isPlaceBack;

    private bool IsBound => Volatile.Read(ref _connection) is not null;

    /// <summary>The listener no longer counts this connection. Another one than the one that took the offer changes nothing.</summary>
    public void PlaceIsBack(object from)
    {
        if (Volatile.Read(ref _connection) == from)
            _isPlaceBack = true;
    }

    /// <summary>A new number and two new keys. The caller clears the keys once they are in the offer.</summary>
    /// <param name="clock">The server's clock.</param>
    /// <param name="agreement">What the user agreed to.</param>
    /// <param name="agentKey">Seals what the agent sends.</param>
    /// <param name="clientKey">Seals what the iPad sends.</param>
    /// <param name="takesTiles">Whether the client said that it takes tiles.</param>
    public static Mirroring Create(
        IClock clock, MirrorAgreement agreement, out byte[] agentKey, out byte[] clientKey, bool takesTiles = false)
    {
        var number = BitConverter.ToUInt32(RandomNumberGenerator.GetBytes(sizeof(uint)));
        agentKey = RandomNumberGenerator.GetBytes(SealingKey.KeyBytes);
        clientKey = RandomNumberGenerator.GetBytes(SealingKey.KeyBytes);
        return new Mirroring(
            number, clock, agreement, PictureChannel.ForAgent(number, agentKey, clientKey), takesTiles);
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
            {
                End();
                return false;
            }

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

            if (_connection is null)
                Interlocked.Exchange(ref _boundUs, nowUs);
            Volatile.Write(ref _connection, from);
            Answer(answer.Shown, nowUs);
            return true;
        }
    }

    public bool MayMakePicture(long nowUs) => TurnAt(nowUs) == Turn.Yes;

    private Turn TurnAt(long nowUs)
    {
        if (Agreement.IsPaused(nowUs))
            return Turn.Off;
        lock (_turn)
        {
            if (!IsConnected)
                return Turn.Off;
            // In this order, so that "no room" counts only when it is what holds a picture up.
            if (_drawnUs is { } lastUs && nowUs - lastUs < PictureEveryUs)
                return Turn.NotDue;
            return HasRoom() ? Turn.Yes : Turn.NoRoom;
        }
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

    /// <summary>
    /// Whether a backdrop may go in a turn that <see cref="MayMakePicture"/> allows. One that the iPad doesn't have at
    /// all may go beside a picture that waits for its answer; a newer one only when nothing waits.
    /// </summary>
    public bool BackdropDue(long nowUs, BackdropNeed need)
    {
        if (need == BackdropNeed.None || Agreement.IsPaused(nowUs))
            return false;
        lock (_turn)
        {
            return HasRoom() && (need == BackdropNeed.Missing || _sent == _answered)
                && (_backdropUs is not { } lastUs || nowUs - lastUs >= BackdropEveryUs);
        }
    }

    /// <summary>A backdrop is made now. It takes a picture's turn, so that both together stay within 60 a second.</summary>
    public void DrawingBackdrop(long nowUs)
    {
        lock (_turn)
            (_drawnUs, _backdropUs) = (nowUs, nowUs);
    }

    public bool KeepAliveDue(long nowUs)
    {
        lock (_turn)
            return HasRoom() && nowUs - _newestUs >= KeepAliveEveryUs;
    }

    /// <summary>Whether the iPad must be told now that it is paused: at once, and then as often as a keep-alive.</summary>
    public bool PausedDue(long nowUs)
    {
        lock (_turn)
            return HasRoom() && (_newest != Content.Paused || nowUs - _newestUs >= KeepAliveEveryUs);
    }

    /// <summary>
    /// Seals one packet, or refuses: ended, over, not bound, or two on their way already. While paused nothing but
    /// "paused" passes, and otherwise everything but that.
    /// </summary>
    /// <param name="plaintext">A picture, whole or in tiles, a backdrop, a keep-alive or "paused".</param>
    /// <param name="destination">The packet.</param>
    /// <param name="pictureFromUs">
    /// When the making of a picture of the view began, and null for all else. Only the answer to a whole picture of the view
    /// gives the pen back, and only if its header names a view: a backdrop never does, and nor do tiles.
    /// </param>
    /// <param name="length">Of the packet.</param>
    public bool TrySeal(ReadOnlySpan<byte> plaintext, Span<byte> destination, long? pictureFromUs, out int length)
    {
        var content = PictureCodec.IsPaused(plaintext) ? Content.Paused
            : pictureFromUs is not null && TilesCodec.IsTiles(plaintext) ? Content.Tiles
            : pictureFromUs is not null && PictureCodec.TryDecode(plaintext, out var picture, out _, out _)
                && picture is { View: not 0 } ? Content.Picture : Content.Other;
        length = 0;
        lock (_turn)
        {
            var nowUs = _clock.NowMicros;
            if (!HasRoom() || MustStop(nowUs) || Agreement.IsPaused(nowUs) != (content == Content.Paused))
                return false;
            if (!_channel.TrySeal(plaintext, destination, out length))
                return Fail();
            if (_sent == _answered && PictureCodec.IsKeepAlive(plaintext))
                content = Content.LoneKeepAlive;
            if (_sent == _answered)
            {
                (_oldestUs, _oldest) = (nowUs, content);
                Interlocked.Exchange(ref _deadlineUs, nowUs + MaxUnansweredUs);
            }

            _sent++;
            (_newestUs, _newest) = (nowUs, content);
            if (content is Content.Picture or Content.Tiles && pictureFromUs is { } fromUs)
                MeasurePicture(fromUs);

            return true;
        }
    }

    /// <summary>
    /// Whether a limit has passed: of the offer, of an answer, of the picture after a touch, or one of the agreement's.
    /// </summary>
    public bool IsOver(long nowUs) => nowUs > Interlocked.Read(ref _deadlineUs) || Agreement.IsOver(nowUs)
        || (IsBound && Agreement.IsBlindTooLong(nowUs, Interlocked.Read(ref _boundUs)));

    /// <summary>For the thread that sends: over, or the server's ticks stopped.</summary>
    public bool MustStop(long nowUs) => IsOver(nowUs) || Agreement.HasMissedTicks(nowUs);

    /// <summary>From now on nothing is sealed or taken. The connection is cut 100 ms later at the latest.</summary>
    public void Mark()
    {
        _ended = true;
        if (Interlocked.Exchange(ref _isMarked, 1) == 0)
            _abort.CancelAfter(AbortAfterMs);
    }

    /// <summary>Ends it together with the user's yes: nothing goes on after this without a new question.</summary>
    /// <param name="why">For the event log.</param>
    public void Stop(LogEvent why = LogEvent.ScreenFailed)
    {
        Agreement.End(why);
        End();
    }

    /// <summary>Cuts the connection and clears the keys, both on other threads. The user's yes stays.</summary>
    public void End()
    {
        Mark();
        if (Interlocked.Exchange(ref _isAborted, 1) != 0)
            return;
        _ = _abort.CancelAsync();
        _wake.Set();
        // Not a task: nobody waits for it, so an error in it would never be heard of.
        ThreadPool.QueueUserWorkItem(_ => Wipe());
    }

    private bool HasRoom() => !_ended && _connection is not null && _sent - _answered < MaxOnTheirWay;

    /// <summary>Something that a real iPad never does.</summary>
    private bool Fail()
    {
        Stop();
        return false;
    }

    /// <summary><paramref name="shown"/> is exactly the next one, or 0 for the packet that opened the connection.</summary>
    private void Answer(ulong shown, long nowUs)
    {
        if (shown > 0)
        {
            MeasureAnswer(_oldest, nowUs - _oldestUs);
            if (_oldest == Content.Picture)
                Agreement.Shown(_oldestUs);
            else if (_oldest == Content.Paused)
                Agreement.WentDark(nowUs);

            _answered = shown;
            // Only one can still be on its way, and it is the newest.
            (_oldestUs, _oldest) = (_newestUs, _newest);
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

    // For the figures, under the lock. Both are gone from a release (Mirroring.Measuring.cs).
    partial void MeasurePicture(long fromUs);

    partial void MeasureAnswer(Content to, long tookUs);
}
