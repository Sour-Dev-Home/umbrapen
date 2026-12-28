using Umbrapen.Platform;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>The time in which an iPad that is already paired can connect without a new code (ADR 0018).</summary>
internal sealed partial class Connection
{
    /// <summary>How long the port stays open for a paired iPad that doesn't come.</summary>
    internal const long WaitingUs = 600_000_000;

    /// <summary>
    /// How long a click may wait for the port to open. The pen is off for up to 60 s after a sleep that Windows gave up.
    /// </summary>
    internal const long ReadyWithinUs = 70_000_000;

    private volatile Waiting? _waiting;

    /// <summary>
    /// Whether somebody asked for a paired iPad, also while the port can't open yet because the pen is off.
    /// </summary>
    public bool IsWaiting => _waiting is not null;

    /// <summary>Until when the port is open for any paired iPad, or null.</summary>
    public long? WaitsUntilUs => _waiting?.UntilUs;

    /// <summary>
    /// Whether the port is open for an iPad that lost its connection, was sent away by a pause or was just paired, and
    /// for no code: what "Stop waiting" ends without a click before it. As the last look found it.
    /// </summary>
    public bool IsAwaiting => _isAwaiting && server.Status.Pairing == PairingStep.None;

    private volatile bool _isAwaiting;
    private volatile WaitEnd _lastEnd;
    private long _sessionsAtClick;

    /// <summary>
    /// Why the last wait ended by itself, as long as nothing has happened since: no "Connect iPad", no "Add iPad", no
    /// pause and no iPad since the click, however short its visit. One can come without the others in the 10 minutes
    /// after a lost connection.
    /// </summary>
    public WaitEnd LastEnd => server.Status.Sessions == Volatile.Read(ref _sessionsAtClick) ? _lastEnd : WaitEnd.None;

