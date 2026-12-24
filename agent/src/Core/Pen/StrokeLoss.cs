#if DEBUG
namespace Umbrapen.Core.Pen;

/// <summary>
/// Why a stroke wasn't drawn from its start. The names stand in the file of <c>--log-lost-strokes</c>, so they say all
/// that a reader learns about a stroke.
/// </summary>
public enum StrokeLoss
{
    None = 0,

    /// <summary>It was drawn on a view that no longer counted.</summary>
    OlderView,

    /// <summary>The size of the iPad's page wasn't known yet.</summary>
    NoSurface,

    /// <summary>The samples came faster than the agent takes them.</summary>
    TooFast,

    /// <summary>The pen had been taken away, and only a new touch may draw again.</summary>
    AfterInterruption,

    /// <summary>The start was lost on its way here, or a later part overtook it.</summary>
    StartNotReceived,

    /// <summary>Windows didn't take the pen's touch.</summary>
    WindowsRefused,

    /// <summary>It took too long to arrive.</summary>
    TooOld,

    /// <summary>Its time lay in the future, so the estimate of the iPad's clock was wrong.</summary>
    ClockWrong,

    /// <summary>There was no estimate of the iPad's clock, so its age wasn't known.</summary>
    ClockUnknown,

    /// <summary>The pen waited: a lock, a sleep, an administrator prompt, or an open question of Umbrapen's own.</summary>
    PenWaits,

    /// <summary>Mirroring was paused, or had no picture to show yet.</summary>
    MirroringWaits,
}
#endif
