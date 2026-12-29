namespace Umbrapen.App;

/// <summary>What the window shows.</summary>
internal enum WindowPage
{
    /// <summary>Whether the pen draws, and what to do when it doesn't.</summary>
    Home,

    /// <summary>The paired iPads.</summary>
    Devices,

    /// <summary>The QR code.</summary>
    Code,

    /// <summary>The QR code ran out before a device used it.</summary>
    Expired,

    /// <summary>"Allow this device?"</summary>
    Question,

    /// <summary>The user said yes, and the device is getting its key.</summary>
    Saving,

    /// <summary>The device is paired.</summary>
    Paired,

    /// <summary>The device went away, or couldn't be saved.</summary>
    Failed,

#if DEBUG
    /// <summary>The delay table of a development build.</summary>
    Measurements,
#endif

    /// <summary>"Report a problem": the whole text, and what can be done with it.</summary>
    Report,

#if DEBUG
    /// <summary>"Show your screen on this iPad?"</summary>
    MirrorQuestion,
#endif
}
