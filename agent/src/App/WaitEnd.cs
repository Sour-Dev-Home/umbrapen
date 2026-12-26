namespace Umbrapen.App;

/// <summary>Why a wait for a paired iPad ended although nobody ended it (ADR 0018).</summary>
internal enum WaitEnd
{
    None,

    /// <summary>No iPad came within the 10 minutes.</summary>
    TimeOver,

    /// <summary>The PC was locked, slept or stood still, or may have.</summary>
    Interrupted,

    /// <summary>The port couldn't open for so long after the click that nobody expects it any more.</summary>
    NotReady,
}
