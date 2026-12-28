namespace Umbrapen.App;

/// <summary>What the first page says. The page picks its buttons by these names.</summary>
internal enum HomeState
{
    /// <summary>No iPad is paired yet.</summary>
    Add,

    /// <summary>None is connected, and none can connect before the user presses a button.</summary>
    Idle,

    /// <summary>
    /// The port is open for a moment and nothing is waited for, as after a cancelled code, or until the connection has
    /// looked at what has just happened.
    /// </summary>
    Open,

    /// <summary>
    /// An iPad can connect and "Stop waiting" ends that: the wait that "Connect iPad" and the start begin (ADR 0018),
    /// and the time of one that lost its connection, was sent away by a pause or was just paired (ADR 0012).
    /// </summary>
    Waiting,

    /// <summary>An iPad has the pen.</summary>
    Connected,

    /// <summary>The user paused the pen.</summary>
    Paused,
}
