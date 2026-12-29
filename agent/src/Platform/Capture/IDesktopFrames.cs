using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Capture;

/// <summary>
/// The calls that read the screen, and nothing else (ADR 0016, step 4). All that is decided about them is in
/// <see cref="ScreenCapture"/>, which the tests run with a fake: no test reads a real screen. Results are Windows' own,
/// 0 for success. Only the thread that opened it may use it: most of its calls and the card's context may not run at the same
/// time (docs/raw-sources/ms-direct3d-context-one-thread.md).
/// </summary>
internal interface IDesktopFrames : IDisposable
{
    const int MoreData = unchecked((int)0x887A_0003); // DXGI_ERROR_MORE_DATA, dxgi-error

    /// <summary>The graphics card of the monitor. It goes with this object.</summary>
    GraphicsDevice Device { get; }

    /// <summary>
    /// Waits for a new picture of the whole monitor. The wait can't be cancelled. After a 0 the frame belongs to the
    /// caller, who gives back the texture and then calls <see cref="ReleaseFrame"/>.
    /// </summary>
    int Acquire(int waitMs, out FrameInfo info, out nint texture);

    int ReleaseFrame();

    /// <summary>
    /// The areas that Windows reports as changed in the picture that is held. Fails also when they don't fit; then the count
    /// is 0.
    /// </summary>
    int DirtyAreas(Span<DesktopRect> areas, out int count);

    /// <summary>The same for the areas that only moved.</summary>
    int MovedAreas(Span<DesktopMove> areas, out int count);

    /// <summary>
    /// The result of either list, or a failure for a yes with more bytes than there was room for, or with a part of an area:
    /// a list that was cut short would leave a change out.
    /// </summary>
    static int Checked(int result, uint used, int room, int size, out int count)
    {
        var isWhole = used % (uint)size == 0 && used / (uint)size <= (uint)room;
        count = result == 0 && isWhole ? (int)(used / (uint)size) : 0;
        return result == 0 && !isWhole ? MoreData : result;
    }

    /// <summary>As <see cref="GraphicsDevice.CopyArea"/>.</summary>
    void CopyArea(nint from, PenRegion area, nint to, int left = 0, int top = 0) =>
        Device.CopyArea(from, area, to, left, top);

    /// <summary>
    /// The pixels that <see cref="CopyArea"/> put into a texture. Waits for the copy, and fails when the graphics card
    /// was removed or reset.
    /// </summary>
    int Map(nint texture, out nint pixels, out int stride) => Device.Map(texture, out pixels, out stride);

    /// <summary>Ends what <see cref="Map"/> gave.</summary>
    void Unmap(nint texture) => Device.Unmap(texture);
}
