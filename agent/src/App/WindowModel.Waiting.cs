using System.Globalization;

namespace Umbrapen.App;

/// <summary>"Connect iPad": the wait for an iPad that is already paired (ADR 0018).</summary>
internal sealed partial class WindowModel
{
    /// <summary>Whether "Connect iPad" would do anything now.</summary>
    public bool CanConnect { get; private set => Set(ref field, value); }

    /// <summary>That the PC waits for a paired iPad, for how long and what to do on it, or nothing.</summary>
    public string? WaitingText { get; private set => Set(ref field, value); }

    /// <summary>Opens the port for the iPads that are already paired, or says why that isn't possible.</summary>
    public void ConnectDevice()
    {
        Refresh();
        // Before the check, so that no input falls between the two.
        var fromUs = _clock.NowMicros;
        if (!CanConnect || !MayChangeAccess(PenGuard.PutItDown))
            return;
        Notice = null;
        // On another thread, as in AddDevice.
        var problem = Task.Run(_connection.StartWaiting).GetAwaiter().GetResult();
        Pen.Guard.WasBusy(fromUs);
        if (problem is { } why)
            Explain(why);
        Refresh();
    }

    /// <summary>Ends the wait. It only takes access away, so it works right after pen input too.</summary>
    public void StopWaiting()
    {
        // Closing the port can take 2 s, and a click made in that time is handled only afterwards.
        var fromUs = _clock.NowMicros;
        Task.Run(_connection.StopWaiting).GetAwaiter().GetResult();
        Pen.Guard.WasBusy(fromUs);
        Refresh();
    }

    private void FollowWaiting()
    {
        // The connection looks only once a second, and a pause or an iPad ends the wait at once.
        var leftUs = IsPaused || IsConnected ? null : _connection.WaitsUntilUs - _clock.NowMicros;
        var left = TimeSpan.FromSeconds(Math.Max(0, ((leftUs ?? 0) + SecondUs - 1) / SecondUs));
        WaitingText = leftUs is null
            ? null
            : $"Waiting for a paired iPad for another {left.ToString(@"m\:ss", CultureInfo.InvariantCulture)}. "
                + "On the iPad, go back to Umbrapen's page without reloading it. If that page asks for a new code, "
                + "choose Add iPad.";
        CanConnect = !IsPaused && !IsConnected && leftUs is null && Devices.Count > 0;
    }
}
