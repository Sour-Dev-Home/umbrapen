namespace Umbrapen.App;

/// <summary>What the first page says, and the ways from page to page.</summary>
internal sealed partial class WindowModel
{
    public HomeState Home
    {
        get;
        private set
        {
            // These two have the same buttons.
            var isSame = value == field
                || (value is HomeState.Idle or HomeState.Open && field is HomeState.Idle or HomeState.Open);
            if (!isSame)
                _homeSinceUs = _clock.NowMicros;
            Set(ref field, value);
        }
    }

    // Since when the first page has the buttons that it has now.
    private long _homeSinceUs;

    /// <summary>
    /// Whether a button has only just taken the place of another one. The second click of a double-click was meant for
    /// the one before.
    /// </summary>
    private bool IsButtonNew => _clock.NowMicros - _homeSinceUs < TooSoonUs;

    /// <summary>The first page's headline: whether the pen draws, or what is missing for it.</summary>
    public string HomeTitle { get; private set => Set(ref field, value); } = "";

    /// <summary>The words below it.</summary>
    public string HomeText { get; private set => Set(ref field, value); } = "";

    /// <summary>Whether an iPad is paired: before that, the first page has only one thing to do.</summary>
    public bool HasDevices { get; private set => Set(ref field, value); }

    /// <summary>Whether the page is on paper and not on plum.</summary>
    public bool IsPaperPage { get; private set => Set(ref field, value); }

    /// <summary>Shows the paired iPads.</summary>
    public void OpenDevices() => Page = WindowPage.Devices;

    /// <summary>Shows the pen's feel.</summary>
    public void OpenPen() => LeavePenFor(WindowPage.Pen);

    /// <summary>Shows how light and how hard a press counts.</summary>
    public void OpenPenPress() => LeavePenFor(WindowPage.PenPress);

    /// <summary>Shows the finger taps and the iPad's buttons.</summary>
    public void OpenPenButtons() => LeavePenFor(WindowPage.PenButtons);

    /// <summary>Shows how fingers move the part of the screen that the iPad covers.</summary>
    public void OpenPenView() => LeavePenFor(WindowPage.PenView);

#if DEBUG
    /// <summary>Shows the delay table, in development builds.</summary>
    public void OpenMeasurements()
    {
        if (Delay is not null)
            Page = WindowPage.Measurements;
    }
#endif

    // As when the pen's pages are left altogether: a drag under way is given up, and anything else is kept.
    private void LeavePenFor(WindowPage page)
    {
        Pen.Leave();
        Page = page;
    }

    private static bool IsOnPaper(WindowPage page) => page is WindowPage.Devices or WindowPage.Pen
        or WindowPage.PenPress or WindowPage.PenButtons or WindowPage.PenView
#if DEBUG
        or WindowPage.Measurements or WindowPage.MirrorQuestion
#endif
        or WindowPage.Report;

    /// <param name="connectedName">The connected iPad's name as the list shows it, or null.</param>
    private void FollowHome(string? connectedName)
    {
        HasDevices = Devices.Count > 0;
        Home = IsPaused ? HomeState.Paused
            : connectedName is not null ? HomeState.Connected
            : !HasDevices ? HomeState.Add
            : WaitingText is not null ? HomeState.Waiting
            : _connection.IsOpen ? HomeState.Open
            : HomeState.Idle;
        (HomeTitle, HomeText) = Home switch
        {
            HomeState.Paused => ("Paused", "The pen does nothing on this PC."),
            // PenOffText says why not, below.
            HomeState.Connected => (
                PenOffText is null ? "Ready to draw" : "Not ready to draw", $"{connectedName} is connected."),
            HomeState.Waiting => ("Waiting for your iPad", WaitingText!),
            HomeState.Open => ("Waiting for your iPad", OpenOnTheIPad),
            HomeState.Idle when WhyStopped(_connection.LastEnd) is { } why => (
                "Stopped waiting", $"{why} Click Connect iPad to try again."),
            HomeState.Idle => ("No iPad is connected", "Connect one that is paired, or add a new one."),
            _ => ("Add your iPad", "Draw in any Windows program with your Pencil."),
        };
    }
}
