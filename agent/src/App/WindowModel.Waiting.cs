namespace Umbrapen.App;

/// <summary>"Connect iPad": the wait for an iPad that is already paired (ADR 0018).</summary>
internal sealed partial class WindowModel
{
    /// <summary>Whether "Connect iPad" would do anything now.</summary>
    public bool CanConnect { get; private set => Set(ref field, value); }

    private const string OpenOnTheIPad = "Open Umbrapen on your iPad.";

    // Only a development build serves the Safari page, where reloading loses the key.
#if DEBUG
    private const string ForTheTestPage = " On the test page, don't reload it.";
#else
    private const string ForTheTestPage = "";
#endif

    // Nobody new gets in until Windows answers again (spec-v0 §6, "When the port is open").
    private const string HeldUpTitle = "Not ready for your iPad";
    private const string HeldUpWords = "Windows is slow to answer right now. Your iPad can connect as soon as it does.";

    /// <summary>What to do on a paired iPad while the PC waits for it, or nothing.</summary>
    public string? WaitingText { get; private set => Set(ref field, value); }

    /// <summary>
    /// Opens the port for the iPads that are already paired, or says why that isn't possible. Not right after its button
    /// took the place of "Stop waiting" or "Go on".
    /// </summary>
    public void ConnectDevice()
    {
        // Before Refresh: a change that only it finds wasn't on the screen yet, and must not swallow the click.
        if (IsButtonNew)
            return;
        Refresh();
        // Before the check, so that no input falls between the two.
        var fromUs = _clock.NowMicros;
        if (!CanConnect || !MayChangeAccess(PenGuard.PutItDown))
            return;
        Notice = null;
        BeginToLetIn();
        // On another thread, as in AddDevice.
        var problem = Task.Run(_connection.StartWaiting).GetAwaiter().GetResult();
        Guard.WasBusy(fromUs);
        if (problem is { } why)
            Explain(why);
        Refresh();
    }

    /// <summary>
    /// Ends the wait. It only takes access away, so it works right after pen input too. But not right after its button
    /// took the place of "Connect iPad".
    /// </summary>
    public void StopWaiting()
    {
        if (IsButtonNew)
            return;
        // Closing the port can take 2 s, and a click made in that time is handled only afterwards.
        var fromUs = _clock.NowMicros;
        Task.Run(_connection.StopWaiting).GetAwaiter().GetResult();
        Guard.WasBusy(fromUs);
        Refresh();
    }

    private static string? WhyStopped(WaitEnd end) => end switch
    {
        WaitEnd.TimeOver => $"No iPad connected within {Connection.WaitingUs / (60 * SecondUs)} minutes.",
        WaitEnd.Interrupted => "The PC was locked, asleep or busy, or Windows asked for permission.",
        WaitEnd.NotReady => "The PC wasn't ready for over a minute.",
        _ => null,
    };

    private void FollowWaiting(bool isHeldUp)
    {
        // The connection looks only once a second, and a pause or an iPad ends the wait at once.
        // After a click, or for an iPad that just lost its connection: the same words and buttons.
        var isWaiting = !IsPaused && !IsConnected && (_connection.IsWaiting || _connection.IsAwaiting);
        WaitingText = !isWaiting ? null : isHeldUp ? HeldUpWords : OpenOnTheIPad + ForTheTestPage;
        CanConnect = !IsPaused && !IsConnected && !isWaiting && Devices.Count > 0;
    }
}
