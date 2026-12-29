#if DEBUG
using Umbrapen.Core.Delay;

namespace Umbrapen.Session.Sessions;

/// <summary>Mirroring's figures, in development builds only.</summary>
internal sealed partial class SessionServer
{
    /// <summary>Where the times go, or null. Set before mirroring is turned on.</summary>
    public MirrorTimings? MirrorTimings { get; set; }

    partial void Measure(Mirroring mirroring) => mirroring.Timings = MirrorTimings;
}
#endif
