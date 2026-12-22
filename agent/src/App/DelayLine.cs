using System.Globalization;
using Umbrapen.Core.Delay;

namespace Umbrapen.App;

/// <summary>The delay figures as plain text, for development builds.</summary>
internal static class DelayLine
{
    /// <returns>The text, or null while no sample was measured.</returns>
    public static string? Write(in DelaySummary delay)
    {
        if (delay.Injected == 0)
            return null;
        var rate = delay.RateHz is { } hz ? Invariant($"{hz:F0} Hz, ") : "";
        var jitter = delay.JitterUs is { } us ? Invariant($"jitter {us / 1000:F1} ms") : "";
        var counts = Invariant($"{delay.Injected} samples, {delay.Repeats} repeats, {delay.TooOld} too old, ")
            + Invariant($"{delay.NotInjected} dropped");
        var below = delay.BelowZero > 0 ? Invariant($"{delay.BelowZero} samples below zero") : "";
        var unknown = delay.NoEstimate > 0 ? Invariant($"{delay.NoEstimate} without clock estimate") : "";
        if (below.Length + unknown.Length > 0)
            counts += "\n" + below + (below.Length > 0 && unknown.Length > 0 ? ", " : "") + unknown;
        return string.Join(
            '\n',
            "Delay in ms (p50 / p95 / p99 / max)",
            Part("iPad", delay.Device),
            Part("Network", delay.Transport),
            Part("PC", delay.Agent),
            Part("Total", delay.Total),
            // Rate and jitter need two samples.
            delay.RateHz is null ? counts : $"{rate}{jitter}\n{counts}");
    }

    private static string Part(string name, in DelayPart part) => part.Count == 0
        ? $"{name} none"
        : Invariant($"{name} {Ms(part.P50Us)} / {Ms(part.P95Us)} / {Ms(part.P99Us)} / {Ms(part.MaxUs)}");

    private static string Ms(long us) => (us / 1000.0).ToString("F1", CultureInfo.InvariantCulture);

    private static string Invariant(FormattableString text) => FormattableString.Invariant(text);
}
