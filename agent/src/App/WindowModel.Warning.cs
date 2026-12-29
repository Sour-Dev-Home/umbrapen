namespace Umbrapen.App;

/// <summary>
/// A question's yes waits until the end of its warning was in view: with large text on a small monitor it may be below the
/// part that shows. Only the page knows that, and says it here.
/// </summary>
internal sealed partial class WindowModel
{
    // The window may still grow for the question.
    private const long HintAfterUs = 3 * SecondUs / 10;

    private WarningPlace _warning;
    private long _warningSinceUs;

    /// <summary>Whether the warning of the pairing question was in view, so that a yes can count.</summary>
    public bool MayAllow { get; private set => Set(ref field, value); }

    /// <summary>Why the yes can't be pressed yet and what to do, or null.</summary>
    public string? ScrollHint { get; private set => Set(ref field, value); }

    /// <summary>
    /// Where the end of the open question's warning is now. Once it was in view, that holds until the next question.
    /// </summary>
    public void WarningLooked(WarningPlace place)
    {
        if (Page is not (WindowPage.Question or WindowPage.MirrorQuestion)
            || _warning == WarningPlace.InView || _warning == place)
        {
            return;
        }

        _warning = place;
        FollowWarning();
    }

    // While no question's page is open, before one and after one, so that nothing of the one before counts. At once, not
    // only at the next Refresh.
    private void WarningIsNew()
    {
        (_warning, _warningSinceUs) = (WarningPlace.Unknown, _clock.NowMicros);
        (MayAllow, MayShowMonitor) = (false, false);
    }

    private void FollowWarning()
    {
        MayAllow = Page == WindowPage.Question && _warning == WarningPlace.InView;
        MayShowMonitor = Page == WindowPage.MirrorQuestion && _yesUs is null && _warning == WarningPlace.InView
            && _clock.NowMicros - _askedUs >= ReadFirstUs;
        ScrollHint = Page is not (WindowPage.Question or WindowPage.MirrorQuestion)
            || _clock.NowMicros - _warningSinceUs < HintAfterUs ? null
            : _warning switch
            {
                WarningPlace.Below => "Scroll down to read the warning first.",
                WarningPlace.Above => "Scroll up to read the warning first.",
                _ => null,
            };
    }
}
