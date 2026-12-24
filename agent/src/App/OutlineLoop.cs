using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// When the outline looks for the newest view: now and then while it rests, and once for each frame while it moves.
/// </summary>
/// <param name="rule">Says what to outline.</param>
/// <param name="view">The newest view, or null without a session.</param>
/// <param name="clock">The time.</param>
/// <param name="isAnimated">Whether the outline may ease.</param>
/// <param name="turn">Shows the part, or nothing. It may cause a frame before it returns.</param>
/// <param name="askFrames">Begins to call <see cref="Frame"/>, or ends that.</param>
internal sealed class OutlineLoop(
    OutlineRule rule, Func<PenView?> view, IClock clock, Func<bool> isAnimated, Action<PenRegion?, PenView?> turn,
    Action<bool> askFrames)
{
    private bool _asksFrames;
    private bool _hadFrame;
    private bool _isLooking;
    private bool _isStopped;
    private TimeSpan? _lastFrame;

    /// <summary>Called by a timer, also beside the frames: when Windows draws none, the outline still gets on.</summary>
    public void Tick()
    {
        if (!_hadFrame)
            Look();
        _hadFrame = false;
    }

    /// <summary>WPF may call this several times for one frame.</summary>
    /// <param name="time">The frame's own time.</param>
    public void Frame(TimeSpan time)
    {
        _hadFrame = true;
        if (time == _lastFrame)
            return;
        _lastFrame = time;
        Look();
    }

    /// <summary>Asks for no more frames and looks no more.</summary>
    public void Stop()
    {
        _isStopped = true;
        Ask(false);
    }

    private void Look()
    {
        // A new size of the window (another monitor, another scaling) makes WPF draw at once, inside the turn.
        if (_isLooking || _isStopped)
            return;
        _isLooking = true;
        var goesOn = false;
        try
        {
            var newest = view();
            turn(rule.Look(newest, clock.NowMicros, isAnimated()), newest);
            goesOn = rule.IsMoving && !_isStopped;
        }
        finally
        {
            _isLooking = false;
            // Also after an error: it would come again with every frame.
            Ask(goesOn);
        }
    }

    // Only while it moves: asking may make WPF draw all the time [NEEDS VERIFICATION].
    private void Ask(bool frames)
    {
        if (frames == _asksFrames)
            return;
        _asksFrames = frames;
        askFrames(frames);
    }
}
