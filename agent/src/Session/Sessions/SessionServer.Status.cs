using System.Runtime.CompilerServices;
using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// What the window reads, without the server's lock: the pen may hang inside that lock, and the window must still show
/// it and take a pause. Each turn at the lock ends by publishing what it changed, so a reader sees the server as it was
/// between two turns, never halfway through one.
/// </summary>
internal sealed partial class SessionServer
{
    private volatile StrongBox<Facts> _published = new(new Facts { LastTickUs = clock.NowMicros });

    // When Status first found the ticks missing, and which tick was the last one then. Two readers at once find almost
    // the same moment, so either one's will do.
    private volatile StrongBox<(long LastTickUs, long SeenUs)>? _gap;

    /// <summary>What the server is doing now, from any thread. It never waits for the server or for the pen.</summary>
    public ServerStatus Status
    {
        get
        {
            var facts = _published.Value;
            var nowUs = clock.NowMicros;
            var hasMissedTicks = nowUs - facts.LastTickUs > LongestTickGapUs;
            return new ServerStatus(
                facts.IsPaused, facts.ConnectedKeyId?.ToArray(),
                facts.Pairing == PairingStep.None && nowUs <= facts.CodeUntilUs ? PairingStep.Code : facts.Pairing,
                // A tap's keys count too, for the 2 s rule in our own window: of the two, the later one.
                new[] { pen.LastInputUs, taps?.LastSentUs }.Max(), facts.PairingFailed,
                // Asked again, so that nothing is said between an unlock and the tick that sees it.
                facts.IsDesktopClosed && !desktop.IsOpen,
                facts.IsAwaitingSleep, IsSeenStalled(facts.LastTickUs, nowUs),
                facts.IsWithheld || hasMissedTicks, facts.Withholdings, facts.Sessions, facts.Departures,
                facts.InDoubtBeforeUs, facts.Start, hasMissedTicks);
        }
    }

    /// <summary>Takes the lock. Its end publishes what changed and lets go, also after an exception.</summary>
    private Turn TakeTurn() => new(this);

    // Right after a sleep the ticks are missing too, for the moment until they come again. So a stall is only reported
    // once it has been seen for a while.
    private bool IsSeenStalled(long lastTickUs, long nowUs)
    {
        if (nowUs - lastTickUs <= LongestTickGapUs)
            return false;
        var gap = _gap;
        if (gap?.Value.LastTickUs != lastTickUs)
            _gap = gap = new((lastTickUs, nowUs));
        return nowUs - gap!.Value.SeenUs >= StallShownAfterUs;
    }

    // Under the lock. A packet that changes nothing here allocates nothing.
    private void Publish()
    {
        var facts = new Facts
        {
            IsPaused = _paused,
            ConnectedKeyId = _active?.KeyId,
            Pairing = _pairing switch
            {
                { Allowed: null } => PairingStep.Question,
                not null => PairingStep.Saving,
                null => PairingStep.None,
            },
            CodeUntilUs = _code?.ValidUntilUs,
            PairingFailed = _pairingFailed,
            IsDesktopClosed = _closedTurns >= SettleTurns,
            IsAwaitingSleep = _withheldTurns > SettleTurns,
            IsWithheld = _withheldTurns > 0,
            Withholdings = _withholdings,
            Sessions = _sessions,
            Departures = _departures,
            InDoubtBeforeUs = _inDoubtBeforeUs,
            Start = _active?.Start,
            LastTickUs = _lastTickUs,
        };
        if (facts != _published.Value)
            _published = new(facts);
    }

    private readonly ref struct Turn
    {
        private readonly SessionServer _server;

        public Turn(SessionServer server)
        {
            _server = server;
            server._turn.Enter();
        }

        public void Dispose()
        {
            try
            {
                _server.Publish();
            }
            finally
            {
                _server._turn.Exit();
            }
        }
    }

    /// <summary>What <see cref="Status"/> needs from under the lock. What depends on the time is worked out later.</summary>
    private readonly record struct Facts
    {
        public bool IsPaused { get; init; }

        /// <summary>The session's own array, which nobody changes.</summary>
        public byte[]? ConnectedKeyId { get; init; }

        /// <summary>The question or the saving. A code that is still valid is in <see cref="CodeUntilUs"/>.</summary>
        public PairingStep Pairing { get; init; }

        public long? CodeUntilUs { get; init; }

        public bool PairingFailed { get; init; }

        public bool IsDesktopClosed { get; init; }

        public bool IsAwaitingSleep { get; init; }

        public bool IsWithheld { get; init; }

        public long Withholdings { get; init; }

        public long Sessions { get; init; }

        public long Departures { get; init; }

        public long InDoubtBeforeUs { get; init; }

        public SessionStart? Start { get; init; }

        public long LastTickUs { get; init; }
    }
}
