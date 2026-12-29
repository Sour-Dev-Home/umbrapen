using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// Pictures of the real screen, cut to the agreed area and then to the view that fingers moved inside it (ADR 0016,
/// steps 4 and 5), and made smaller where that is larger than a picture may be. The agreed area is kept whole: Windows
/// gives nothing while the screen stands still, and a moved view shows another part of it. Nothing goes to a file, a log
/// or an error. A release holds this too, but nothing in it makes one yet (docs/release-listener-plan.md, step 14).
/// </summary>
internal sealed partial class ScreenPictures : INamedPictureSource
{
    private const int BytesPerPixel = 4;

    // How long a moved view may go unnoticed while the screen stands still. About a picture's time.
    private const int LookAtViewEveryMs = 15;
    private const int LookOnlyMs = 1;

    // The same picture will hardly fit the next time, and compressing it takes tens of milliseconds.
    private const long AgainAfterUs = 1_000_000;

    private readonly MirrorScope _agreed;
    private readonly Func<PenView?> _view;
    private readonly ScreenCapture _capture;
    private readonly PixelReader _take;

    // The agreed area as it was last seen, in full size. Pinned, so that the garbage collector leaves no copy elsewhere.
    private readonly byte[] _area;
    private readonly int _areaStride;

    // Where the area changed since the picture of the view was brought up to date.
    private readonly ChangedTiles _changes;
    private readonly PictureJpeg _picture;
    private readonly Backdrop _backdrop;
    private bool _hasArea;
    private bool _isAreaNew;

    private PenView? _shown;
    private PenRegion _part;
    private PictureShrinker _shrinker;
    private PictureHeader _header;
    private bool _isSent;

    // What a client that takes tiles still needs of this view, and what compresses it.
    private ViewTiles _tiles;
    private readonly PieceMaker _make;

    // Whether the last picture was refused, so that the next one goes even if nothing changes.
    private bool _isRefused;

    // The time of the last call that had one, and when a picture fitted in no packet.
    private long _nowUs;
    private long? _failedUs;

    // Whether the picture shows all of this view, but for what is marked.
    private bool _isWhole;

    public static string WhatItShows =>
        "This is your real screen, live. The iPad can see all that shows on it: other programs' windows, "
        + "messages, and passwords wherever they can be read. Windows is asked to keep Umbrapen's own window out, but "
        + "promises nothing.";

    public static void EndThread() => WpfThread.End();

    /// <param name="agreed">What the user agreed to show.</param>
    /// <param name="open">Opens the monitor, on the thread that makes the pictures.</param>
    /// <param name="view">What the iPad covers now, or null when nobody knows. It must not wait.</param>
    public ScreenPictures(MirrorScope agreed, Func<MonitorPlace, IDesktopFrames?> open, Func<PenView?> view)
    {
        (_agreed, _view) = (agreed, view);
        _capture = new ScreenCapture(agreed, open);
        var (width, height) = (agreed.Area.Width, agreed.Area.Height);
        _areaStride = width * BytesPerPixel;
        _area = GC.AllocateArray<byte>(_areaStride * height, pinned: true);
        // For every part: one that isn't made smaller fits in the area, and any other in the longest side.
        _picture = new PictureJpeg(
            Math.Min(width, PictureCodec.MaxSidePixels), Math.Min(height, PictureCodec.MaxSidePixels));
        _backdrop = new Backdrop(agreed, width, height);
        _make = _picture.TryMakePart;
        (_shrinker, _tiles) = Show(view());
        _changes = new ChangedTiles(width, height);
        _take = (pixels, stride, part) =>
        {
            _isAreaNew |= _changes.CopyPart(pixels, stride, part, _area, _areaStride);
            _hasArea = true;
        };
    }

    public bool WaitForChange(out PictureLoss? loss)
    {
        // What CatchUp found waits for no new picture of the screen, and nor does one that couldn't be sent.
        var isUnsent = _failedUs is { } failedUs && _nowUs - failedUs >= AgainAfterUs;
        var isDue = _hasArea
            && (!ShowsPresentView || (KnowsView && (isUnsent || _isRefused || !_changes.IsClear)));
        return _capture.WaitForChange(isDue ? LookOnlyMs : LookAtViewEveryMs, out loss) || (isDue && loss is null);
    }

    public bool? CatchUp(long nowUs, out PictureLoss? loss)
    {
        _nowUs = nowUs;
        if (!_capture.ReadRest(nowUs, _take, out loss))
            return null;
        // All that Windows named is in the area already.
        var hasFound = _isAreaNew;
        TellBackdrop();
        return hasFound;
    }

    public bool KnowsView => _header.View != 0;

    public bool ShowsPresentView => ReferenceEquals(_view(), _shown);

    // Windows tells of a change anywhere on the monitor. One outside the view makes no picture, but a new backdrop.
    public bool Draw(long nowUs, out PictureLoss? loss)
    {
        _nowUs = nowUs;
        // Without a new picture of the screen only the view moved, or the last picture wasn't sent.
        var isRead = _capture.Read(nowUs, _take, out loss);
        MeasureFrame(isRead);
        TellBackdrop();
        if (loss is not null || !_hasArea)
            return false;
        var view = _view();
        if (!ReferenceEquals(view, _shown))
            (_shrinker, _tiles) = Show(view);
        // No known view: the number 0 is a backdrop's.
        if (!KnowsView)
            return false;
        var isNew = Shrink();
        _tiles.Add(_shrinker.Changed);
        // Before the first picture of a view the buffer holds another one's, or nothing.
        if (_isSent && isRead)
            MeasureTiles();
        _shrinker.ForgetChanges();
        return isNew || !_isSent;
    }

