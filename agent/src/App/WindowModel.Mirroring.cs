#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// The window's part in mirroring (ADR 0016, step 3), in development builds only: the question, and what the sign
/// needs.
/// </summary>
internal sealed partial class WindowModel
{
    // ADR 0015, "The question on the PC": longer than for a pairing, because this gives more away.
    private const long ReadFirstUs = 2 * SecondUs;

    private const string NeedsShortcut =
        "Mirroring can't start, because another program uses " + Shortcut + ", the quickest way to stop it.";

    private const string CannotMirror =
        "Mirroring can't start now. Wait until your iPad is connected and the pen draws, then try again.";

    private const string NoSign = "Mirroring didn't start, because its sign didn't appear in time. Please try again.";

    private const string NotKeptOut =
        "Mirroring can't start, because Windows wouldn't keep this window out of the pictures. A pairing code could be seen in them.";

    private const string NoReach =
        "Mirroring can't start, because the main monitor is rotated or has changed since Umbrapen started. "
        + "It works after a restart of Umbrapen, on a monitor that isn't rotated.";

    // How long the sign may take to appear after the yes: a yes from long ago isn't meant any more.
    private const long SignWithinUs = SecondUs;

    // Windows may take the sign off the screen in passing, as when it changes between virtual desktops
    // [NEEDS VERIFICATION]. Longer than this doesn't count as passing. MirrorSign looks every quarter of a second.
    private const long SignPassesWithinUs = 500_000;

    private MirrorQuestion? _mirrorQuestion;

    // When the user said yes, while the sign hasn't appeared yet.
    private long? _yesUs;

    // Whether MirrorSignText says that the iPad sees the screen, and whether it was asked to catch up. For the thread
    // that sends the pictures.
    private volatile bool _signSaysSeen = true;
    private int _isCatchingUp;

    // Since when the sign has had a fault that may pass, or null.
    private long? _signFaultUs;

    /// <summary>
    /// Keeps the window out of pictures of the screen; false when Windows refused. The window sets it. Without it
    /// mirroring doesn't start, because the window shows the pairing code and the questions.
    /// </summary>
    public Func<bool> KeepsOutOfCaptures { private get; set; } = () => false;

    /// <summary>The question must be seen: the window comes to the front, wherever it was.</summary>
    public event Action? NeedsAttention;

    /// <summary>The user said yes, and the window has nothing to say.</summary>
    public event Action? MirroringStarted;

    /// <summary>Whether the start option was given.</summary>
    public bool OffersMirroring => _server.Pictures is not null;

    /// <summary>Whether the question could be asked now.</summary>
    public bool CanAskToMirror { get; private set => Set(ref field, value); }

    /// <summary>
    /// Whether an iPad may be receiving pictures, is about to, or may get some again without a question. The sign shows
    /// exactly then.
    /// </summary>
    public bool IsMirroring { get; private set => Set(ref field, value); }

    /// <summary>What the sign says.</summary>
    public string MirrorSignText { get; private set => Set(ref field, value); } = InWords(MirrorState.Running);

    /// <summary>What the pictures show, in the words of their source.</summary>
    public string WhatPicturesShow => _server.WhatPicturesShow;

    /// <summary>Whether the question was on the screen long enough for a yes to be meant.</summary>
    public bool MayShowMonitor { get; private set => Set(ref field, value); }

    /// <summary>The question itself, with the iPad's name, which the device chose.</summary>
    public string MirrorTitle { get; private set => Set(ref field, value); } = "";

    /// <summary>The monitor that a yes agrees to show, in words.</summary>
    public string MirrorArea { get; private set => Set(ref field, value); } = "";

    /// <summary>
    /// Brings the window to the front and asks. Only the user at the PC gets here: no message of an iPad does, and the
    /// pen is refused.
    /// </summary>
    public void AskToMirror()
    {
        NeedsAttention?.Invoke();
        // One question at a time. A code isn't one, but must not be lost by a click elsewhere.
        if (Page is WindowPage.Code or WindowPage.Question or WindowPage.Saving or WindowPage.MirrorQuestion)
            return;
        GoHome();
        Refresh();
        // Before the check, so that no input falls between the two.
        var fromUs = _clock.NowMicros;
        if (!CanAskToMirror || !MayChangeAccess(PenGuard.PutItDown))
            return;
        Notice = PauseShortcut is null ? NeedsShortcut
            : !KeepsOutOfCaptures() ? NotKeptOut
            : _server.Reach is null ? NoReach
            : null;
        if (Notice is not null)
            return;
        EndSession(() => _mirrorQuestion = _server.AskToMirror());
        Pen.Guard.WasBusy(fromUs);
        if (_mirrorQuestion is null)
        {
            Notice ??= CannotMirror;
            return;
        }

        MirrorTitle = $"Show the main monitor on \"{Devices.FirstOrDefault(IsConnectedNow)?.Name}\"?";
        MirrorArea = InWords(_mirrorQuestion.Agreed);
        Reappeared();
        Page = WindowPage.MirrorQuestion;
    }

    /// <summary>
    /// The user's answer. A yes needs two seconds since the question appeared or came back to the front, and a pen that
    /// was still for as long. It only shows the sign: the iPad is offered nothing before <see cref="SignLooked"/> finds it.
    /// </summary>
    public void AnswerMirroring(bool show)
    {
        if (!show)
        {
            GoHome();
            return;
        }

        FollowMirroring();
        if (_mirrorQuestion is null || !MayShowMonitor || !MayChangeAccess(PenGuard.PutItDown))
            return;
        _yesUs = _clock.NowMicros;
        FollowMirroring();
    }

