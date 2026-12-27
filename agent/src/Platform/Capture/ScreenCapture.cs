#if DEBUG
using System.Runtime.InteropServices;
using Umbrapen.Core.Delay;
using Umbrapen.Core.Pen;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Platform.Capture;

/// <summary>
/// Takes the pixels of a part of the agreed area, and nothing from outside the area. They are gone when it returns. A
/// pixel is blue, green, red and a byte without meaning.
/// </summary>
/// <param name="pixels">Begins with the part's first pixel and ends with its last.</param>
/// <param name="stride">Bytes from one row to the next.</param>
/// <param name="part">Where it lies in the agreed area.</param>
internal delegate void PixelReader(ReadOnlySpan<byte> pixels, int stride, PenRegion part);

/// <summary>
/// The agreed area of the agreed monitor, picture by picture (ADR 0016, step 4). The graphics card copies just that area
/// out of Windows' picture, so nothing from around it ever reaches memory that this program reads. Whatever goes wrong
/// loses the screen for good: it never opens it a second time. One thread uses it, but for <see cref="WipeSoon"/>.
/// <para>
/// Of most pictures only the parts are read that Windows names as changed (ADR 0023, step 1). The card keeps the whole
/// area meanwhile, and <see cref="ReadRest"/> reads all of it a little later, so that a part that was missed shows.
/// </para>
/// </summary>
/// <param name="agreed">The monitor, and the area on it.</param>
/// <param name="open">Opens the monitor, or null when Windows doesn't give it. The capture disposes what it gets.</param>
internal sealed class ScreenCapture(MirrorScope agreed, Func<MonitorPlace, IDesktopFrames?> open) : IDisposable
{
    /// <summary>A wait can't be cancelled, so this is how long an end may go unnoticed.</summary>
    public const int LongestWaitMs = 100;

    /// <summary>All is read this long after the last picture of which only parts were read.</summary>
    public const long RestUs = 300_000;

    /// <summary>
    /// And at most this long after the first one. What was missed is found within 2 s (ADR 0023): the rest is for a wait
    /// and for making a picture.
    /// </summary>
    public const long LongestOwedUs = 1_800_000;

    // A guess at more than Windows reports for one picture. Past it everything is read.
    private const int MostAreas = 256;

    // docs/raw-sources/ms-desktop-duplication-and-direct3d-copies.md
    private const int WaitTimeout = unchecked((int)0x887A_0027); // DXGI_ERROR_WAIT_TIMEOUT

    private readonly PenRegion _all = new(0, 0, agreed.Area.Width, agreed.Area.Height);

    // Places on the screen: empty but while a picture is read. Pinned, so that the garbage collector leaves no copy
    // elsewhere. An area that moved counts at its old and at its new place.
    private readonly DesktopRect[] _dirty = GC.AllocateArray<DesktopRect>(MostAreas, pinned: true);
    private readonly DesktopMove[] _moved = GC.AllocateArray<DesktopMove>(MostAreas, pinned: true);
    private readonly PenRegion[] _parts = GC.AllocateArray<PenRegion>(3 * MostAreas, pinned: true);
    private int _partCount;

    private IDesktopFrames? _frames;
    private nint _cut;
    private nint _own;
    private nint _frame;
    private bool _hasFirst;
    private PictureLoss? _lost;

    private bool _isCutEmpty = true;
    private bool _isOwnFilled;
    private long _lastUs;
    private long? _owedSinceUs;

    // Set by any thread. All else belongs to the one that waits and reads.
    private volatile bool _mustWipe;

    /// <summary>The texture that the processor reads. Empty but for the time of a read.</summary>
    internal nint Cut => _cut;

    /// <summary>The texture on the graphics card. It holds the area while <see cref="ReadRest"/> is owed.</summary>
    internal nint Own => _own;

    /// <summary>Whether it holds a place that Windows reported as changed.</summary>
    internal bool HasAreas => MemoryMarshal.AsBytes(_dirty.AsSpan()).ContainsAnyExcept((byte)0)
        || MemoryMarshal.AsBytes(_moved.AsSpan()).ContainsAnyExcept((byte)0)
        || _parts.AsSpan().ContainsAnyExcept(default(PenRegion));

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
        if (result == 0)
            _frame = frame;
        // First of all, whatever the wait gave: an end came meanwhile, and only this thread may do it.
        if (_mustWipe)
            Wipe();
        if (result == WaitTimeout)
            return false;
        // No error proves its cause, so none is named (ADR 0016, "When unsure, it ends").
        if (result != 0)
            return Lose(PictureLoss.Unknown, out loss);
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

