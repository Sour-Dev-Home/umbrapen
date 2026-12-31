namespace Umbrapen.Core;

/// <summary>
/// Everything that the event log can say happened. It is a closed list: a kind can't carry a name, an address, a place
/// or a text. The numbers stand in the file, so a number that was used never gets another meaning.
/// </summary>
public enum LogEvent
{
    None = 0,

    Started = 1,
    Closed = 2,

    Connected = 10,
    Disconnected = 11,
    ConnectionLost = 12,

    /// <summary>The last thing that the iPad said about the Pencil was that it touches.</summary>
    ConnectionLostWhileDrawing = 13,
    Paired = 14,
    PairingEnded = 15,
    Removed = 16,
    Paused = 17,
    Resumed = 18,

    /// <summary>
    /// Said just before the next <see cref="Connected"/>: a line at the time when the loss was found could tell when the
    /// PC woke.
    /// </summary>
    ConnectionLostEarlier = 19,

    /// <summary>Nothing of a stroke was drawn. It has a <see cref="Pen.StrokeLoss"/>.</summary>
    StrokeNotDrawn = 20,

    /// <summary>Only a later part of a stroke was drawn. It has a <see cref="Pen.StrokeLoss"/>.</summary>
    StrokeLostStart = 21,

    // While an iPad is connected only: at other times it would tell when somebody was at the PC, and explain nothing.
    PenOffLocked = 30,
    PenOffSleep = 31,
    PenOffGap = 32,
    PenBack = 33,
    PenFailed = 34,

    // The PC's screen on the iPad.
    ScreenStarted = 40,
    ScreenPaused = 41,
    ScreenStopped = 42,
    ScreenStoppedOnIPad = 43,
    ScreenLocked = 44,
    ScreenSleep = 45,
    ScreenMonitorChanged = 46,
    ScreenDisconnected = 47,
    ScreenNotBack = 48,
    ScreenUnused = 49,
    ScreenSignGone = 50,
    ScreenForCode = 51,
    ScreenRemoved = 52,
    ScreenTaken = 53,
    ScreenNotShown = 54,
    ScreenTwice = 55,
    ScreenFailed = 56,
    ScreenClosed = 57,

    NoNetwork = 60,
    NetworkNotPrivate = 61,
    SeveralNetworks = 62,
    FirewallMissing = 63,
    FirewallOther = 64,
    PortTaken = 65,
    NoPage = 66,
    NetworkChanged = 67,
    OtherNetworkInTheWay = 68,
    NotHomeNetwork = 69,

    // The program ended because of an error, and in which part. Never more about it than that.
    CrashedWindow = 70,
    CrashedPen = 71,
    CrashedNetwork = 72,
    CrashedPicture = 73,
    CrashedOther = 74,

    /// <summary>One more of the reasons from 60 to 69, which were all taken.</summary>
    NetworkUnclear = 75,

    /// <summary>The port is open, and Windows keeps failing to give connections.</summary>
    NotAccepting = 76,

    /// <summary>
    /// Windows hasn't said for a while how the main monitor is, so the pen would miss a change of it. Like the pen's other
    /// lines only while an iPad is connected.
    /// </summary>
    MonitorUnread = 77,

    /// <summary>One more of the reasons from 60 to 69: Windows didn't say which rules its firewall has.</summary>
    FirewallUnclear = 78,

    /// <summary>More happened than the log takes in one go.</summary>
    LeftOut = 90,
}
