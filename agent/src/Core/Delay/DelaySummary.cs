namespace Umbrapen.Core.Delay;

/// <summary>What <see cref="DelayStats"/> has measured since its last reset.</summary>
/// <param name="Event">From a Pencil event's time to the page's handler, on the client's clock. From the page.</param>
/// <param name="Build">From the handler to the finished frame. From the page.</param>
/// <param name="Encrypt">Sealing the frame and handing it to the socket. From the page.</param>
/// <param name="Wait">How long a frame waited in the socket behind earlier ones. From the page, an estimate.</param>
/// <param name="Network">From the frame's send time to the socket read. It includes the two above that follow it.</param>
/// <param name="Checks">From the socket read to the pen's code, less the wait for the server's lock.</param>
/// <param name="Lock">Waiting for the session server's lock.</param>
/// <param name="Inject">The injection call.</param>
/// <param name="Total">Touch to the return of the injection call.</param>
/// <param name="Newest">The same for the newest sample of each frame only.</param>
/// <param name="Injected">Samples that were given to the pen.</param>
/// <param name="Repeats">Samples that only kept a still pen down. They are in no other figure.</param>
/// <param name="TooOld">Samples of frames outside the age limit. They are in no other figure.</param>
/// <param name="NotInjected">Other samples that did not move the pen: dropped, repeated or refused.</param>
/// <param name="BelowZero">Injected samples with at least one part, or the total, below zero.</param>
/// <param name="NoEstimate">Injected samples without a clock estimate, so without network and total.</param>
/// <param name="RateHz">Samples a second while drawing, or null.</param>
/// <param name="JitterUs">Standard deviation of the injection interval minus the input interval, or null.</param>
/// <param name="Page">The page's other figures.</param>
/// <param name="ClockErrorUs">
/// How far <see cref="Network"/> and <see cref="Total"/> may be off: half the round trip of the ping the clock
/// estimate rests on, the worst of the period.
/// </param>
/// <param name="Gc">The garbage collector's pauses in the agent.</param>
public readonly record struct DelaySummary(
    DelayPart Event, DelayPart Build, DelayPart Encrypt, DelayPart Wait, DelayPart Network, DelayPart Checks,
    DelayPart Lock, DelayPart Inject, DelayPart Total, DelayPart Newest, long Injected, long Repeats, long TooOld,
    long NotInjected, long BelowZero, long NoEstimate, double? RateHz, double? JitterUs, PageFigures Page, long ClockErrorUs, GcPauses Gc);
