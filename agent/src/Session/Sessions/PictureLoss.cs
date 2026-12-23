#if DEBUG
namespace Umbrapen.Session.Sessions;

/// <summary>
/// Why a source of pictures lost its access to the screen. Every one ends mirroring (ADR 0016: "When unsure, it
/// ends"); the reason is only told to the user. A source names one only when it knows it.
/// </summary>
internal enum PictureLoss
{
    Unknown,
    ModeChanged,
    FullScreenProgram,
    AdministratorPrompt,

    /// <summary>Windows says that the picture might hold content that it blacked out.</summary>
    ProtectedContent,

    /// <summary>There never was access: Windows refused it, or the monitor wasn't found.</summary>
    NotStarted,
}
#endif
