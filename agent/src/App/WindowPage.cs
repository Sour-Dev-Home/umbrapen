namespace Umbrapen.App;

/// <summary>What the window shows.</summary>
internal enum WindowPage
{
    /// <summary>The pause switch and the paired iPads.</summary>
    Home,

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

    /// <summary>The pen's feel and the iPad's switches.</summary>
    Pen,

    /// <summary>"Report a problem": the whole text, and what can be done with it.</summary>
    Report,

#if DEBUG
    /// <summary>"Show the main monitor on your iPad?"</summary>
    MirrorQuestion,
#endif
}