    /// <summary>
    /// "Connect iPad": opens the port for 10 minutes for the iPads that are already paired. Nothing happens without
    /// one, while one is connected and while paused.
    /// </summary>
    /// <returns>Why the port can't open, or null.</returns>
    public ConnectionProblem? StartWaiting()
    {
        var asked = Asked();
        lock (_turn)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _lastEnd = WaitEnd.None;
            if (server.Status.IsPaused)
                return null;
            // Now: the next check would close the new wait for a pause that is already over. An iPad that was to come
            // back after it is one of those that are waited for.
            if (_pauses.Take().Stop)
                Close();
            // Without a usable network, as the Wi-Fi right after a sleep, the one that is there at the opening counts.
            AskToWait(asked with { Network = (Find() as HomeNetwork.Found)?.Adapter });
            return OpenWhenAllowed();
        }
    }

    /// <summary>
    /// The same for the start of Umbrapen, without waiting for Windows: the next <see cref="Tick"/> opens the port, once
    /// the desktop is open. A lock before that calls it off. A build that can't listen doesn't try: nobody asked, so
    /// nobody should hear what is missing.
    /// </summary>
    public void StartWaitingSoon()
    {
        if (!parts.HasListener)
            return;
        var asked = Asked();
        lock (_turn)
            AskToWait(asked);
    }

    /// <summary>
    /// "Stop waiting": closes the port and forgets every iPad that was waited for. One that has connected in the
    /// meantime, while the wait or its own time still held, stays. A pairing code is left alone.
    /// </summary>
    public void StopWaiting()
    {
        lock (_turn)
        {
            // Also when the port stays or is closed already: a return that no look has seen must not open it.
            _pauses.Cancel();
            var waiting = _waiting;
            var status = server.Status;
            if (waiting is null && (Port is null || status.Pairing != PairingStep.None))
                return;
            _waiting = null;
            var isStaying = status is { ConnectedKeyId: not null, Start: { } start }
                && (waiting is null ? IsLetInWithoutWait(start) : IsLetInBy(waiting, status));
            if (isStaying)
            {
                // Only that one is still expected, also for the next look, which would cut one that nothing let in.
                _expected.Clear();
                Expect(status);
                _isAwaiting = false;
            }
            // Without a wait, the next look judges one that nothing let in.
            else if (waiting is not null || status.ConnectedKeyId is null)
            {
                CloseWithoutGoodbye();
            }
        }
    }

    /// <summary>
    /// The click as it was made: read it before taking the lock, which another thread can hold for long. The user may
    /// be gone when it lets go.
    /// </summary>
    private Waiting Asked()
    {
        var status = server.Status;
        return new Waiting(clock.NowMicros, status.Departures, status.Withholdings, status.Sessions);
    }

    private void AskToWait(Waiting asked)
    {
        if (server.Status.ConnectedKeyId is not null || Keys().Count == 0)
            return;
        Volatile.Write(ref _sessionsAtClick, asked.Sessions);
        _waiting = asked;
    }

    /// <summary>
    /// Why this wait can't go on, or None. With an iPad: why it was over when that one came, because nothing ends it
    /// after that.
    /// </summary>
    private WaitEnd WhyOver(Waiting waiting, ServerStatus status)
    {
        var then = status.Start
            ?? new SessionStart(clock.NowMicros, status.Departures, status.Withholdings, status.InDoubtBeforeUs);
        var isOld = then.AtUs - waiting.AskedUs > ReadyWithinUs;
        if (then.Departures != waiting.Departures || waiting.AskedUs < then.InDoubtBeforeUs
            // News of a sleep that comes so long after the click is about a later one.
            || (waiting.UntilUs is not null && isOld && then.Withholdings != waiting.Withholdings))
        {
            return WaitEnd.Interrupted;
        }

        if (waiting.UntilUs is not null || !isOld)
            return WaitEnd.None;
        // The PC was ready once, and then something put the wait off.
        return waiting.HasBegun ? WaitEnd.Interrupted : WaitEnd.NotReady;
    }

    /// <summary>
    /// Whether an iPad is connected that this wait let in, or that would have got in without it. Then it counts as seen
    /// when it came. The others came only because nobody had looked yet since a lock or a sleep ended the wait.
    /// </summary>
    private bool IsLetInBy(Waiting waiting, ServerStatus status)
    {
        if (status is not { ConnectedKeyId: not null, Start: { } start }
            || (WhyOver(waiting, status) != WaitEnd.None && !IsLetInWithoutWait(start)))
        {
            return false;
        }

        Expect(status);
        return true;
    }

    /// <summary>Gives the connected iPad its time, from when it came.</summary>
    private void Expect(ServerStatus status)
    {
        // Not now: it may be from before a sleep, and only the server's next tick ends it. With the pen taken away, as
        // in the second after an unlock, only the short time follows.
        if (status is { ConnectedKeyId: { } connected, Start: { } start })
        {
            _expected[Convert.ToHexString(connected)] =
                new Expected(start.AtUs, status.IsWithheld ? null : start.Withholdings);
        }
    }

    /// <summary>The window says why that iPad was cut, as if none had come since the click.</summary>
    private void SayInterrupted(ServerStatus status)
    {
        Volatile.Write(ref _sessionsAtClick, status.Sessions);
        _lastEnd = WaitEnd.Interrupted;
    }

    /// <summary>
    /// Closes the port as if the connection to an iPad had broken. It may be the user's own, a second too early, and
    /// the Safari page forgets its key after a goodbye.
    /// </summary>
    private void CloseWithoutGoodbye()
    {
        try
        {
            Close(ByeReason.None);
        }
        finally
        {
            // Also when the pen couldn't be lifted.
            _pauses.Forget();
        }
    }

    /// <summary>Opens the port that was asked for. After a lock that is only just over, a later check does it.</summary>
    private ConnectionProblem? OpenWhenAllowed()
    {
        // A pause ends the wait a moment later (Tick), but the port must not open for that moment.
        if (_waiting is not { UntilUs: null } asked || server.Status is { IsPaused: true } or { IsWithheld: true })
            return null;
        var isWaiting = false;
        var before = Port;
        try
        {
            // The click may have waited for this connection's lock.
            _lastEnd = WhyOver(asked, server.Status);
            if (_lastEnd != WaitEnd.None)
                return null;
            // Before the port is open: from then on only a saved key ID gets an answer.
            server.ForgetPairingCode();
            if (Open(asked.Network) is { } problem)
            {
                return problem == ConnectionProblem.NetworkChanged
                    ? ConnectionProblem.NetworkChangedWhileWaiting
                    : problem;
            }

            // Before anything below returns: a key that a later look takes for a new one gets 2 minutes.
            KnowKeys(Keys());
            // Again, because Windows can take long to answer and the user may be gone by now.
            var status = server.Status;
            _lastEnd = WhyOver(asked, status);
            if (_lastEnd != WaitEnd.None)
            {
                if (status.Start is { } start && !IsLetInWithoutWait(start))
                    SayInterrupted(status);
                return null;
            }

            if (status.IsPaused)
                return null;
            if (status.IsWithheld)
            {
                // The click stays, for a later check. A port from before it may still be there for an iPad that lost its
                // connection. None: one that connects in this moment keeps its key.
                if (Port != before && server.Status.ConnectedKeyId is null)
                    Close(ByeReason.None);
                _waiting = asked with { Withholdings = status.Withholdings };
                isWaiting = true;
                return null;
            }

            _waiting = asked with { UntilUs = clock.NowMicros + WaitingUs, Network = _adapter, HasBegun = true };
            isWaiting = true;
            return null;
        }
        finally
        {
            // Also when Windows fails in a way that nobody expected: a later check must not open the port after all.
            if (!isWaiting)
            {
                _waiting = null;
                if (_lastEnd == WaitEnd.None)
                {
                    Close();
                    _pauses.Forget();
                }
                // As in FollowWaiting: the port from before the click stays for an iPad that has just lost its connection.
                else if (!IsAnyExpected(Keys(), clock.NowMicros))
                {
                    CloseWithoutGoodbye();
                }
            }
        }
    }

    /// <summary>
    /// Ends the wait after a lock or a sleep, as those end a pairing code (threat 30), and opens the port that was asked
    /// for. News of a sleep or a lock that was over before the click only puts the wait off until the pen is free again.
    /// </summary>
    private void FollowWaiting()
    {
        var status = server.Status;
        if (_waiting is { } waited && status.ConnectedKeyId is not null)
        {
            // An iPad came, so nothing that happens now ends the wait for it.
            _waiting = null;
            if (!IsLetInBy(waited, status))
            {
                SayInterrupted(status);
                CloseWithoutGoodbye();
            }
        }

        if (_waiting is { } waiting)
        {
            // Before the port opens for nobody: the last iPad may be gone since the click.
            var isForNobody = Keys().Count == 0;
            var (why, withholdings) = (WhyOver(waiting, status), status.Withholdings);
            if (isForNobody || why != WaitEnd.None)
            {
                _waiting = null;
                if (!isForNobody && !status.IsPaused)
                    _lastEnd = why;
                // With an open port, the time of an iPad from before goes on.
                if (Port is null)
                    _pauses.Forget();
                // Here, and not once this look is through: one that connects meanwhile would be taken for a rightful one.
                else if (!IsAnyExpected(Keys(), clock.NowMicros))
                    CloseWithoutGoodbye();
            }
            else if (withholdings != waiting.Withholdings)
            {
                _waiting = waiting with { Withholdings = withholdings, UntilUs = null };
            }
        }

        if (OpenWhenAllowed() is { } problem)
            onLost(problem);
    }

    /// <param name="AskedUs">When the user, or the start, asked.</param>
    /// <param name="Departures">What the server had counted then.</param>
    /// <param name="Withholdings">What it had counted at the last look.</param>
    /// <param name="Sessions">How many pen sessions there had been then.</param>
    /// <param name="UntilUs">Null until the port is open.</param>
    /// <param name="Network">The only one that will do: that of the click, or where the port was open. Null for any.</param>
    /// <param name="HasBegun">Whether the port was open for it once.</param>
    private sealed record Waiting(
        long AskedUs, long Departures, long Withholdings, long Sessions, long? UntilUs = null,
        NetworkAdapter? Network = null, bool HasBegun = false);
}
