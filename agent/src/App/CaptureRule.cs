using Umbrapen.Core;

namespace Umbrapen.App;

/// <summary>
/// When the window is left out of screenshots, recordings, screen shares and the iPad's pictures, for two reasons: a
/// pairing code or the "Allow" question shows, or mirroring is asked about, runs, is paused or may go on (ADR 0016 and
/// 0020). It comes back only when neither holds. Used by the window's thread only.
/// </summary>
internal sealed class CaptureRule(IClock clock)
{
    // The first frame signal may come before the old page is drawn away [NEEDS VERIFICATION], so the second
    // one counts.
    private const int FramesToDrawAway = 2;

    // WPF hands a drawn frame to Windows on a thread of its own, and nothing here says when it is on the screen
    // [NEEDS VERIFICATION]. Half a second is far more than a frame takes, and costs only a late screenshot.
    private const long ReachScreenUs = 500_000;

    private bool _isSecretShown;
    private bool _isMirroring;
    private bool _isKeptOut;
    private int _frames;
    private long? _drawnUs;

    /// <summary>
    /// Keeps the window out (true) or lets it back in (false); false when Windows refused. The window sets it.
    /// </summary>
    public Func<bool, bool> Apply { private get; set; } = _ => false;

    /// <summary>
    /// Called when <see cref="AwaitsFrames"/> became true although the page stays the same. The window sets it.
    /// </summary>
    public Action FramesWanted { private get; set; } = () => { };

    /// <summary>A code or the question shows, and Windows wouldn't keep the window out.</summary>
    public bool IsRefused { get; private set; }

    /// <summary>Whether the window must say when it has drawn what follows the code, the question or mirroring.</summary>
    public bool AwaitsFrames => !_isSecretShown && !_isMirroring && _isKeptOut && _drawnUs is null;

    /// <summary>The window is about to show this page. Call it before the page changes.</summary>
    public void Shows(WindowPage page)
    {
        _isSecretShown = page is WindowPage.Code or WindowPage.Question;
        (_frames, _drawnUs) = (0, null);
        IsRefused = false;
        if (!_isSecretShown)
            return;
        var isKeptOut = Apply(true);
        IsRefused = !isKeptOut;
        // An earlier yes still holds.
        _isKeptOut |= isKeptOut;
    }

    /// <summary>
    /// Before the question about mirroring: keeps the window out until <see cref="MirroringIsOver"/>. False when Windows
    /// refused, and then nobody may be asked.
    /// </summary>
    public bool TryKeepOutForMirroring()
    {
        // Refused: nothing changed, and what was being let back in goes on.
        if (!Apply(true))
            return false;
        (_isMirroring, _isKeptOut) = (true, true);
        (_frames, _drawnUs) = (0, null);
        return true;
    }

    /// <summary>Neither the question nor a yes is left, and no picture is on its way. It may be called again and again.</summary>
    public void MirroringIsOver()
    {
        if (!_isMirroring)
            return;
        _isMirroring = false;
        (_frames, _drawnUs) = (0, null);
        if (AwaitsFrames)
            FramesWanted();
    }

    /// <summary>The window is about to draw a frame, or is not on the screen and draws nothing.</summary>
    public void Frame(bool isOnScreen)
    {
        if (!AwaitsFrames)
            return;
        _frames = isOnScreen ? _frames + 1 : 0;
        if (_frames >= FramesToDrawAway)
            _drawnUs = clock.NowMicros;
    }

    /// <summary>Lets the window back in once what was drawn has had time to reach the screen.</summary>
    public void Tick()
    {
        if (_drawnUs is not { } drawnUs || clock.NowMicros - drawnUs < ReachScreenUs || !Apply(false))
            return;
        (_isKeptOut, _drawnUs) = (false, null);
    }
}
