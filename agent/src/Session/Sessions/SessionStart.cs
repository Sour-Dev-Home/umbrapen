namespace Umbrapen.Session.Sessions;

/// <summary>
/// What <see cref="ServerStatus"/> said when the open pen session began: whether the user may have left before it did.
/// </summary>
/// <param name="AtUs">When that was, by the server's clock.</param>
/// <param name="Departures">What the server had counted then.</param>
/// <param name="Withholdings">What it had counted then.</param>
/// <param name="InDoubtBeforeUs">As the status has it, also for a gap in the ticks that no tick had ended yet.</param>
/// <param name="HadCode">
/// Whether the 2 minutes of a pairing code still ran, or a pairing was under way: the port was open for that then.
/// </param>
internal readonly record struct SessionStart(
    long AtUs, long Departures, long Withholdings, long InDoubtBeforeUs, bool HadCode = false);
