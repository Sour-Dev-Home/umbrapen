namespace Umbrapen.Core.Pen;

/// <summary>
/// Why a stroke wasn't drawn from its start. The names stand in the file of <c>--log-lost-strokes</c> and the numbers in
/// the event log's, so they say all that a reader learns about a stroke, and a number never gets another meaning.
/// </summary>
public enum StrokeLoss
{
    None = 0,

    /// <summary>It was drawn on a view that no longer counted.</summary>
    OlderView = 1,

    /// <summary>The size of the iPad's page wasn't known yet.</summary>
    NoSurface = 2,

    /// <summary>The samples came faster than the agent takes them.</summary>
    TooFast = 3,

    /// <summary>The pen had been taken away, and only a new touch may draw again.</summary>
    AfterInterruption = 4,

    /// <summary>The start was lost on its way here, or a later part overtook it.</summary>
    StartNotReceived = 5,

    /// <summary>Windows didn't take the pen's touch.</summary>
    WindowsRefused = 6,

    /// <summary>It took too long to arrive.</summary>
    TooOld = 7,

    /// <summary>Its time lay in the future, so the estimate of the iPad's clock was wrong.</summary>
    ClockWrong = 8,

    /// <summary>There was no estimate of the iPad's clock, so its age wasn't known.</summary>
    ClockUnknown = 9,

    /// <summary>The pen waited: a lock, a sleep, an administrator prompt, or an open question of Umbrapen's own.</summary>
    PenWaits = 10,

    /// <summary>Mirroring was paused, or had no picture to show yet.</summary>
    MirroringWaits = 11,
}
