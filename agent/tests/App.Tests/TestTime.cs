namespace Umbrapen.App.Tests;

/// <summary>A PC's time that only the test moves, two hours ahead of UTC. Its timers go off when the test says so.</summary>
internal sealed class TestTime : TimeProvider
{
    private static readonly DateTimeOffset Start = new(2026, 12, 24, 12, 0, 0, TimeSpan.Zero);
    private readonly List<Action> _timers = [];
    private long _passedTicks;

    public override TimeZoneInfo LocalTimeZone { get; } =
        TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(2), "test", "test");

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    /// <summary>How often each timer goes off.</summary>
    public List<TimeSpan> Periods { get; } = [];

    public override long GetTimestamp() => Interlocked.Read(ref _passedTicks);

    public override DateTimeOffset GetUtcNow() => Start.AddTicks(GetTimestamp());

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        Periods.Add(period);
        _timers.Add(() => callback(state));
        return new NoTimer();
    }

    public void Pass(TimeSpan time) => Interlocked.Add(ref _passedTicks, time.Ticks);

    public void GoOff() => _timers.ForEach(timer => timer());

    private sealed class NoTimer : ITimer
    {
        public bool Change(TimeSpan dueTime, TimeSpan period) => true;

        public void Dispose()
        {
        }

        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }
}
