namespace Umbrapen.Core;

/// <summary>
/// The agent's time in microseconds, from any starting point. It never goes back, and it counts the time the PC slept.
/// </summary>
public interface IClock
{
    long NowMicros { get; }
}
