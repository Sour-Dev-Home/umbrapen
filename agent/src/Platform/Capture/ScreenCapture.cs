#if DEBUG
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Platform.Capture;

/// <summary>
/// Takes the pixels of the agreed area, and only those. They are gone when it returns. Rows are
/// <paramref name="stride"/> bytes apart, and a pixel is blue, green, red and a byte without meaning.
/// </summary>
internal delegate void PixelReader(ReadOnlySpan<byte> pixels, int stride);

/// <summary>
/// The agreed area of the agreed monitor, picture by picture (ADR 0016, step 4). The graphics card copies just that area
/// out of Windows' picture, so nothing from around it ever reaches memory that this program reads. Whatever goes wrong
/// loses the screen for good: it never opens it a second time. One thread uses it.
/// </summary>
/// <param name="agreed">The monitor, and the area on it.</param>
/// <param name="open">Opens the monitor, or null when Windows doesn't give it. The capture disposes what it gets.</param>
internal sealed class ScreenCapture(MirrorScope agreed, Func<MonitorPlace, IDesktopFrames?> open) : IDisposable
{
    /// <summary>A wait can't be cancelled, so this is how long an end may go unnoticed.</summary>
    public const int LongestWaitMs = 100;

    // docs/raw-sources/ms-desktop-duplication-and-direct3d-copies.md
    private const int WaitTimeout = unchecked((int)0x887A_0027); // DXGI_ERROR_WAIT_TIMEOUT

    private IDesktopFrames? _frames;
    private nint _cut;
    private nint _frame;
    private bool _hasFirst;
    private PictureLoss? _lost;

    /// <summary>The texture that the area is copied to. Empty but for the time of a <see cref="Read"/>.</summary>
    internal nint Cut => _cut;

    /// <summary>
    /// Waits until the monitor shows something new, for 100 ms at most. True when there is a picture to
    /// <see cref="Read"/>.
    /// </summary>
    public bool WaitForChange(out PictureLoss? loss) => WaitForChange(LongestWaitMs, out loss);

    /// <summary>The same with a shorter wait, for a caller that has something else to look at.</summary>
    public bool WaitForChange(int waitMs, out PictureLoss? loss)
    {
        loss = _lost;
        if (loss is not null)
            return false;
        if (_frame != 0)
            return true;
        if (_frames is null && !TryOpen())
            return Lose(PictureLoss.NotStarted, out loss);

        var result = _frames!.Acquire(waitMs, out var info, out var frame);
        if (result == WaitTimeout)
            return false;
        // No error proves its cause, so none is named (ADR 0016, "When unsure, it ends").
        if (result != 0)
            return Lose(PictureLoss.Unknown, out loss);
        _frame = frame;
        // ProtectedContentMaskedOut ends nothing: by Windows' documentation that content is already black, and our own
        // kept-out window probably sets it (ADR 0016, "Protected content").
        // The first one is the screen as it is, and on one that stands still no other may come for a long time. Whether
        // Windows gives a time with it then is [NEEDS VERIFICATION], so it doesn't matter.
        if (info.LastPresentTime != 0 || !_hasFirst)
        {
            _hasFirst = true;
            return true;
        }

        // Only the mouse pointer moved, which isn't in the picture.
        return !TryLetGo() && Lose(PictureLoss.Unknown, out loss);
    }

    /// <summary>Hands on the agreed area of the picture that was waited for. False when there is none.</summary>
    public bool Read(PixelReader read, out PictureLoss? loss)
    {
        loss = _lost;
        if (_frame == 0)
            return false;
        var monitor = agreed.Monitor.Edges;
        // Windows leaves open what a copy from outside a texture does. A picture of another size is of another mode.
        if (GraphicsDevice.ShapeOf(_frame) != new TextureShape(monitor.Width, monitor.Height, GraphicsDevice.Bgra8, 1)
            || !new PenRegion(0, 0, monitor.Width, monitor.Height).Contains(agreed.Cut))
        {
            return Lose(PictureLoss.Unknown, out loss);
        }

        bool isRead;
        try
        {
            _frames!.Device.CopyArea(_frame, agreed.Cut, _cut);
            isRead = ReadCopy(read);
        }
        finally
        {
            // Also when the copy couldn't be mapped.
            _ = TryLetGo();
        }

        return isRead || Lose(PictureLoss.Unknown, out loss);
    }

    public void Dispose()
    {
        _ = TryLetGo();
        _lost ??= PictureLoss.Unknown;
        if (_cut != 0)
            Marshal.Release(_cut);
        _cut = 0;
        _frames?.Dispose();
        _frames = null;
    }

    /// <summary>Waits for the copy, gives the whole picture back and hands on the copy.</summary>
    private unsafe bool ReadCopy(PixelReader read)
    {
        // The copy may only be queued until this returns, so Windows' picture is kept until then. When the graphics card
        // is gone, nobody can clear the copy.
        if (_frames!.Map(_cut, out var pixels, out var stride) != 0)
            return false;
        var copy = new Span<byte>(
            (void*)pixels, (stride * (agreed.Area.Height - 1)) + (agreed.Area.Width * sizeof(uint)));
        try
        {
            // At once, though Windows advises to keep it until the next one: the whole monitor is in it.
            if (!TryLetGo())
                return false;
            read(copy, stride);
            return true;
        }
        finally
        {
            // Now and not at the end: while a later call hangs, nobody could.
            copy.Clear();
            _frames.Unmap(_cut);
        }
    }

    private bool TryOpen()
    {
        _frames = open(agreed.Monitor);
        return _frames is not null
            && _frames.Device.CreateReadable(agreed.Area.Width, agreed.Area.Height, out _cut) == 0;
    }

    /// <summary>Gives the picture of the whole monitor back. False when Windows had taken it away already.</summary>
    private bool TryLetGo()
    {
        if (_frame == 0)
            return true;
        Marshal.Release(_frame);
        _frame = 0;
        return _frames!.ReleaseFrame() == 0;
    }

    private bool Lose(PictureLoss reason, out PictureLoss? loss)
    {
        _ = TryLetGo();
        loss = _lost = reason;
        return false;
    }
}
#endif
