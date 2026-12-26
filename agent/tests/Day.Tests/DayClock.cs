using Umbrapen.Core;

namespace Umbrapen.Day.Tests;

/// <summary>The one time of a day, for the server, the files and the iPads. Only the day moves it.</summary>
internal sealed class DayClock : TimeProvider, IClock
{
    public const long Ms = 1_000;
    public const long Second = 1_000 * Ms;
    public const long Minute = 60 * Second;

    /// <summary>What the clock shows when a day begins.</summary>
    public const long StartUs = 1_000 * Second;
    private static readonly DateTimeOffset Morning = new(2026, 12, 24, 8, 0, 0, TimeSpan.Zero);

    private readonly List<Alarm> _alarms = [];
    private long _nowUs = StartUs;

    // The log's own thread reads it too.
    public long NowMicros => Volatile.Read(ref _nowUs);

    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;

    public override long TimestampFrequency => Second;

    public override long GetTimestamp() => NowMicros;

    public override DateTimeOffset GetUtcNow() => Morning.AddMicroseconds(NowMicros - StartUs);

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var alarm = new Alarm(_alarms, () => callback(state), (long)period.TotalMicroseconds)
        {
            DueUs = NowMicros + (long)dueTime.TotalMicroseconds,
        };
        _alarms.Add(alarm);
        return alarm;
    }

    public void Pass(long us)
    {
        Volatile.Write(ref _nowUs, _nowUs + us);
        for (var i = 0; i < _alarms.Count; i++)
        {
            if (NowMicros < _alarms[i].DueUs)
                continue;
            _alarms[i].DueUs = NowMicros + _alarms[i].PeriodUs;
            _alarms[i].GoOff();
        }
    }

    private sealed class Alarm(List<Alarm> all, Action goOff, long periodUs) : ITimer
    {
        public long DueUs { get; set; }

        public long PeriodUs => periodUs;

        public void GoOff() => goOff();

        public bool Change(TimeSpan dueTime, TimeSpan period) => throw new NotSupportedException();

        public void Dispose() => all.Remove(this);

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}
