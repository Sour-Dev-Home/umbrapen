namespace Umbrapen.Platform;

/// <summary>What an adapter counts as in the choice of the network.</summary>
internal enum AdapterKind
{
    /// <summary>Surely down: nothing arrives through it.</summary>
    Down,

    /// <summary>Never listened on, but its addresses and routes can be in the way. Also in an unclear state.</summary>
    Other,

    /// <summary>Up, and it says it is Ethernet or Wi-Fi.</summary>
    Lan,
}
