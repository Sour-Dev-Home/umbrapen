namespace Umbrapen.Core.Delay;

/// <summary>One part of the delay, in microseconds. All zero when nothing was measured.</summary>
/// <param name="Count">How many samples were measured, those below zero included.</param>
/// <param name="P50Us">Half of the samples took no longer than this.</param>
/// <param name="P95Us">95 % of the samples took no longer than this.</param>
/// <param name="P99Us">99 % of the samples took no longer than this.</param>
/// <param name="MaxUs">The longest, exact.</param>
/// <param name="Negative">
/// How many came out below zero. Clocks that disagree can cause it, and so can a client that sends a sample with a
/// positive <c>dt_us</c>.
/// </param>
public readonly record struct DelayPart(long Count, long P50Us, long P95Us, long P99Us, long MaxUs, long Negative);