    /// <summary>
    /// Hands on the agreed area of the picture that was waited for, or only the parts of it that Windows names as changed,
    /// one after another. False when there is none.
    /// </summary>
    /// <param name="nowUs">The time, on the clock that <see cref="ReadRest"/> is asked with too.</param>
    /// <param name="read">Takes the pixels.</param>
    /// <param name="loss">Null while the screen isn't lost.</param>
    public bool Read(long nowUs, PixelReader read, out PictureLoss? loss)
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
            if (Facts.Frames is not null && ListParts(monitor))
            {
                (_isOwnFilled, _isCutEmpty) = (true, false);
                _frames!.CopyArea(_frame, agreed.Cut, _own);
                foreach (var part in _parts.AsSpan(0, _partCount))
                    _frames.CopyArea(_own, part, _cut, part.Left, part.Top);
                isRead = ReadCopy(read, _parts.AsSpan(0, _partCount), isNew: true);
                _lastUs = nowUs;
                _owedSinceUs ??= nowUs;
            }
            else
            {
                _isCutEmpty = false;
                _frames!.CopyArea(_frame, agreed.Cut, _cut);
                isRead = ReadCopy(read, [_all], isNew: true);
                // It is older than what was read.
                if (isRead)
                    Wipe();
            }
        }
        finally
        {
            Array.Clear(_parts);
            // Also when the copy couldn't be mapped.
            _ = TryLetGo();
        }

        return isRead || Lose(PictureLoss.Unknown, out loss);
    }

    /// <summary>
    /// Hands on all of the last picture once it is due, when only parts of it were read: what Windows didn't name, or what
    /// this program got wrong, is in there. No new picture is needed, so it also works while the screen stands still. False
    /// when nothing is due. It must not be called during a wait.
    /// </summary>
    public bool ReadRest(long nowUs, PixelReader read, out PictureLoss? loss)
    {
        loss = _lost;
        if (_mustWipe)
            Wipe();
        if (loss is not null || _owedSinceUs is not { } sinceUs
            || (nowUs - _lastUs < RestUs && nowUs - sinceUs < LongestOwedUs))
        {
            return false;
        }

        _isCutEmpty = false;
        _frames!.CopyArea(_own, _all, _cut);
        // A newer picture that was waited for meanwhile stays held.
        if (!ReadCopy(read, [_all], isNew: false))
            return Lose(PictureLoss.Unknown, out loss);
        Wipe();
        return true;
    }

    /// <summary>
    /// The end has come: the thread that uses this wipes the graphics card as soon as its wait returns, and at
    /// <see cref="Dispose"/> at the latest. From any thread, and it calls nothing. No other thread may do the wiping: most
    /// calls of a capture and the card's context may not run at the same time
    /// (docs/raw-sources/ms-direct3d-context-one-thread.md). So while a wait hangs, the card keeps its copy.
    /// </summary>
    public void WipeSoon() => _mustWipe = true;

    /// <summary>
    /// Leaves nothing of the screen on the graphics card, and owes no <see cref="ReadRest"/> any more. A card that is gone
    /// or hangs can't be wiped.
    /// </summary>
    private void Wipe()
    {
        _mustWipe = false;
        _owedSinceUs = null;
        // The zeros come from the readable texture. Its last read may have failed for a moment only, so it gets one more try.
        if ((!_isCutEmpty && !TryEmptyCut()) || !_isOwnFilled)
            return;
        _frames!.CopyArea(_cut, _all, _own);
        // The copy may only be queued. This waits for it, because the processor could write there now.
        if (_frames.Map(_cut, out _, out _) != 0)
            return;
        _frames.Unmap(_cut);
        _isOwnFilled = false;
    }

    public void Dispose()
    {
        Facts = default;
        _ = TryLetGo();
        _lost ??= PictureLoss.Unknown;
        try
        {
            Wipe();
        }
        finally
        {
            if (_cut != 0)
                Marshal.Release(_cut);
            if (_own != 0)
                Marshal.Release(_own);
            (_cut, _own, _isOwnFilled, _isCutEmpty) = (0, 0, false, true);
            _frames?.Dispose();
            _frames = null;
        }
    }

    /// <summary>
    /// Asks Windows what changed, for the figures and for the parts to read. False when everything has to be read: it
    /// doesn't say, it says nothing or nonsense, or so much that parts save nothing. A failure here ends nothing: the calls
    /// that matter fail too when the screen is lost.
    /// </summary>
    private bool ListParts(PenRegion monitor)
    {
        _partCount = 0;
        try
        {
            if (_frames!.DirtyAreas(_dirty, out var dirtyCount) != 0
                || _frames.MovedAreas(_moved, out var movedCount) != 0)
            {
                return false;
            }

            var isUsable = dirtyCount + movedCount > 0;
            // Too large when Windows merges areas over pixels that didn't change
            // (docs/raw-sources/ms-desktop-duplication-and-direct3d-copies.md), or when one moved and changed too.
            var pixels = 0L;
            foreach (var area in _dirty.AsSpan(0, dirtyCount))
            {
                pixels += area.Pixels;
                isUsable &= TryAddPart(monitor, area.Left, area.Top, area.Right, area.Bottom);
            }

            foreach (var move in _moved.AsSpan(0, movedCount))
            {
                var to = move.To;
                pixels += to.Pixels;
                isUsable &= TryAddPart(monitor, to.Left, to.Top, to.Right, to.Bottom)
                    && TryAddPart(
                        monitor, move.FromX, move.FromY, (long)move.FromX + to.Right - to.Left,
                        (long)move.FromY + to.Bottom - to.Top);
            }

            Facts = Facts with
            {
                Reported01 = Math.Clamp((double)pixels / ((long)monitor.Width * monitor.Height), 0, 1),
            };
            // Reading waits for the copy to the card's own texture, so at least one pixel is always read.
            if (_partCount == 0)
                _parts[_partCount++] = new PenRegion(0, 0, 1, 1);
            var toRead = 0L;
            foreach (var part in _parts.AsSpan(0, _partCount))
                toRead += (long)part.Width * part.Height;
            // Past three quarters, reading all at once costs less than parts now and the rest later (a first guess).
            return isUsable && toRead * 4 <= (long)_all.Width * _all.Height * 3;
        }
        finally
        {
            // Their places stay nowhere.
            Array.Clear(_dirty);
            Array.Clear(_moved);
        }
    }

    /// <summary>
    /// Adds what of a rectangle on the monitor lies in the agreed area. False for one that no picture of this monitor can
    /// have, or that is empty.
    /// </summary>
    private bool TryAddPart(PenRegion monitor, long left, long top, long right, long bottom)
    {
        if (left < 0 || top < 0 || left >= right || top >= bottom || right > monitor.Width || bottom > monitor.Height)
            return false;
        var cut = agreed.Cut;
        (left, top) = (Math.Max(left - cut.Left, 0), Math.Max(top - cut.Top, 0));
        (right, bottom) = (Math.Min(right - cut.Left, cut.Width), Math.Min(bottom - cut.Top, cut.Height));
        if (left < right && top < bottom)
            _parts[_partCount++] = new PenRegion((int)left, (int)top, (int)(right - left), (int)(bottom - top));
        return true;
    }

    private bool TryEmptyCut()
    {
        if (!TryMapCut(out var copy, out _))
            return false;
        copy.Clear();
        _frames!.Unmap(_cut);
        return _isCutEmpty = true;
    }

    /// <summary>All of the readable texture, from its first pixel to its last.</summary>
    private unsafe bool TryMapCut(out Span<byte> copy, out int stride)
    {
        copy = default;
        if (_frames!.Map(_cut, out var pixels, out stride) != 0)
            return false;
        copy = new Span<byte>((void*)pixels, (stride * (_all.Height - 1)) + (_all.Width * sizeof(uint)));
        return true;
    }

    /// <summary>Waits for the copies, gives the whole picture back if it is of a new one, and hands on each part.</summary>
    private bool ReadCopy(PixelReader read, ReadOnlySpan<PenRegion> parts, bool isNew)
    {
        // The copies may only be queued until this returns, so Windows' picture is kept until then.
        if (!TryMapCut(out var copy, out var stride))
            return false;
        try
        {
            // At once, though Windows advises to keep it until the next one: the whole monitor is in it.
            if (isNew && !TryLetGo())
                return false;
            foreach (var part in parts)
            {
                read(
                    copy.Slice(
                        (part.Top * stride) + (part.Left * sizeof(uint)),
                        ((part.Height - 1) * stride) + (part.Width * sizeof(uint))),
                    stride, part);
            }

            return true;
        }
        finally
        {
            // Now and not at the end: while a later call hangs, nobody could. Outside the parts it is empty already.
            foreach (var part in parts)
            {
                for (var y = part.Top; y < part.Top + part.Height; y++)
                    copy.Slice((y * stride) + (part.Left * sizeof(uint)), part.Width * sizeof(uint)).Clear();
            }

            _frames!.Unmap(_cut);
            _isCutEmpty = true;
        }
    }

    private bool TryOpen()
    {
        _frames = open(agreed.Monitor);
        return _frames is not null
            && _frames.Device.CreateReadable(_all.Width, _all.Height, out _cut) == 0
            && _frames.Device.CreateOnCard(_all.Width, _all.Height, out _own) == 0;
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
        // Nothing reads the rest any more.
        Wipe();
        return false;
    }
}
#endif
