using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// When the PC shows the edge of the part that the iPad covers: while two fingers move it, and a moment longer (ADR
/// 0014). Not when a session begins or ends, nor when the user changes the drawing area, which has a picture of its own.
/// </summary>
internal sealed class OutlineRule
{
    private const long ShownForUs = 1_000_000;

    private PenView? _last;
    private long _untilUs = long.MinValue;

    /// <summary>The part to outline now, in pixels of its monitor, or null. Called often.</summary>
    public PenRegion? Look(PenView? view, long nowUs)
    {
        if (view is null || _last?.Area != view.Area)
            _untilUs = long.MinValue;
        else if (_last.Shown != view.Shown)
            _untilUs = nowUs + ShownForUs;
        _last = view;
        return view is not null && nowUs < _untilUs
            ? new PenRegion(
                view.Shown.Left - view.Monitor.Left, view.Shown.Top - view.Monitor.Top, view.Shown.Width,
                view.Shown.Height)
            : null;
    }
}
