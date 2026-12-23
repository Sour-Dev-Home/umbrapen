#if DEBUG
namespace Umbrapen.Session.Sessions;

/// <summary>What a mirroring that the user agreed to is doing now (ADR 0016, "States").</summary>
internal enum MirrorState
{
    /// <summary>There is none, or it has ended.</summary>
    None,

    /// <summary>The iPad gets pictures, or is about to.</summary>
    Running,

    /// <summary>Nobody touched the iPad for a while: nothing is captured or sent until somebody does.</summary>
    Paused,

    /// <summary>The iPad's connection is gone, and may come back for a moment.</summary>
    Away,

    /// <summary>The same during a pause: once it is back, it also needs a touch.</summary>
    AwayPaused,
}
#endif
