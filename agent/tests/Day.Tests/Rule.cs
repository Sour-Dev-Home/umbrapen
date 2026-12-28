using System.Reflection;

namespace Umbrapen.Day.Tests;

/// <summary>What must hold after every step of a day.</summary>
/// <param name="Name">The rule in words.</param>
/// <param name="Source">Where it comes from.</param>
internal sealed record Rule(string Name, string Source)
{
    public static readonly Rule UpWhenAlone = new(
        "The pen is never down when no iPad is connected",
        "spec-v0 §5, Session lifetime: every end of a session calls Lift() first");

    public static readonly Rule UpWhilePaused = new(
        "The pen is never down while paused", "spec-v0 §6, Pause: lifts the pen and ignores all packets");

    public static readonly Rule UpWhileLocked = new(
        "The pen is never down while the PC is locked, asleep or only just back",
        "spec-v0 §6, Lock: lifts the pen, and it ends after 10 ticks with an open desktop, or 600 after a sleep's message");

    public static readonly Rule UpInSilence = new(
        "The pen is never down 100 ms after the last frame, nor in range after 250 ms",
        "spec-v0 §4, rule 4: contact_timeout_ms and range_timeout_ms, and the watchdog's 10 ms (§6, Pen)");

    public static readonly Rule DownThenUp = new(
        "Every down has exactly one up", "spec-v0 §6, contract tests every IPenSink must pass, 2");

    public static readonly Rule OnlyALiveSessionMoves = new(
        "Only a packet of a session that hasn't ended moves the pen or presses a key",
        "spec-v0 §5, Session lifetime: none is handled after its end");

    public static readonly Rule NothingDuringAQuestion = new(
        "Nothing moves the pen while the PC asks about a new iPad", "spec-v0 §6, Prompt: keeps the pen away");

    public static readonly Rule OnlyPairedKeys = new(
        "A removed, unknown or spent key gets no answer and never moves the pen",
        "spec-v0 §5: revoking deletes the key; ADR 0018: only a saved key ID gets an answer");

    public static readonly Rule PairedGetsIn = new(
        "A paired iPad gets in again once the PC is ready",
        "spec-v0 §5: a handshake is sent for up to 5 s, and the native app's waits grow to 30 s");

    public static readonly Rule PortOnlyWhereAllowed = new(
        "The port opens, and stays open, only on one clear home network, behind the firewall's rule and not paused",
        "ADR 0012; docs/own-network-check.md, N1 to N6");

    public static readonly Rule PortOnlyWhileNeeded = new(
        "The port closes when nothing needs it any more",
        "ADR 0012: the iPad gone for 10 minutes, 2 after a lock or a pause, or the code over; ADR 0018: a wait of 10");

    public static readonly Rule PortStaysWhileNeeded = new(
        "The port opens when asked and stays open while an iPad is connected or waited for",
        "ADR 0012 and 0018, When");

    public static readonly Rule NothingSavedIsLost = new(
        "A saved pairing or setting is there after a restart, also after a kill",
        "spec-v0 §8: the file is replaced as a whole");

    public static readonly Rule RemovedStaysRemoved = new(
        "A removed iPad isn't back after a restart",
        "spec-v0 §6, Key storage: it tells the user when a removal couldn't be saved");

    public static readonly Rule OneSession = new(
        "One iPad has the pen, and it is the one that the PC shows",
        "spec-v0 §5, One pen session: a different paired device gets Bye (busy)");

    public static readonly Rule WindowSaysTheState = new(
        "The window says what is so",
        "ADR 0018: the window says what it waits for; spec-v0 §6, Lock and Pause");

    public static readonly Rule NoClickIsForgotten = new(
        "After Connect iPad the window waits until an iPad comes, or says that it stopped",
        "ADR 0018, Decisions: a click while the pen is off");

    public static readonly Rule NobodyStaysAfterTheUserLeft = new(
        "No session that began when nothing let an iPad in any more is there after the next look",
        "ADR 0018: a lock or a sleep ends the wait for good; ADR 0012: gone for over 2 minutes means a click");

    public static readonly Rule SecondClickDoesNothing = new(
        "The second click of a double-click does nothing on the button that took the first one's place",
        "ADR 0018, Decisions: a button that has only just appeared");

    public static readonly Rule PlainWords = new(
        "No message shows a stack trace, JSON, a path or an address",
        "threat-model.md, 13; docs/protocol/spec-v0.md §5: the address is in no log, report or error text");

    public static readonly Rule StrokesArrive = new(
        "A stroke on a ready PC is drawn in one piece, also with the pencil held still",
        "spec-v0 §4, rules 1 to 4");

    public static readonly Rule OneUndoForATap = new(
        "A finger tap presses undo once, only when it may, and every key goes up again",
        "spec-v0 §4, rule 7; ADR 0013");

    public static readonly Rule PenGivesNoAccess = new(
        "A click right after the pen's input gives no access", "threat-model.md, 28; ADR 0018: within 2 s");

    public static readonly Rule ProofsAreForgotten = new(
        "Only open connections are remembered", "spec-v0 §6: Ended comes for every connection");

    /// <summary>All of them, so that the control can't forget one.</summary>
    public static IEnumerable<Rule> All => typeof(Rule).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(one => one.GetValue(null)).OfType<Rule>();
}
