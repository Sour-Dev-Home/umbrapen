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
}
