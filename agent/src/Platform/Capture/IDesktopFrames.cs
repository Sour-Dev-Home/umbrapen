#if DEBUG
namespace Umbrapen.Platform.Capture;

/// <summary>
/// The calls that read the screen, and nothing else (ADR 0016, step 4). All that is decided about them is in
/// <see cref="ScreenCapture"/>, which the tests run with a fake: no test reads a real screen. Results are Windows' own,
/// 0 for success. One thread uses it.
/// </summary>
internal interface IDesktopFrames : IDisposable
{
    /// <summary>The graphics card of the monitor. It goes with this object.</summary>
    GraphicsDevice Device { get; }

    /// <summary>
    /// Waits for a new picture of the whole monitor. The wait can't be cancelled. After a 0 the frame belongs to the
    /// caller, who gives back the texture and then calls <see cref="ReleaseFrame"/>.
    /// </summary>
    int Acquire(int waitMs, out FrameInfo info, out nint texture);

    int ReleaseFrame();

    /// <summary>
    /// The areas that Windows reports as changed in the picture that is held, for the figures. Fails also when they don't
    /// fit; then the count is 0.
    /// </summary>
    int DirtyAreas(Span<DesktopRect> areas, out int count);

    /// <summary>The same for the areas that only moved.</summary>
    int MovedAreas(Span<DesktopMove> areas, out int count);

    /// <summary>
    /// The pixels that <see cref="Device"/> copied into a texture. Waits for the copy, and fails when the graphics card
    /// was removed or reset.
    /// </summary>
    int Map(nint texture, out nint pixels, out int stride) => Device.Map(texture, out pixels, out stride);

    /// <summary>Ends what <see cref="Map"/> gave.</summary>
    void Unmap(nint texture) => Device.Unmap(texture);
}
#endif
