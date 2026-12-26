namespace Umbrapen.App;

/// <summary>What the icon near the clock says.</summary>
internal enum TrayState
{
    /// <summary>No iPad controls the pen.</summary>
    Waiting,

    /// <summary>An iPad controls the pen.</summary>
    Connected,

    /// <summary>The user paused the pen, with an iPad or without.</summary>
    Paused,
}
