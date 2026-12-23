#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// Pictures of the real screen, cut to the agreed area (ADR 0016, step 4). The pixels are copied once, from the graphics
/// card's memory to where the encoder reads them, and made smaller on the way when the area is larger than a picture may
/// be. Nothing goes to a file, a log or an error.
/// </summary>
internal sealed class ScreenPictures : INamedPictureSource
{
    private readonly ScreenCapture _capture;
    private readonly PictureShrinker _shrinker;
    private readonly PictureJpeg _picture;
    private readonly PictureHeader _header;
    private readonly PixelReader _take;
    private bool _isSent;
    private bool _isNew;

    public static string WhatItShows =>
        "This is your real screen, live. The iPad sees all that shows in the drawing area: other programs' windows, "
        + "messages, and passwords wherever they can be read. Windows is asked to keep Umbrapen's own window out, but "
        + "promises nothing.";

    /// <param name="agreed">What the user agreed to show.</param>
    /// <param name="open">Opens the monitor, on the thread that makes the pictures.</param>
    public ScreenPictures(MirrorScope agreed, Func<MonitorPlace, IDesktopFrames?> open)
    {
        _capture = new ScreenCapture(agreed, open);
        _shrinker = new PictureShrinker(agreed.Area.Width, agreed.Area.Height, PictureCodec.MaxSidePixels);
        _picture = new PictureJpeg(_shrinker.Width, _shrinker.Height);
        _header = agreed.Header(view: 0, (ushort)_shrinker.Width, (ushort)_shrinker.Height);
        _take = (pixels, stride) => _isNew = _shrinker.Write(pixels, stride, _picture.Pixels);
    }

    public bool WaitForChange(out PictureLoss? loss) => _capture.WaitForChange(out loss);

    // Windows tells of a change anywhere on the monitor. One outside the agreed area sends nothing, so that not even its
    // moment can be seen on the network.
    public bool Draw(long nowUs, out PictureLoss? loss) => _capture.Read(_take, out loss) && (_isNew || !_isSent);

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        picture = _header;
        // One that didn't fit isn't on the iPad, so the next one goes even if it is the same.
        return _isSent = _picture.TryMake(out jpeg);
    }

    public void Clear()
    {
        _shrinker.Clear();
        _picture.Clear();
    }

    public void Dispose()
    {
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
}
#endif