    // For the figures. All three are gone from a release (ScreenPictures.Measuring.cs).
    partial void MeasureFrame(bool isRead);

    partial void MeasureTiles();

    partial void ForgetFigures();

    /// <summary>Brings the picture up to date: all of it for a new view, and then only what changed in the area.</summary>
    private bool Shrink()
    {
        var view = new PenRegion(
            _part.Left - _agreed.Area.Left, _part.Top - _agreed.Area.Top, _part.Width, _part.Height);
        var source = _area.AsSpan((view.Top * _areaStride) + (view.Left * BytesPerPixel));
        if (!_isWhole)
        {
            _changes.Clear();
            _isWhole = true;
            return _shrinker.WritePart(
                source, _areaStride, _picture.Pixels, _picture.Stride, new PenRegion(0, 0, view.Width, view.Height));
        }

        var isNew = false;
        while (_changes.TryTake(out var piece))
        {
            var (left, top) = (Math.Max(piece.Left, view.Left), Math.Max(piece.Top, view.Top));
            var right = Math.Min(piece.Left + piece.Width, view.Left + view.Width);
            var bottom = Math.Min(piece.Top + piece.Height, view.Top + view.Height);
            // One beside the view needs nothing: a view that goes there is made whole.
            if (left < right && top < bottom)
            {
                isNew |= _shrinker.WritePart(
                    source, _areaStride, _picture.Pixels, _picture.Stride,
                    new PenRegion(left - view.Left, top - view.Top, right - left, bottom - top));
            }
        }

        return isNew;
    }

    /// <summary>Passes on where the area changed, while the marks are still there.</summary>
    private void TellBackdrop()
    {
        if (_isAreaNew)
            _backdrop.Changed(_changes);
        _isAreaNew = false;
    }

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        picture = _header;
        // One that didn't fit isn't on the iPad, so the next one goes even if it is the same.
        _isSent = _picture.TryMake(_shrinker.Width, _shrinker.Height, out jpeg);
        _failedUs = _isSent ? null : _nowUs;
        _isRefused = false;
        return _isSent;
    }

    public bool TryCompressTiles(
        out PictureHeader picture, out ReadOnlyMemory<TilePiece> pieces, out ReadOnlyMemory<byte> data)
    {
        picture = _header;
        var isMade = _tiles.TryMake(_make, out pieces, out var length);
        data = _picture.Bytes.AsMemory(0, length);
        return isMade;
    }

    public void Sealed(bool isSealed)
    {
        _tiles.Sealed(isSealed);
        (_isSent, _isRefused) = (isSealed, !isSealed);
        // Tiles can go through after a whole picture that fitted in no packet.
        if (isSealed)
            _failedUs = null;
    }

    /// <summary>None for a view of the whole area: its own picture shows all that a backdrop would.</summary>
    public BackdropNeed Backdrop => _isSent && _part != _agreed.Area ? _backdrop.Need : BackdropNeed.None;

    public bool TryMakeBackdrop(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
        _backdrop.TryMake(_area, _areaStride, out picture, out jpeg);

    public void Clear()
    {
        Array.Clear(_area);
        _changes.Clear();
        _shrinker.Clear();
        _tiles.Clear();
        _picture.Clear();
        _backdrop.Clear();
        // Not from here: only the thread that waits for the screen may use the graphics card.
        _capture.WipeSoon();
    }

    public void Dispose()
    {
        // Not in Clear, which another thread may call.
        ForgetFigures();
        try
        {
            _capture.Dispose();
        }
        finally
        {
            Clear();
        }
    }

    /// <summary>All that holds a picture here, besides the capture's two copies, which it empties itself.</summary>
    internal ReadOnlySpan<byte> Pixels => _picture.Pixels;

    internal byte[] Jpeg => _picture.Bytes;

    internal byte[] Area => _area;

    internal Backdrop BehindView => _backdrop;

    internal ScreenCapture Capture => _capture;

    /// <summary>Whether no place of a change is left.</summary>
    internal bool HasNoMarks => _changes.IsClear && _shrinker.IsClear && _tiles.IsClear && _backdrop.HasNoMarks;

    /// <summary>Turns to another view, and gives what makes its pictures and its tiles. A picture of one is never sent for another.</summary>
    private (PictureShrinker Shrinker, ViewTiles Tiles) Show(PenView? view)
    {
        _shown = view;
        (var number, _part) = _agreed.Shown(view);
        if (_part == _agreed.Area)
            _backdrop.Forget();
        // Null only in the constructor.
        _shrinker?.Clear();
        _tiles?.Clear();
        var shrinker = new PictureShrinker(_part.Width, _part.Height, PictureCodec.MaxSidePixels);
        _header = _agreed.Header(number, _part, (ushort)shrinker.Width, (ushort)shrinker.Height);
        (_isSent, _isWhole, _isRefused, _failedUs) = (false, false, false, null);
        return (shrinker, new ViewTiles(shrinker.Width, shrinker.Height));
    }
}
