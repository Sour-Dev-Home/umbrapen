#if DEBUG
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Pen;

/// <summary>Tells <see cref="StrokeWatch"/> what became of each frame. In development builds only.</summary>
public sealed partial class StrokeFollower
{
    /// <summary>Set before the first frame, or null.</summary>
    public StrokeWatch? Watch { get; set; }

    partial void NoteOtherView(Message.PenFrame frame, long nowUs) =>
        Watch?.Miss(frame, _surface is null ? StrokeLoss.NoSurface : StrokeLoss.OlderView, nowUs);

    partial void NoteTooFast(Message.PenFrame frame, long nowUs) => Watch?.Miss(frame, StrokeLoss.TooFast, nowUs);

    partial void NoteSample(Message.PenFrame frame, in PenSample sample, bool taken, long nowUs)
    {
        if (Watch is not { } watch)
            return;
        var draws = _inUse.Curve.Draws(sample.Pressure01);
        // Only a Down ends the wait for one, so here it still stands for the samples that were ignored.
        var why = _awaitsDown ? StrokeLoss.AfterInterruption
            : draws && !taken ? StrokeLoss.WindowsRefused
            : StrokeLoss.None;
        watch.Follow(frame, sample.Phase, draws, why, nowUs);
    }

    partial void NoteTick(long nowUs) => Watch?.Tick(nowUs);

    partial void NoteEnd() => Watch?.End();
}
#endif
