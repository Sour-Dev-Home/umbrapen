using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// One yes of the user on the PC to mirroring, and how long it lasts (ADR 0016, "States"). It is for one iPad and one
/// monitor, and only in memory. It outlives a connection: each new one is a <see cref="Mirroring"/> of its own, with its
/// own keys. All times are by the clock that counts sleep. Any thread may use it, and nothing here waits.
/// </summary>
/// <param name="keyId">The iPad it is for.</param>
/// <param name="agreed">The monitor that the user agreed to show. It never changes.</param>
/// <param name="stops">How often mirroring had been stopped when the question was opened.</param>
/// <param name="nowUs">Now.</param>
/// <param name="ended">Told once why it ended, for the event log, or null. It must neither wait nor throw.</param>
internal sealed class MirrorAgreement(
    byte[] keyId, MirrorScope agreed, int stops, long nowUs, Action<LogEvent>? ended = null)
{
    // The limits, all decided by the maintainer (ADR 0016, "Chosen"; the second one in ADR 0020).
    public const long PauseAfterUs = 10 * 60_000_000L;
    public const long EndAfterPausedUs = 10 * 60_000_000L;
    public const long MaxAwayUs = 60_000_000;

    // As for an answer. Long enough for a window that is held by its title bar, and shorter than the 5 s after which
    // Windows may replace a window that doesn't answer with a copy of its own [NEEDS VERIFICATION].
    public const long MaxWithoutSignUs = 3_000_000;

    // As the server's own LongestTickGapUs: after that long without a tick the PC may have slept, or the pen hangs.
    public const long MaxWithoutTickUs = 1_000_000;

    // How long a touch may wait for its picture. As for an answer.
    public const long MaxBlindUs = 3_000_000;

    // A time that isn't set: the iPad isn't away, or its picture isn't gone.
    private const long Never = long.MaxValue;

    private long _touchUs = nowUs;
    private long _tickUs = nowUs;
    private long _signUs = nowUs;

    // Since when the iPad is away. Only an answer to a picture or to "paused" ends it, so that connecting again and
    // again doesn't stretch the minute.
    private long _awayUs = Never;

    // Since when the iPad shows no picture: it wiped the last one, or the connection was lost.
    private long _darkUs = Never;
    private long _wakeUs = nowUs;
    private volatile bool _isBlind;
    private volatile bool _hasShown;
    private volatile bool _ended;
    private int _isEndSaid;

    public byte[] KeyId { get; } = keyId;

    public MirrorScope Agreed { get; } = agreed;

    public int Stops { get; } = stops;

    public bool IsEnded => _ended;

    /// <summary>
    /// Whether the pen is held until the iPad has shown a picture from after the touch. Only a whole one gives it back, so
    /// no tiles go meanwhile (ADR 0023, "What gives the pen back").
    /// </summary>
    public bool NeedsWholePicture => _isBlind;

    /// <summary>Whether the iPad ever answered a picture. Before that there is nothing to go on with.</summary>
    public bool HasShown => _hasShown;

    /// <summary>Whether a limit has passed. Nothing that comes later revives it.</summary>
    public bool IsOver(long nowUs) => _ended
        || nowUs - Interlocked.Read(ref _touchUs) >= PauseAfterUs + EndAfterPausedUs
        || (Interlocked.Read(ref _awayUs) is var awayUs && awayUs != Never && nowUs - awayUs >= MaxAwayUs)
        || nowUs - Interlocked.Read(ref _signUs) > MaxWithoutSignUs;

    /// <summary>Whether the server's ticks stopped. Whatever holds those up would also hold up an end.</summary>
    public bool HasMissedTicks(long nowUs) => nowUs - Interlocked.Read(ref _tickUs) > MaxWithoutTickUs;

    /// <summary>Whether nothing may be captured or sent, because nobody touched the iPad for a while.</summary>
    public bool IsPaused(long nowUs) => nowUs - Interlocked.Read(ref _touchUs) >= PauseAfterUs;

    /// <summary>
    /// Whether what the iPad sends must not reach Windows: the user can't see where it would land. From the pause until
    /// the iPad has shown a picture made after the touch that ended it, and from a lost connection, also one that a
    /// hidden page closed, until it has shown one again.
    /// </summary>
    public bool HoldsInput(long nowUs) => IsPaused(nowUs) || _isBlind || Interlocked.Read(ref _awayUs) != Never;

    /// <summary>
    /// Whether the picture after a touch is so late that the connection counts as lost: no picture was made, or none
    /// arrives. The input stays held. Each connection has the whole time.
    /// </summary>
    /// <param name="nowUs">Now.</param>
    /// <param name="connectedUs">Since when the pictures have their connection.</param>
    public bool IsBlindTooLong(long nowUs, long connectedUs) =>
        _isBlind && nowUs - Math.Max(Interlocked.Read(ref _wakeUs), connectedUs) > MaxBlindUs;

    /// <summary>What the sign has to say.</summary>
    /// <param name="nowUs">Now.</param>
    /// <param name="isConnected">
    /// Whether the pictures have a connection. From then on they may go out, so the iPad doesn't count as gone, although
    /// its minute runs on until it answers one.
    /// </param>
    public MirrorState StateAt(long nowUs, bool isConnected) => IsOver(nowUs) ? MirrorState.None
        : (isConnected || Interlocked.Read(ref _awayUs) == Never, IsPaused(nowUs)) switch
        {
            (true, false) => MirrorState.Running,
            (true, true) => MirrorState.Paused,
            (false, false) => MirrorState.Away,
            (false, true) => MirrorState.AwayPaused,
        };

    public void Ticked(long nowUs) => Interlocked.Exchange(ref _tickUs, nowUs);

    /// <summary>The sign was found in its place.</summary>
    public void SignSeen(long nowUs)
    {
        if (!IsOver(nowUs))
            Interlocked.Exchange(ref _signUs, nowUs);
    }

    /// <summary>
    /// Something touches the iPad's glass. This is what ends a pause. A touch from before the picture went keeps its
    /// stroke: the user saw where it began.
    /// </summary>
    /// <param name="touchedUs">When, on the PC's clock.</param>
    /// <param name="nowUs">Now.</param>
    public void Touched(long touchedUs, long nowUs)
    {
        if (IsOver(nowUs))
            return;
        if (IsPaused(nowUs) && touchedUs >= Interlocked.Read(ref _darkUs))
        {
            // Before the pause ends, so that no input gets in between the two.
            Interlocked.Exchange(ref _wakeUs, nowUs);
            _isBlind = true;
        }

        Interlocked.Exchange(ref _touchUs, nowUs);
    }

    /// <summary>The iPad showed a picture that was sealed at this time.</summary>
    public void Shown(long sealedUs)
    {
        _hasShown = true;
        Interlocked.Exchange(ref _awayUs, Never);
        if (sealedUs < Interlocked.Read(ref _wakeUs))
            return;
        Interlocked.Exchange(ref _darkUs, Never);
        _isBlind = false;
    }

    /// <summary>The iPad was told that it is paused, and has wiped the last picture.</summary>
    public void WentDark(long nowUs)
    {
        Interlocked.Exchange(ref _awayUs, Never);
        // A touch may have ended the pause meanwhile. The next picture is on its way then.
        if (IsPaused(nowUs))
            Interlocked.CompareExchange(ref _darkUs, nowUs, Never);
    }

    /// <summary>The connection is gone. Losing another one before the iPad is back changes nothing.</summary>
    public void Lost(long nowUs)
    {
        Interlocked.CompareExchange(ref _awayUs, nowUs, Never);
        Interlocked.CompareExchange(ref _darkUs, nowUs, Never);
    }

    /// <summary>Which limit has passed (<see cref="IsOver"/>).</summary>
    public LogEvent WhyOver(long nowUs) =>
        nowUs - Interlocked.Read(ref _touchUs) >= PauseAfterUs + EndAfterPausedUs ? LogEvent.ScreenUnused
        : nowUs - Interlocked.Read(ref _signUs) > MaxWithoutSignUs ? LogEvent.ScreenSignGone
        : LogEvent.ScreenNotBack;

    /// <summary>For good. The first reason counts.</summary>
    public void End(LogEvent why)
    {
        if (TryEnd())
            Say(why);
    }

    /// <summary>
    /// The same while the reason isn't known yet. True for the first end only: then its caller owes the reason
    /// (<see cref="Say"/>), and nobody else can give one.
    /// </summary>
    public bool TryEnd()
    {
        _ended = true;
        return Interlocked.Exchange(ref _isEndSaid, 1) == 0;
    }

    /// <summary>The reason, once, after a <see cref="TryEnd"/> that was the first.</summary>
    public void Say(LogEvent why) => ended?.Invoke(why);
}
