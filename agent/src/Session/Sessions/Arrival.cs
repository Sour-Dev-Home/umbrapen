namespace Umbrapen.Session.Sessions;

/// <summary>How a packet came in, for the delay figures. Times are on the agent's clock, in microseconds.</summary>
/// <param name="ReadUs">When the transport read it.</param>
/// <param name="LockUs">How long it waited for the server's lock.</param>
/// <param name="ClockErrorUs">How far the estimate of the client's clock may be off.</param>
internal readonly record struct Arrival(long ReadUs, long LockUs, long ClockErrorUs);
