namespace Umbrapen.Core.Delay;

/// <summary>What the page said about itself, added up (spec-v0 §3, "Diagnostics").</summary>
/// <param name="WaitedFrames">Frames handed to the socket while it still held bytes back.</param>
/// <param name="MaxQueuedBytes">The most bytes it held back at such a moment.</param>
/// <param name="UntimedWaits">Of those frames, the ones whose wait couldn't be timed.</param>
/// <param name="BelowZero">Events whose time lay after their handler's: the page's two clocks don't agree.</param>
/// <param name="LateTimers">Gaps in the page's timer that were longer than a screen frame.</param>
/// <param name="MaxLateUs">The longest such gap.</param>
public readonly record struct PageFigures(
    long WaitedFrames, long MaxQueuedBytes, long UntimedWaits, long BelowZero, long LateTimers, long MaxLateUs);
