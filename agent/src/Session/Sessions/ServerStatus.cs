using Umbrapen.Session.Pairing;

namespace Umbrapen.Session.Sessions;

/// <summary>What the server is doing at one moment, for the tray icon and the window.</summary>
/// <param name="IsPaused">Whether the user paused the pen.</param>
/// <param name="ConnectedKeyId">The key id of the device that has the pen, or null.</param>
/// <param name="Pairing">How far a pairing is.</param>
/// <param name="LastPenInputUs">When the pen last did anything in Windows, by the server's clock, or null.</param>
/// <param name="PairingFailed">
/// Whether the latest code's pairing was ended before the user could be asked. False again with the next code.
/// </param>
/// <param name="IsDesktopClosed">Whether the desktop has stayed closed, as a locked PC's does.</param>
/// <param name="IsAwaitingSleep">
/// Whether the pen is still held off for a sleep, longer than the usual second. True for a sleep Windows gave up.
/// </param>
/// <param name="IsStalled">Whether the ticks have stopped coming, so that all input is dropped.</param>
/// <param name="IsWithheld">Whether the desktop hasn't been open for long enough for the pen.</param>
/// <param name="Withholdings">
/// Grows with every lock, sleep, change of user, other desktop or gap in the ticks, also with one that is over again.
/// </param>
/// <param name="ConnectedSurface">
/// The surface of the device that has the pen, as its latest <c>Hello</c> said: both above 0 and finite, in its own
/// points. Its shape is what counts, and the device chose it. Null without such a device, or before its Hello.
/// </param>
internal sealed record ServerStatus(
    bool IsPaused, byte[]? ConnectedKeyId, PairingStep Pairing, long? LastPenInputUs = null,
    bool PairingFailed = false, bool IsDesktopClosed = false, bool IsAwaitingSleep = false, bool IsStalled = false,
    bool IsWithheld = false, long Withholdings = 0, (float Width, float Height)? ConnectedSurface = null);
