using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Sessions;

/// <summary>What the server is doing at one moment, for the tray icon and the window.</summary>
/// <param name="IsPaused">Whether the user paused the pen.</param>
/// <param name="ConnectedKeyId">The key id of the device that has the pen, or null.</param>
/// <param name="Pairing">How far a pairing is.</param>
internal sealed record ServerStatus(bool IsPaused, byte[]? ConnectedKeyId, PairingStep Pairing);
