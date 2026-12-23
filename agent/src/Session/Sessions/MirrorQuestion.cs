#if DEBUG
namespace Umbrapen.Session.Sessions;

/// <summary>
/// The open question on the PC whether an iPad may see the monitor (ADR 0016). It holds only for the pen session that
/// was open when it appeared, and for a minute.
/// </summary>
internal sealed class MirrorQuestion(uint sessionId, long untilUs, int stops)
{
    public const long LastsUs = 60_000_000;

    public uint SessionId { get; } = sessionId;

    public long UntilUs { get; } = untilUs;

    /// <summary>How often the pictures had been stopped when it opened. A stop since then counts as a no.</summary>
    public int Stops { get; } = stops;
}
#endif
