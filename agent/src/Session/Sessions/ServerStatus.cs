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
/// <param name="IsWithheld">
/// Whether the desktop hasn't been open for long enough for the pen, or the ticks are missing and nobody knows.
/// </param>
/// <param name="Withholdings">
/// Grows with every lock, sleep, change of user, other desktop or gap in the ticks, also with one that is over again.
/// </param>
/// <param name="Sessions">
/// Grows with every pen session, also when an iPad comes back so fast that it never seems to have been away.
/// </param>
/// <param name="Departures">
/// Grows with those withholdings after which the user may have left just now: all but a gap in the ticks, waking up and
/// the message of an unlock.
/// </param>
/// <param name="InDoubtBeforeUs">
/// A user who did something before this may have left since: it is a second before the end of the latest gap in the ticks,
/// and nobody knows where in the gap the PC slept.
/// </param>
/// <param name="Start">
/// How the open pen session began, or null without one. A session that takes the place of one with the same key began
/// with that one.
/// </param>
/// <param name="HasMissedTicks">
/// Whether no tick has come for too long. After a sleep the session may be one from before it, which only a tick ends.
/// </param>
internal sealed record ServerStatus(
    bool IsPaused, byte[]? ConnectedKeyId, PairingStep Pairing, long? LastPenInputUs = null,
    bool PairingFailed = false, bool IsDesktopClosed = false, bool IsAwaitingSleep = false, bool IsStalled = false,
    bool IsWithheld = false, long Withholdings = 0, long Sessions = 0, long Departures = 0,
    long InDoubtBeforeUs = long.MinValue, SessionStart? Start = null, bool HasMissedTicks = false);
