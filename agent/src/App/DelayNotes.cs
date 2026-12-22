using Umbrapen.Core.Delay;

namespace Umbrapen.App;

/// <summary>What stands under the delay table: how far to trust it, the pauses and the counts.</summary>
internal static class DelayNotes
{
    public static string Write(in DelaySummary delay, bool lessWaiting)
    {
        List<string> lines =
        [
            "Times in milliseconds. The page's times are only as fine as Safari's clock.",
            Invariant($"Network and Total may be off by up to ±{Ms(delay.ClockErrorUs)} ms: ")
                + "the PC estimates the iPad's clock.",
            "Waiting can't see the buffers of iPadOS and Windows.",
        ];
        if (lessWaiting)
            lines.Add("Network is shown less waiting, row by row: approximate.");

        var page = delay.Page;
        if (page.WaitedFrames > 0)
        {
            lines.Add(Invariant(
                $"{page.WaitedFrames} frames waited to be sent, behind up to {page.MaxQueuedBytes} bytes, ")
                + Invariant($"{page.UntimedWaits} of them not timed."));
        }

        lines.Add(Invariant($".NET paused this program {delay.Gc.Count} times, {Ms(delay.Gc.PauseUs)} ms in all."));
        lines.Add(Invariant($"The page's timer was late {page.LateTimers} times, up to {Ms(page.MaxLateUs)} ms."));
        if (page.BelowZero > 0)
            lines.Add(Invariant($"{page.BelowZero} events came before their own time: the iPad's clocks differ."));

        var counts = Invariant($"{delay.Injected} samples, {delay.Repeats} repeats, {delay.TooOld} too old, ")
            + Invariant($"{delay.NotInjected} dropped");
        if (delay.RateHz is { } hz)
            counts += Invariant($", {hz:F0} Hz");
        if (delay.JitterUs is { } jitterUs)
            counts += Invariant($", jitter {jitterUs / 1000:F1} ms");
        lines.Add(counts + ".");
        if (delay.NoEstimate > 0)
            lines.Add(Invariant($"{delay.NoEstimate} without clock estimate."));
        if (delay.BelowZero > 0)
            lines.Add(Invariant($"{delay.BelowZero} samples below zero."));
        return string.Join('\n', lines);
    }

    private static string Ms(long us) => Invariant($"{us / 1000.0:F1}");

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
