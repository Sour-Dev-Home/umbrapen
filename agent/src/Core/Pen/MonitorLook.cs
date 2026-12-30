namespace Umbrapen.Core.Pen;

/// <summary>
/// One look at the main monitor, for the pen and for mirroring's agreement. It tells another monitor from one that
/// Windows didn't say anything about: both end the pictures, but only the first is a change (ADR 0016).
/// </summary>
/// <param name="Reach">What the pen can reach now, or null when that can't be shown.</param>
/// <param name="Edges">The monitor's edges, or null when Windows didn't say how it is.</param>
public readonly record struct MonitorLook(MirrorScope? Reach, PenRegion? Edges)
{
    /// <summary>For a test that only says what the pen reaches: null is then a monitor that can't be read.</summary>
    public static implicit operator MonitorLook(MirrorScope? reach) => new(reach, reach?.Monitor.Edges);

    /// <param name="now">The main monitor, or null when Windows doesn't say.</param>
    /// <param name="penMonitor">The monitor that the pen has.</param>
    public static MonitorLook Of(MonitorPlace? now, PenRegion penMonitor) =>
        now is { } place ? new(MirrorScope.Of(place, penMonitor), place.Edges) : default;

    /// <summary>Whether it shows another monitor than the agreed one, or the agreed one changed.</summary>
    public bool ShowsAnother(MirrorScope agreed) => Edges is not null && !agreed.Covers(Reach);
}
