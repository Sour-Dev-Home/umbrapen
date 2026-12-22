namespace Umbrapen.Session.Sessions;

/// <summary>
/// The desktop that the pen draws on. The server asks at every tick, while holding its lock, and for its status, from
/// any thread. So an implementation answers at once and to several threads, never throws, and never calls the server.
/// </summary>
internal interface IDesktop
{
    /// <summary>
    /// Whether the user's own desktop is unlocked, on a screen, and the one that takes input. False also when that
    /// can't be known.
    /// </summary>
    bool IsOpen { get; }
}
