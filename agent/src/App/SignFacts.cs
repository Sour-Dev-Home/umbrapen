#if DEBUG
using Umbrapen.Core.Pen;

namespace Umbrapen.App;

/// <summary>What is wrong with the sign on the mirrored monitor, as far as Windows says.</summary>
internal enum SignFault
{
    None,

    /// <summary>Windows didn't answer, or the window is gone.</summary>
    Unknown,
    Hidden,
    Minimised,
    OffTheMonitor,
    NotOnTop,

    /// <summary>On the main monitor, but not where Umbrapen put it.</summary>
    Elsewhere,

    /// <summary>Kept from the screen by Windows, although the window counts as visible.</summary>
    Cloaked,
}

/// <summary>
/// What Windows says about the sign's window (docs/raw-sources/ms-window-visibility.md). It can't say whether another
/// window that is on top too covers it, so nothing here claims that the user sees the sign.
/// </summary>
/// <param name="IsVisible">Whether the window is shown at all.</param>
/// <param name="IsMinimised">Whether it is an icon.</param>
/// <param name="IsOnTop">Whether it is among the windows that stay on top.</param>
/// <param name="IsCloaked">Whether Windows keeps it from the screen, or null when it doesn't say.</param>
/// <param name="Sign">Its edges, or null when Windows doesn't say or it has no size.</param>
/// <param name="Monitor">The main monitor's edges, counted in the same way, or null when Windows doesn't say.</param>
internal readonly record struct SignFacts(
    bool IsVisible, bool IsMinimised, bool IsOnTop, bool? IsCloaked, PenRegion? Sign, PenRegion? Monitor)
{
    /// <summary>Where the sign was put last and how large it was then, or null when that isn't known.</summary>
    public PenRegion? Asked { get; init; }

    /// <summary>The worst that is wrong. What lasts comes before what may pass by itself.</summary>
    public SignFault Fault => this switch
    {
        { Sign: null } or { Monitor: null } or { IsCloaked: null } => SignFault.Unknown,
        { IsVisible: false } => SignFault.Hidden,
        { IsMinimised: true } => SignFault.Minimised,
        { Sign: { } sign, Monitor: { } monitor } when !monitor.Contains(sign) => SignFault.OffTheMonitor,
        { IsOnTop: false } => SignFault.NotOnTop,
        { IsCloaked: true } => SignFault.Cloaked,
        { Asked: { } asked } when asked != Sign => SignFault.Elsewhere,
        _ => SignFault.None,
    };
}
#endif
