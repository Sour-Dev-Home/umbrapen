using Umbrapen.Core;

namespace Umbrapen.App;

/// <summary>What <see cref="CrashHandler"/> does, in this order. Each step may hang or throw.</summary>
internal sealed record CrashSteps
{
    /// <summary>Lets go of the pen, and lets nothing move it again. On the thread that failed.</summary>
    public required Action Lift { get; init; }

    /// <summary>
    /// Takes the pen away and nothing else, when <see cref="Lift"/> took too long: it may wait for a lock that another
    /// thread holds. On another thread than that one.
    /// </summary>
    public required Action LiftAlone { get; init; }

    /// <summary>Takes away what lies over the user's work. On the thread that failed, after the lift.</summary>
    public required Action Clear { get; init; }

    /// <summary>Writes the entry for the event log.</summary>
    public required Action<LogEvent> Record { get; init; }

    /// <summary>
    /// Shows the message in a program of its own. It is told whether the pen was let go. Null in that program itself.
    /// </summary>
    public required Action<bool>? Show { get; init; }

    /// <summary>Shows a plain Windows box instead, when there is no such program or it failed.</summary>
    public required Action<bool> ShowPlainly { get; init; }

    /// <summary>Ends the process at once. In the real program it doesn't return.</summary>
    public required Action End { get; init; }
}
