using Umbrapen.Core;
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>The events in plain words. All of them stand here: nothing from outside gets into one.</summary>
internal static class EventTexts
{
    public static string Of(EventLine line) => line.What switch
    {
        LogEvent.StrokeNotDrawn => $"A stroke wasn't drawn ({Why(line.Loss)})",
        LogEvent.StrokeLostStart => $"A stroke lost its start ({Why(line.Loss)})",
        >= LogEvent.ScreenPaused and <= LogEvent.ScreenClosed => $"PC screen ended: {WhyScreenEnded(line.What)}",
        (>= LogEvent.NoNetwork and <= LogEvent.NotHomeNetwork) or LogEvent.NetworkUnclear or LogEvent.NotAccepting
            or LogEvent.FirewallUnclear =>
            $"No connection possible: {WhyNoConnection(line.What)}",
        LogEvent.Started => "Umbrapen started",
        LogEvent.Closed => "Umbrapen closed",
        LogEvent.Connected => "Connected",
        LogEvent.Disconnected => "Disconnected",
        LogEvent.ConnectionLost => "Connection lost",
        LogEvent.ConnectionLostWhileDrawing => "Connection lost while drawing",
        LogEvent.ConnectionLostEarlier =>
            "The connection was lost earlier, while the PC slept or Umbrapen stood still",
        LogEvent.Paired => "iPad paired",
        LogEvent.PairingEnded => "Pairing ended without a new iPad",
        LogEvent.Removed => "iPad removed",
        LogEvent.Paused => "Paused",
        LogEvent.Resumed => "Resumed",
        LogEvent.PenOffLocked => "Pen off: Windows was locked or asked for permission",
        LogEvent.PenOffSleep => "Pen off: the PC went to sleep or woke up",
        LogEvent.PenOffGap => "Pen off: Umbrapen fell behind, or the PC slept",
        LogEvent.PenBack => "Pen on again",
        LogEvent.PenFailed => "The pen had a problem",
        LogEvent.MonitorUnread =>
            "Windows didn't say how large the main monitor is, so the pen kept the last size",
        LogEvent.ScreenStarted => "PC screen started",
        LogEvent.CrashedWindow => "Umbrapen had a problem and closed: window",
        LogEvent.CrashedPen => "Umbrapen had a problem and closed: pen",
        LogEvent.CrashedNetwork => "Umbrapen had a problem and closed: network",
        LogEvent.CrashedPicture => "Umbrapen had a problem and closed: picture",
        LogEvent.CrashedOther => "Umbrapen had a problem and closed: other",
        LogEvent.LeftOut => "More happened than fits here, so some events are missing",
        _ => throw new ArgumentOutOfRangeException(nameof(line)),
    };

    private static string Why(StrokeLoss loss) => loss switch
    {
        StrokeLoss.OlderView => "the view had just moved",
        StrokeLoss.NoSurface => "iPad wasn't ready",
        StrokeLoss.TooFast => "too much came at once",
        StrokeLoss.AfterInterruption => "pen was interrupted",
        StrokeLoss.StartNotReceived => "start didn't arrive",
        StrokeLoss.WindowsRefused => "Windows didn't take it",
        StrokeLoss.TooOld => "arrived too late",
        StrokeLoss.ClockWrong => "iPad's clock didn't match",
        StrokeLoss.ClockUnknown => "connection was too new",
        StrokeLoss.PenWaits => "pen wasn't ready",
        StrokeLoss.MirroringWaits => "iPad showed no picture yet",
        _ => throw new ArgumentOutOfRangeException(nameof(loss)),
    };

    private static string WhyScreenEnded(LogEvent what) => what switch
    {
        LogEvent.ScreenPaused => "paused on the PC",
        LogEvent.ScreenStopped => "stopped on the PC",
        LogEvent.ScreenStoppedOnIPad => "stopped on the iPad",
        LogEvent.ScreenLocked => "Windows was locked or asked for permission",
        LogEvent.ScreenSleep => "the PC went to sleep, or Umbrapen fell behind",
        LogEvent.ScreenMonitorChanged => "the monitor changed",
        LogEvent.ScreenDisconnected => "iPad disconnected",
        LogEvent.ScreenNotBack => "iPad didn't come back in time",
        LogEvent.ScreenUnused => "nobody touched the iPad for a long time",
        LogEvent.ScreenSignGone => "its sign couldn't be seen",
        LogEvent.ScreenForCode => "a pairing code was asked for",
        LogEvent.ScreenRemoved => "an iPad was being removed",
        LogEvent.ScreenTaken => "Windows took the picture away",
        LogEvent.ScreenNotShown => "iPad showed no picture",
        LogEvent.ScreenTwice => "the same iPad was connected twice",
        LogEvent.ScreenFailed => "something went wrong",
        LogEvent.ScreenClosed => "Umbrapen closed",
        _ => throw new ArgumentOutOfRangeException(nameof(what)),
    };

    private static string WhyNoConnection(LogEvent what) => what switch
    {
        LogEvent.NoNetwork => "no network",
        LogEvent.NetworkNotPrivate => "the network is public",
        LogEvent.SeveralNetworks => "several private networks",
        LogEvent.FirewallMissing => "Windows Firewall has no rule for Umbrapen",
        LogEvent.FirewallOther => "Windows Firewall has another rule in the way",
        LogEvent.PortTaken => "another program is in the way",
        LogEvent.NoPage => "a file of Umbrapen is missing or damaged",
        LogEvent.NetworkChanged => "the network changed",
        LogEvent.OtherNetworkInTheWay => "another connection of the PC is in the way",
        LogEvent.NotHomeNetwork => "not a home network",
        LogEvent.NetworkUnclear => "Windows didn't say clearly which network",
        LogEvent.FirewallUnclear => "Windows didn't say which rules its firewall has",
        LogEvent.NotAccepting => "Windows failed to pass connections on",
        _ => throw new ArgumentOutOfRangeException(nameof(what)),
    };
}
