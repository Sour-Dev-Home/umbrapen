using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;

namespace Umbrapen.Platform.Capture;

/// <summary>
/// Which parts of a picture Windows names as changed (ADR 0023, step 1). It gives places only, no content. They choose what
/// is read, are cleared before <see cref="Read"/> returns, and go to no log and no file.
/// </summary>
internal sealed partial class ScreenCapture
{
    // A guess at more than Windows reports for one picture. Past it everything is read.
    private const int MostAreas = 256;

    // Places on the screen: empty but while a picture is read. Pinned, so that the garbage collector leaves no copy
    // elsewhere. An area that moved counts at its old and at its new place.
    private readonly DesktopRect[] _dirty = GC.AllocateArray<DesktopRect>(MostAreas, pinned: true);
    private readonly DesktopMove[] _moved = GC.AllocateArray<DesktopMove>(MostAreas, pinned: true);
    private readonly PenRegion[] _parts = GC.AllocateArray<PenRegion>(3 * MostAreas, pinned: true);
    private int _partCount;

    /// <summary>Whether it holds a place that Windows reported as changed.</summary>
    internal bool HasAreas => MemoryMarshal.AsBytes(_dirty.AsSpan()).ContainsAnyExcept((byte)0)
        || MemoryMarshal.AsBytes(_moved.AsSpan()).ContainsAnyExcept((byte)0)
        || _parts.AsSpan().ContainsAnyExcept(default(PenRegion));

    /// <summary>
    /// Asks Windows what changed, for the parts to read. False when everything has to be read: it doesn't say, it says
    /// nothing or nonsense, or so much that parts save nothing. A failure here ends nothing: the calls that matter fail too
    /// when the screen is lost.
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
            foreach (var area in _dirty.AsSpan(0, dirtyCount))
                isUsable &= TryAddPart(monitor, area.Left, area.Top, area.Right, area.Bottom);
            foreach (var move in _moved.AsSpan(0, movedCount))
            {
                var to = move.To;
                isUsable &= TryAddPart(monitor, to.Left, to.Top, to.Right, to.Bottom)
                    && TryAddPart(
                        monitor, move.FromX, move.FromY, (long)move.FromX + to.Right - to.Left,
                        (long)move.FromY + to.Bottom - to.Top);
            }

            MeasureChanges(_dirty.AsSpan(0, dirtyCount), _moved.AsSpan(0, movedCount), monitor);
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
}
