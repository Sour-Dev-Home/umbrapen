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
            "Points come in groups. Total counts all of them, the row below it only the newest of each group.",
        ];
        if (lessWaiting)
            lines.Add("Network is shown less waiting, row by row: approximate.");

        var page = delay.Page;
        if (page.WaitedFrames > 0)
        {
            lines.Add(
                $"{Count(page.WaitedFrames, "frame")} waited to be sent, behind up to "
                + $"{Count(page.MaxQueuedBytes, "byte")}, " + Invariant($"{page.UntimedWaits} of them not timed."));
        }

        lines.Add($".NET paused this program {Count(delay.Gc.Count, "time")}, {Ms(delay.Gc.PauseUs)} ms in all.");
        lines.Add($"The page's timer was late {Count(page.LateTimers, "time")}, up to {Ms(page.MaxLateUs)} ms.");
        if (page.BelowZero > 0)
        {
            var own = page.BelowZero == 1 ? "its" : "their";
            lines.Add($"{Count(page.BelowZero, "event")} came before {own} own time: the iPad's clocks differ.");
        }

        var counts = $"{Count(delay.Injected, "sample")}, {Count(delay.Repeats, "repeat")}, "
            + Invariant($"{delay.TooOld} too old, {delay.NotInjected} dropped");
        if (delay.RateHz is { } hz)
            counts += Invariant($", {hz:F0} Hz");
        if (delay.JitterUs is { } jitterUs)
            counts += Invariant($", jitter {jitterUs / 1000:F1} ms");
        lines.Add(counts + ".");
        if (delay.NoEstimate > 0)
            lines.Add(Invariant($"{delay.NoEstimate} without clock estimate."));
        if (delay.BelowZero > 0)
            lines.Add($"{Count(delay.BelowZero, "sample")} below zero.");
        return string.Join('\n', lines);
    }

    private static string Count(long number, string one) => Invariant($"{number} {one}{(number == 1 ? "" : "s")}");

    private static string Ms(long us) => Invariant($"{us / 1000.0:F1}");

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
