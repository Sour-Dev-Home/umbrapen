#if DEBUG
using System.Runtime.InteropServices;
using Umbrapen.Core.Delay;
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

    // A guess at more than Windows reports for one picture. Past it the share is left out of the figures.
    private const int MostAreas = 256;

    // docs/raw-sources/ms-desktop-duplication-and-direct3d-copies.md
    private const int WaitTimeout = unchecked((int)0x887A_0027); // DXGI_ERROR_WAIT_TIMEOUT

    // Empty but while they are added up. Pinned, so that the garbage collector leaves no copy elsewhere.
    private readonly DesktopRect[] _dirty = GC.AllocateArray<DesktopRect>(MostAreas, pinned: true);
    private readonly DesktopMove[] _moved = GC.AllocateArray<DesktopMove>(MostAreas, pinned: true);

    private IDesktopFrames? _frames;
    private nint _cut;
    private nint _frame;
    private bool _hasFirst;
    private PictureLoss? _lost;

    /// <summary>The texture that the area is copied to. Empty but for the time of a <see cref="Read"/>.</summary>
    internal nint Cut => _cut;

    /// <summary>Whether it holds a place that Windows reported as changed.</summary>
    internal bool HasAreas => MemoryMarshal.AsBytes(_dirty.AsSpan()).ContainsAnyExcept((byte)0)
        || MemoryMarshal.AsBytes(_moved.AsSpan()).ContainsAnyExcept((byte)0);

    /// <summary>For the figures: about the picture that was waited for last.</summary>
    public PictureFacts Facts { get; private set; }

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
            // What the first one says is about the time before anybody looked.
            Facts = !_hasFirst ? default : new PictureFacts(
                SystemClock.MicrosAt(info.LastPresentTime), (int)Math.Min(info.AccumulatedFrames, int.MaxValue));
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
            // Only while the picture is held does Windows say what changed in it. Before the copy, so that a call that
            // hangs or throws leaves none of the screen in it.
            if (Facts.Frames is not null)
                Facts = Facts with { Reported01 = Reported01(monitor) };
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
        Facts = default;
        _ = TryLetGo();
        _lost ??= PictureLoss.Unknown;
        if (_cut != 0)
            Marshal.Release(_cut);
        _cut = 0;
        _frames?.Dispose();
        _frames = null;
    }

    /// <summary>
    /// The share of the monitor that Windows reports as changed, or null when it doesn't say. A failure here ends
    /// nothing: the calls that matter fail too when the screen is lost. It can be too large: Windows may merge areas over
    /// pixels that didn't change (docs/raw-sources/ms-desktop-duplication-and-direct3d-copies.md), and one that moved
    /// and changed too counts twice.
    /// </summary>
    private double? Reported01(PenRegion monitor)
    {
        try
        {
            if (_frames!.DirtyAreas(_dirty, out var dirtyCount) != 0
                || _frames.MovedAreas(_moved, out var movedCount) != 0)
            {
                return null;
            }

            var pixels = 0L;
            foreach (var area in _dirty.AsSpan(0, dirtyCount))
                pixels += area.Pixels;
            foreach (var area in _moved.AsSpan(0, movedCount))
                pixels += area.To.Pixels;
            return Math.Clamp((double)pixels / ((long)monitor.Width * monitor.Height), 0, 1);
        }
        finally
        {
            // Their places stay nowhere.
            Array.Clear(_dirty);
            Array.Clear(_moved);
        }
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
