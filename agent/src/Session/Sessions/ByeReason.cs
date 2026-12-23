namespace Umbrapen.Session.Sessions;

/// <summary>Why a session ends (spec-v0 §3, <c>Bye</c>).</summary>
internal enum ByeReason
{
    None = 0,
    Finished = 1,
    Busy = 2,
    PairingDenied = 3,
    Paused = 4,
    DeviceRemoved = 5,

    /// <summary>The program quits. The device keeps its key for up to 10 minutes and tries again (ADR 0018).</summary>
    BackSoon = 6,
}
