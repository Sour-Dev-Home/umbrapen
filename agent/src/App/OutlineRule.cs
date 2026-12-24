using System.Numerics;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// When and where the PC shows the edge of the part that the iPad covers: while it moves, and a moment longer
/// (ADR 0014). Not when a session begins or ends. It eases to each new view, because the PC hears of a drag in steps
/// and of a glide only where it will come to rest.
/// </summary>
/// <param name="fadeUs">How long the outline can still be seen after a look that gave null.</param>
internal sealed class OutlineRule(long fadeUs)
{
    private const long ShownForUs = 1_000_000;

    // After this long 1/e of the way is left. A first guess, to be tuned by hand. The iPad's own glide has 180 ms
    // (viewMover.ts), but in a drag the outline would stay that far behind the finger. With 80 the steps of a drag,
    // 33 ms apart, run into each other, and after a glide the outline is at rest a little before the iPad's picture.
    private const float EaseUs = 80_000;

    // Nearer than this to its pixels, an edge is drawn on them.
    private const float ThereWithin = 0.5f;

    private PenView? _last;
    private long _lastUs;
    private long _untilUs = long.MinValue;

    // When the last trace of it is gone. The largest value until a look takes it away.
    private long _goneUs = long.MinValue;

    // Left, top, width and height. Not right and bottom: rounded, those would make the size flicker in a move.
    private Vector4 _at;

    /// <summary>Whether the next look will find it elsewhere, so that it's worth one look for each frame.</summary>
    public bool IsMoving { get; private set; }

    /// <summary>The part to outline now, in pixels of its monitor, or null. Called often.</summary>
    /// <param name="view">The newest view, or null without a session.</param>
    /// <param name="nowUs">The time of a clock that never goes back.</param>
    /// <param name="isAnimated">Whether it may ease. Otherwise it jumps.</param>
    public PenRegion? Look(PenView? view, long nowUs, bool isAnimated)
    {
        if (view is null || _last is null)
        {
            IsMoving = false;
            _untilUs = _goneUs = long.MinValue;
            if (view is not null)
                _at = Place(view);
        }
        else
        {
            Move(_last, view, nowUs, isAnimated);
        }

        (_last, _lastUs) = (view, nowUs);
        if (nowUs < _untilUs)
        {
            _goneUs = long.MaxValue;
            return new PenRegion(Pixels(_at.X), Pixels(_at.Y), Pixels(_at.Z), Pixels(_at.W));
        }

        if (_goneUs == long.MaxValue)
            _goneUs = nowUs + fadeUs;
        return null;
    }

    private void Move(PenView last, PenView view, long nowUs, bool isAnimated)
    {
        var wasMoving = IsMoving;
        var isNew = last.Shown != view.Shown;
        var isShown = nowUs < _goneUs;
        var to = Place(view);
        if (!isAnimated || !isShown || last.Monitor != view.Monitor)
        {
            _at = to;
        }
        else if (wasMoving)
        {
            var before = Place(last);
            _at = before + ((_at - before) * MathF.Exp(-(nowUs - _lastUs) / EaseUs));
        }

        IsMoving = !Vector4.LessThanAll(Vector4.Abs(_at - to), new Vector4(ThereWithin));
        if (!IsMoving)
            _at = to;
        if (isNew || wasMoving)
            _untilUs = nowUs + ShownForUs;
    }

    private static Vector4 Place(PenView view) => new(
        view.Shown.Left - view.Monitor.Left, view.Shown.Top - view.Monitor.Top, view.Shown.Width, view.Shown.Height);

    private static int Pixels(float place) => (int)MathF.Round(place);
}
