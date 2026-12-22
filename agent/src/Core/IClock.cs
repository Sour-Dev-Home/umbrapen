namespace Umbrapen.Core;

/// <summary>The agent's time in microseconds, from any starting point. It never goes back.</summary>
public interface IClock
{
    long NowMicros { get; }
}
