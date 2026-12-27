#if DEBUG
using Umbrapen.Core.Delay;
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
/// or an error.
/// </summary>
internal sealed class ScreenPictures : INamedPictureSource
{
    private const int BytesPerPixel = 4;

    // How long a moved view may go unnoticed while the screen stands still. About a picture's time.
    private const int LookAtViewEveryMs = 15;
    private const int LookOnlyMs = 1;

    private readonly MirrorScope _agreed;
    private readonly Func<PenView?> _view;
    private readonly ScreenCapture _capture;
    private readonly PixelReader _take;

    // The agreed area as it was last seen, in full size. Pinned, so that the garbage collector leaves no copy elsewhere.
    private readonly byte[] _area;
    private readonly int _areaStride;
    private readonly PictureJpeg _picture;
    private readonly Backdrop _backdrop;
    private bool _hasArea;

    private PenView? _shown;
    private PenRegion _part;
    private PictureShrinker _shrinker;
    private PictureHeader _header;
    private bool _isSent;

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
        _shrinker = Show(view());
        _take = (pixels, stride) =>
        {
            for (var y = 0; y < height; y++)
                pixels.Slice(y * stride, _areaStride).CopyTo(_area.AsSpan(y * _areaStride));
            _hasArea = true;
            _backdrop.Changed();
        };
    }

    public bool WaitForChange(out PictureLoss? loss)
    {
        var isMoved = _hasArea && !ReferenceEquals(_view(), _shown);
        return _capture.WaitForChange(isMoved ? LookOnlyMs : LookAtViewEveryMs, out loss) || (isMoved && loss is null);
    }

    public PictureFacts Facts { get; private set; }

    public bool KnowsView => _header.View != 0;

    // Windows tells of a change anywhere on the monitor. One outside the view makes no picture, but a new backdrop.
    public bool Draw(long nowUs, out PictureLoss? loss)
    {
        // Without a new picture of the screen only the view moved.
        Facts = _capture.Read(_take, out loss) ? _capture.Facts : default;
        if (loss is not null || !_hasArea)
            return false;
        var view = _view();
        if (!ReferenceEquals(view, _shown))
            _shrinker = Show(view);
        // No known view: the number 0 is a backdrop's.
        if (!KnowsView)
            return false;
        var from = ((_part.Top - _agreed.Area.Top) * _areaStride)
            + ((_part.Left - _agreed.Area.Left) * BytesPerPixel);
        var isNew = _shrinker.Write(
            _area.AsSpan(from), _areaStride, _picture.Pixels, _picture.Stride, out var tiles);
        // Before the first picture of a view the buffer holds another one's, or nothing.
        if (_isSent)
            Facts = Facts with { Tiles = tiles };
        return isNew || !_isSent;
    }

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        picture = _header;
        // One that didn't fit isn't on the iPad, so the next one goes even if it is the same.
        return _isSent = _picture.TryMake(_shrinker.Width, _shrinker.Height, out jpeg);
    }

    /// <summary>None for a view of the whole area: its own picture shows all that a backdrop would.</summary>
    public BackdropNeed Backdrop => _isSent && _part != _agreed.Area ? _backdrop.Need : BackdropNeed.None;

    public bool TryMakeBackdrop(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
        _backdrop.TryMake(_area, _areaStride, out picture, out jpeg);

    public void Clear()
    {
        Array.Clear(_area);
        _shrinker.Clear();
        _picture.Clear();
        _backdrop.Clear();
    }

    public void Dispose()
    {
        // Not in Clear, which another thread may call.
        Facts = default;
        try
        {
            _capture.Dispose();
        }
        finally
        {
            Clear();
        }
    }

    /// <summary>All that holds a picture here, besides the capture's own copy, which is empty between two pictures.</summary>
    internal ReadOnlySpan<byte> Pixels => _picture.Pixels;

    internal byte[] Jpeg => _picture.Bytes;

    internal byte[] Area => _area;

    internal Backdrop BehindView => _backdrop;

    /// <summary>Turns to another view, and gives what makes its pictures. A picture of one is never sent for another.</summary>
    private PictureShrinker Show(PenView? view)
    {
        _shown = view;
        (var number, _part) = _agreed.Shown(view);
        if (_part == _agreed.Area)
            _backdrop.Forget();
        // Null only in the constructor.
        _shrinker?.Clear();
        var shrinker = new PictureShrinker(_part.Width, _part.Height, PictureCodec.MaxSidePixels);
        _header = _agreed.Header(number, _part, (ushort)shrinker.Width, (ushort)shrinker.Height);
        _isSent = false;
        return shrinker;
    }
}
#endif
