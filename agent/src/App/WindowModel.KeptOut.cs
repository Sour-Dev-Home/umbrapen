namespace Umbrapen.App;

/// <summary>
/// What keeps the iPad out although the port is open (docs/own-network-check.md, "What the user sees"). A stranger can
/// cause it as often as they like, so there is a limit for each code and each wait.
/// </summary>
internal sealed partial class WindowModel
{
    // The port breaks and works again within a second or so. This keeps the words from coming and going with it.
    private const long BrokenStaysUs = 10 * SecondUs;

    // For each code and each wait: the first fault at once, and one more that has lasted as long as the words stay.
    private const int MostBroken = 2;

    // The connection looks once a second, and closes a port that only the code needed. Until then, "waiting" is only a
    // leftover of the code.
    private const long CodeEndsUs = 2 * SecondUs;

    private KeptOut _keptOut;

    // What was said for this code or wait.
    private bool _isOutsideTold;
    private bool _isBrokenTold;

    // How often the fault may still be said: a stranger can be its cause.
    private int _brokenLeft;

    // The fault has taken the place of the other message, which comes back after it.
    private bool _isOutsideWaiting;

    // Whether what was said last is new, and not only in the words of another page.
    private bool _isNews;

    // How many had come from outside before this code or wait.
    private long _outsideBefore;
    private long? _brokenSinceUs;
    private long? _brokenAtUs;
    private long? _leftCodeAtUs;

    /// <summary>Why an iPad may not get in: beside the code, after it, or on the first page while it waits. Or nothing.</summary>
    public string? KeptOutText { get; private set => Set(ref field, value); }

    /// <summary>
    /// That "Add iPad" would end the connection of the iPad that has the pen, or nothing. On the list of iPads it stays
    /// until the user leaves that page, so that it comes once at most.
    /// </summary>
    public string? AddingText { get; private set => Set(ref field, value); }

    /// <summary>
    /// The user closed the window. What they could read about a stranger is over; that no iPad can connect still holds.
    /// </summary>
    public void CloseWindow()
    {
        var isRead = Page == WindowPage.Home;
        GoHome();
        if (!isRead)
            return;
        _isOutsideWaiting = false;
        if (_keptOut == KeptOut.FromOutside)
            Say(KeptOut.None);
    }

    // The user asks for a code or a wait: from here on, everything may be said again.
    private void BeginToLetIn()
    {
        _outsideBefore = _connection.Refused.FromOutside;
        (_isOutsideTold, _isBrokenTold, _isOutsideWaiting) = (false, false, false);
        _brokenLeft = MostBroken;
        (_brokenSinceUs, _brokenAtUs, _leftCodeAtUs) = (null, null, null);
        Say(KeptOut.None);
    }

    // What stood beside the code, or after it, goes with it. A fault that lasts may be said once more on the first page.
    private void LeaveCode()
    {
        (_isBrokenTold, _isOutsideWaiting) = (false, false);
        _brokenLeft = 1;
        _leftCodeAtUs = _clock.NowMicros;
        Say(KeptOut.None);
    }

    private void FollowKeptOut()
    {
        var nowUs = _clock.NowMicros;
        var isBroken = _connection.IsBroken;
        if (isBroken)
            _brokenAtUs = nowUs;
        _brokenSinceUs = isBroken ? _brokenSinceUs ?? nowUs : null;
        var isBrokenLately = nowUs - _brokenAtUs < BrokenStaysUs;
        var staysInList = Page == WindowPage.Devices && AddingText is not null;
        AddingText = IsConnected && (isBrokenLately || staysInList) ? ProblemTexts.AddingDisconnects : null;

        var outside = _connection.Refused.FromOutside;
        if (!IsLettingIn)
        {
            _outsideBefore = outside;
            // It is still the same code, but an iPad that came back beside it shows that the port worked.
            (_isBrokenTold, _isOutsideWaiting) = (false, false);
            if (Page is not (WindowPage.Code or WindowPage.Expired))
            {
                _isOutsideTold = false;
                _brokenLeft = MostBroken;
            }

            // When nobody came in time, this may be why.
            var stays = Page == WindowPage.Expired || (Home == HomeState.Idle && _connection.LastEnd == WaitEnd.TimeOver);
            Say(stays ? _keptOut : KeptOut.None);
            return;
        }

        var said = _keptOut;
        // A click on what it advises would disconnect the iPad that has the pen.
        if (said == KeptOut.Broken && (IsConnected || !isBrokenLately))
        {
            said = _isOutsideWaiting ? KeptOut.FromOutside : KeptOut.None;
            _isOutsideWaiting = false;
        }

        var isCodeOver = Page == WindowPage.Code || !(nowUs - _leftCodeAtUs < CodeEndsUs);
        // Only the first one is said at once.
        var isDue = !_isBrokenTold || nowUs - _brokenSinceUs >= BrokenStaysUs;
        if (isBroken && !IsConnected && said != KeptOut.Broken && _brokenLeft > 0 && isDue && isCodeOver)
        {
            _isBrokenTold = true;
            _brokenLeft--;
            _isOutsideWaiting = said == KeptOut.FromOutside;
            _server.Happened?.Invoke(ProblemTexts.EventOf(ConnectionProblem.NotAccepting));
            said = KeptOut.Broken;
        }
        else if (said != KeptOut.Broken && outside > _outsideBefore && !_isOutsideTold)
        {
            _isOutsideTold = true;
            said = KeptOut.FromOutside;
        }

        Say(said);
    }

    // Beside the code also while another iPad has the pen: the user is adding one more.
    private bool IsLettingIn => !IsPaused && Page switch
    {
        WindowPage.Code => !IsBack,
        WindowPage.Expired => false,
        _ => Home is HomeState.Waiting or HomeState.Open,
    };

    private void Say(KeptOut what)
    {
        _isNews = what != _keptOut;
        _keptOut = what;
        KeptOutText = what switch
        {
            KeptOut.FromOutside => ProblemTexts.FromOutside,
            KeptOut.Broken => Page switch
            {
                WindowPage.Code => ProblemTexts.NotAcceptingTheCode,
                WindowPage.Expired => ProblemTexts.NotAcceptingAfterTheCode,
                _ => ProblemTexts.Of(ConnectionProblem.NotAccepting),
            },
            _ => null,
        };
    }
}