    /// <summary>
    /// Somebody looked at the sign, which had been drawn by then. The first time that nothing is wrong, the yes counts.
    /// After that, whatever is wrong ends the pictures: at once, or after half a second when it may pass by itself.
    /// </summary>
    public void SignLooked(SignFault fault)
    {
        // Closes a question that is over, and drops a yes that waited too long.
        FollowMirroring();
        if (_yesUs is not null)
        {
            if (fault == SignFault.None)
                SignAppeared();
            return;
        }

        // Also while it is paused or the iPad is away: then there is no connection, but the sign counts all the same.
        if (!_server.IsMirroringAgreed)
            return;
        if (fault == SignFault.None)
        {
            _signFaultUs = null;
            _server.SignSeen();
            return;
        }

        var nowUs = _clock.NowMicros;
        _signFaultUs ??= nowUs;
        if (fault is SignFault.NotOnTop or SignFault.Cloaked && nowUs - _signFaultUs < SignPassesWithinUs)
            return;
        StopMirroring();
        Report($"Mirroring stopped, because its sign {InWords(fault)}. The pen still works.");
    }

    // The yes counts now, if it still stands. The server asks once more whether the question, the session, the monitor
    // and everything else are as they were.
    private void SignAppeared()
    {
        _signFaultUs = null;
        if (_mirrorQuestion is not { } question)
            return;
        var fromUs = _clock.NowMicros;
        (_yesUs, _mirrorQuestion) = (null, null);
        var isOffered = false;
        EndSession(() => isOffered = _server.AnswerMirroring(question, show: true));
        Pen.Guard.WasBusy(fromUs);
        GoHome();
        Refresh();
        if (!isOffered)
            Notice ??= CannotMirror;
        else if (Notice is null && SaveText is null && PenOffText is null)
            MirroringStarted?.Invoke();
    }

    /// <summary>Ends the pictures at once. Anyone may, the pen too, and the pen goes on.</summary>
    public void StopMirroring()
    {
        _server.StopPictures();
        if (_yesUs is not null)
            GoHome();
        FollowMirroring();
    }

    /// <summary>
    /// Whether the sign says that the iPad sees the screen. If not, it catches up at once, without anybody waiting for
    /// it. From any thread.
    /// </summary>
    /// <param name="post">Runs something on the window's thread later.</param>
    public bool SignSaysSeen(Action<Action> post)
    {
        if (_signSaysSeen)
            return true;
        if (Interlocked.Exchange(ref _isCatchingUp, 1) == 0)
            post(CatchUp);
        return false;

        void CatchUp()
        {
            Volatile.Write(ref _isCatchingUp, 0);
            FollowMirroring();
        }
    }

    /// <summary>Windows changed something about its monitors. Never waits for the server.</summary>
    public void ScreenChanged() => _server.ScreenChanged();

    private static string InWords(SignFault fault) => fault switch
    {
        SignFault.Hidden => "was hidden",
        SignFault.Minimised => "was minimised",
        SignFault.OffTheMonitor => "wasn't on the main monitor",
        SignFault.NotOnTop => "didn't stay on top of other windows",
        SignFault.Cloaked => "was kept off the screen by Windows",
        _ => "couldn't be checked",
    };

    // Before the offer, and after the end until the connection is cut, the iPad counts as seeing the screen.
    private static string InWords(MirrorState state) => state switch
    {
        MirrorState.Paused => "Paused. A touch on the iPad shows this screen again.",
        MirrorState.Away => "iPad lost. It sees this screen again if it is back within a minute.",
        MirrorState.AwayPaused =>
            "iPad lost while paused. If it is back within a minute, a touch on it shows this screen again.",
        _ => "iPad sees this screen.",
    };

    private static string InWords(MirrorScope agreed)
    {
        var all = agreed.Monitor.Edges;
        return $"That is all of the main monitor, {all.Width} × {all.Height} pixels. No other monitor is shown.";
    }

    private bool IsConnectedNow(DeviceRow device) => device.KeyId.Span.SequenceEqual(_server.Status.ConnectedKeyId);

    partial void FollowMirroring()
    {
        // The server closed it: a minute went by, or something came that would have ended mirroring.
        if (Page == WindowPage.MirrorQuestion && !_server.IsAskingToMirror)
            GoHome();
        if (_yesUs is { } yesUs && _clock.NowMicros - yesUs >= SignWithinUs)
        {
            GoHome();
            Notice = NoSign;
        }

        // First, so that a new sign opens with its words.
        var state = _server.MirrorState;
        var saysSeen = state is MirrorState.None or MirrorState.Running;
        // True only while the words are there: taken back before they go, and given after they came.
        _signSaysSeen &= saysSeen;
        MirrorSignText = InWords(state);
        _signSaysSeen = saysSeen;
        IsMirroring = _yesUs is not null || _server.IsMirroring;
        CanAskToMirror = OffersMirroring && IsConnected && !IsPaused && !IsMirroring;
        MayShowMonitor = Page == WindowPage.MirrorQuestion && _yesUs is null
            && _clock.NowMicros - _askedUs >= ReadFirstUs;
    }

    partial void CancelMirrorQuestion()
    {
        _yesUs = null;
        if (_mirrorQuestion is not { } question)
            return;
        _mirrorQuestion = null;
        _server.AnswerMirroring(question, show: false);
    }
}
#endif
