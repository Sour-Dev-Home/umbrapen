namespace Umbrapen.Session.Pairing;

/// <summary>What a key id means to the pairing code on the screen.</summary>
internal enum PairingCodeState
{
    /// <summary>Another key id, or a code that has expired: it gets no answer.</summary>
    None = 0,

    /// <summary>The code can still pair a device.</summary>
    Valid = 1,

    /// <summary>The code paired a device within its 2 minutes: others are told so.</summary>
    Used = 2,
}
