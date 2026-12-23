#if DEBUG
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

    // How long the sign may take to appear after the yes: a yes from long ago isn't meant any more.
    private const long SignWithinUs = SecondUs;

    private MirrorQuestion? _mirrorQuestion;

    // When the user said yes, while the sign hasn't appeared yet.
    private long? _yesUs;

    /// <summary>The question must be seen: the window comes to the front, wherever it was.</summary>
    public event Action? NeedsAttention;

    /// <summary>The user said yes, and the window has nothing to say.</summary>
    public event Action? MirroringStarted;

    /// <summary>Whether the start option was given.</summary>
    public bool OffersMirroring => _server.Pictures is not null;

    /// <summary>Whether the question could be asked now.</summary>
    public bool CanAskToMirror { get; private set => Set(ref field, value); }

    /// <summary>Whether an iPad may be receiving pictures, or is about to. The sign shows exactly then.</summary>
    public bool IsMirroring { get; private set => Set(ref field, value); }

    /// <summary>What the pictures show, in the words of their source.</summary>
    public string WhatPicturesShow => _server.WhatPicturesShow;

    /// <summary>Whether the question was on the screen long enough for a yes to be meant.</summary>
    public bool MayShowMonitor { get; private set => Set(ref field, value); }

    /// <summary>The question itself, with the iPad's name, which the device chose.</summary>
    public string MirrorTitle { get; private set => Set(ref field, value); } = "";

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
        Notice = PauseShortcut is null ? NeedsShortcut : null;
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
        Reappeared();
        Page = WindowPage.MirrorQuestion;
    }

    /// <summary>
    /// The user's answer. A yes needs two seconds since the question appeared or came back to the front, and a pen that
    /// was still for as long. It only shows the sign: the iPad is offered nothing before <see cref="SignAppeared"/>.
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
    /// The sign has been drawn: now the yes counts, if it still stands. The server asks once more whether the question,
    /// the session and everything else are as they were.
    /// </summary>
    public void SignAppeared()
    {
        // Closes a question that is over, and drops a yes that waited too long.
        FollowMirroring();
        if (_yesUs is null || _mirrorQuestion is not { } question)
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
