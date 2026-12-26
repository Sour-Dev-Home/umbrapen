namespace Umbrapen.App;

/// <summary>The time in which an iPad that is already paired can connect without a new code (ADR 0018).</summary>
internal sealed partial class Connection
{
    /// <summary>How long the port stays open for a paired iPad that doesn't come.</summary>
    internal const long WaitingUs = 600_000_000;

    private volatile Waiting? _waiting;

    /// <summary>Until when the port is open for any paired iPad, or null.</summary>
    public long? WaitsUntilUs => _waiting?.UntilUs;

    private volatile bool _timeRanOut;

    /// <summary>
    /// Whether the last wait closed the port because its time was over, and nothing has happened since: no "Connect
    /// iPad", no "Add iPad" and no pause. An iPad can't connect without one of those.
    /// </summary>
    public bool TimeRanOut => _timeRanOut;

    /// <summary>
    /// "Connect iPad": opens the port for 10 minutes for the iPads that are already paired. Nothing happens without
    /// one, while one is connected and while paused.
    /// </summary>
    /// <returns>Why the port can't open, or null.</returns>
    public ConnectionProblem? StartWaiting()
    {
        lock (_turn)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _timeRanOut = false;
            if (server.Status.IsPaused)
                return null;
            // Now: the next check would close the new wait for a pause that is already over. An iPad that was to come
            // back after it is one of those that are waited for.
            if (_pauses.Take().Stop)
                Close();
            AskToWait();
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
        lock (_turn)
            AskToWait();
    }

    /// <summary>"Stop waiting": closes the port, unless an iPad has connected in the meantime.</summary>
    public void StopWaiting()
    {
        lock (_turn)
        {
            if (_waiting is null)
                return;
            _waiting = null;
            // Closing would say goodbye to an iPad that is connected, and it then forgets its key.
            if (server.Status.ConnectedKeyId is null)
            {
                Close();
                _pauses.Forget();
            }
        }
    }

    private void AskToWait()
    {
        var status = server.Status;
        if (status.ConnectedKeyId is null && Keys().Count > 0)
            _waiting = new Waiting(status.Withholdings, UntilUs: null);
    }

    /// <summary>Opens the port that was asked for. After a lock that is only just over, a later check does it.</summary>
    private ConnectionProblem? OpenWhenAllowed()
    {
        // A pause ends the wait a moment later (Tick), but the port must not open for that moment.
        if (_waiting is not { UntilUs: null } asked || server.Status is { IsPaused: true } or { IsWithheld: true })
            return null;
        var isWaiting = false;
        try
        {
            // Before the port is open: from then on only a saved key ID gets an answer.
            server.ForgetPairingCode();
            if (Open() is { } problem)
            {
                return problem == ConnectionProblem.NetworkChanged
                    ? ConnectionProblem.NetworkChangedWhileWaiting
                    : problem;
            }

            _knownKeys = Keys();
            _waiting = asked with { UntilUs = clock.NowMicros + WaitingUs };
            isWaiting = true;
            return null;
        }
        finally
        {
            // Also when Windows fails in a way that nobody expected: a later check must not open the port after all.
            if (!isWaiting)
            {
                Close();
                _pauses.Forget();
            }
        }
    }

    /// <summary>
    /// Ends the wait after a lock or a sleep, as those end a pairing code (threat 30), and opens the port that the start
    /// asked for.
    /// </summary>
    private void FollowWaiting()
    {
        if (_waiting is { } waiting && waiting.Withholdings != server.Status.Withholdings)
        {
            _waiting = null;
            // With an open port, the 2 minutes of an iPad from an earlier pause go on.
            if (_port is null)
                _pauses.Forget();
        }

        if (OpenWhenAllowed() is { } problem)
            onLost(problem);
    }

    /// <param name="Withholdings">What the server had counted when the user, or the start, asked.</param>
    /// <param name="UntilUs">Null until the port is open.</param>
    private sealed record Waiting(long Withholdings, long? UntilUs);
}
