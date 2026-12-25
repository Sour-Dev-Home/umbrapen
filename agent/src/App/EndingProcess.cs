using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace Umbrapen.App;

/// <summary>
/// The process that crashed and ends just after it started the message. Windows gives an id to another process later, so
/// the start time belongs to it.
/// </summary>
internal sealed record EndingProcess(int Id, long StartedUtcTicks)
{
    public static EndingProcess Current()
    {
        using var process = Process.GetCurrentProcess();
        return new EndingProcess(process.Id, Started(process));
    }

    /// <summary>Reads what <see cref="Arguments"/> wrote, or null.</summary>
    public static EndingProcess? From(string id, string started) =>
        int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var number)
        && long.TryParse(started, NumberStyles.None, CultureInfo.InvariantCulture, out var ticks)
            ? new EndingProcess(number, ticks)
            : null;

    public string[] Arguments() =>
        [Id.ToString(CultureInfo.InvariantCulture), StartedUtcTicks.ToString(CultureInfo.InvariantCulture)];

    /// <summary>Waits until it is gone. False when it still runs after this time.</summary>
    public bool WaitForEnd(TimeSpan limit)
    {
        try
        {
            using var process = Process.GetProcessById(Id);
            // Opened once, so that the start time and the wait are the same process's.
            _ = process.SafeHandle;
            return Started(process) != StartedUtcTicks || process.WaitForExit(limit);
        }
        catch (Exception error) when (error is ArgumentException or InvalidOperationException or Win32Exception)
        {
            // It has ended, or the id now belongs to a process that this one may not open: never Umbrapen's own.
            return true;
        }
    }

    private static long Started(Process process) => process.StartTime.ToUniversalTime().Ticks;
}
