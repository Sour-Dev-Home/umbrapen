#if DEBUG
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>
/// Which part of which monitor the pen can reach now, for mirroring's agreement (ADR 0016). Any thread may ask.
/// </summary>
/// <param name="monitor">The main monitor as Windows has it now, or null when it doesn't say.</param>
/// <param name="penMonitor">The monitor that the pen was made for, when Umbrapen started.</param>
internal sealed class PenReach(Func<MonitorPlace?> monitor, PenRegion penMonitor)
{
    // In a box of its own, so that another thread never sees half of a change.
    private volatile Chosen? _chosen;

    /// <summary>The drawing area for the strokes from now on.</summary>
    public void Choose(DrawingArea area) => _chosen = new Chosen(area);

    /// <summary>Null when that can't be shown, or before the first choice.</summary>
    public MirrorScope? Now() =>
        _chosen is { } chosen && monitor() is { } now ? MirrorScope.Of(now, penMonitor, chosen.Area) : null;

    private sealed record Chosen(DrawingArea Area);
}
#endif
