namespace Umbrapen.App;

/// <summary>What the first page says. The page picks its buttons by these names.</summary>
internal enum HomeState
{
    /// <summary>No iPad is paired yet.</summary>
    Add,

    /// <summary>None is connected, and none can connect before the user presses a button.</summary>
    Idle,

    /// <summary>The port is open for a moment, as after a pause, but nobody asked to wait.</summary>
    Open,

    /// <summary>The wait that "Connect iPad" and the start begin (ADR 0018).</summary>
    Waiting,

    /// <summary>An iPad has the pen.</summary>
    Connected,

    /// <summary>The user paused the pen.</summary>
    Paused,
}
