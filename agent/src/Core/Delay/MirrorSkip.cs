#if DEBUG
namespace Umbrapen.Core.Delay;

/// <summary>Why a turn of the thread that sends made no picture of the view.</summary>
public enum MirrorSkip
{
    /// <summary>Less than a 60th of a second since the last one. The screen isn't asked, so it may have changed.</summary>
    NotDue,

    /// <summary>One was due, but two packets still wait for the iPad's answer.</summary>
    NoRoom,

    /// <summary>
    /// The screen was asked, and the view shows nothing that it didn't show before. Not when no view is known.
    /// </summary>
    NothingNew,
}
#endif
