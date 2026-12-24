#if DEBUG
namespace Umbrapen.Session.Sessions;

/// <summary>Whether a source has a backdrop to send: a small picture of the whole agreed monitor (ADR 0016).</summary>
internal enum BackdropNeed
{
    /// <summary>Nothing changed since the last one, no picture of the view went yet, or the view is the whole monitor.</summary>
    None,

    /// <summary>The iPad has an older one.</summary>
    Stale,

    /// <summary>The iPad has none that belongs to the view that it shows.</summary>
    Missing,
}
#endif
