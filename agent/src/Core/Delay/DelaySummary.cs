namespace Umbrapen.Core.Delay;

/// <summary>What <see cref="DelayStats"/> has measured since its last reset.</summary>
/// <param name="Device">Touch to send, on the client's clock.</param>
/// <param name="Transport">Send to receive.</param>
/// <param name="Agent">Receive to the return of the injection call.</param>
/// <param name="Total">Touch to the return of the injection call.</param>
/// <param name="Injected">Samples that were given to the pen.</param>
/// <param name="Repeats">Samples that only kept a still pen down. They are in no other figure.</param>
/// <param name="TooOld">Samples of frames outside the age limit. They are in no other figure.</param>
/// <param name="NotInjected">Other samples that did not move the pen: dropped, repeated or refused.</param>
/// <param name="BelowZero">Injected samples with at least one part, or the total, below zero.</param>
/// <param name="NoEstimate">Injected samples without a clock estimate, so without transport and total.</param>
/// <param name="RateHz">Samples a second while drawing, or null.</param>
/// <param name="JitterUs">Standard deviation of the injection interval minus the input interval, or null.</param>
public readonly record struct DelaySummary(
    DelayPart Device, DelayPart Transport, DelayPart Agent, DelayPart Total,
    long Injected, long Repeats, long TooOld, long NotInjected, long BelowZero, long NoEstimate, double? RateHz,
    double? JitterUs);
