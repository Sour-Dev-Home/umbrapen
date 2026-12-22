using Umbrapen.Core;

namespace Umbrapen.App;

/// <summary>
/// Whether a click may be a paired iPad's pen. The window can't tell the pen's click from the mouse's, but the pen's
/// comes right after input. One for the whole window, used by its thread only.
/// </summary>
/// <param name="clock">The server's clock.</param>
/// <param name="lastInputUs">When the pen last did anything in Windows, by that clock, or null.</param>
internal sealed class PenGuard(IClock clock, Func<long?> lastInputUs)
{
    /// <summary>The hint for a button that a pause wouldn't help with.</summary>
    public const string PutItDown = "The pen was just used. Put it down, wait two seconds, then try again.";

    private const long PenStillUs = 2_000_000;

    // When the window's thread was last kept busy.
    private long _busyFromUs;
    private long _busyToUs;

    public long NowUs => clock.NowMicros;

    public bool IsPenInUse()
    {
        var nowUs = clock.NowMicros;
        // A click made while the window's thread was busy is handled only afterwards, however long that took. So the
        // pen's input from that time stays recent for as long again.
        return lastInputUs() is { } us
            && (nowUs - us < PenStillUs || (us >= _busyFromUs && nowUs - _busyToUs < _busyToUs - _busyFromUs));
    }

    /// <summary>Says that the window's thread was busy from then until now.</summary>
    public void WasBusy(long fromUs)
    {
        var nowUs = clock.NowMicros;
        // A short time doesn't replace a longer one that still counts: its clicks may not have been handled yet.
        if (nowUs + (nowUs - fromUs) >= _busyToUs + (_busyToUs - _busyFromUs))
            (_busyFromUs, _busyToUs) = (fromUs, nowUs);
    }
}
