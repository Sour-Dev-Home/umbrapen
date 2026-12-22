namespace Umbrapen.Session.Pairing;

/// <summary>How far a pairing is, for the window that shows it.</summary>
internal enum PairingStep
{
    /// <summary>No code works, and no device waits.</summary>
    None,

    /// <summary>A code can be scanned.</summary>
    Code,

    /// <summary>A device waits for the user's answer.</summary>
    Question,

    /// <summary>The user said yes, and the device is getting its key.</summary>
    Saving,
}
