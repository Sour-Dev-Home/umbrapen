namespace Umbrapen.Network.Tests;

/// <summary>A time in which every wait is over at once, and which adds up how long they would have taken.</summary>
internal sealed class RushingTime : TimeProvider
{
    private long _waitedTicks;

    public TimeSpan Waited => new(Interlocked.Read(ref _waitedTicks));

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Interlocked.Add(ref _waitedTicks, dueTime.Ticks);
        return System.CreateTimer(callback, state, TimeSpan.Zero, period);
    }
}
