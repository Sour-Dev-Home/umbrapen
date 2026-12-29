#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// Pictures that this program draws itself, to try the picture connection (ADR 0016, step 2): a page of made-up
/// writing with a square that moves for 20 s and stands still for 5. Nothing here looks at the screen or at a window.
/// </summary>
internal sealed class MadeUpPictures : INamedPictureSource
{
    private const int Width = 1920;
    private const int Height = 1080;
    private const int BytesPerPixel = 4;
    private const int Stride = Width * BytesPerPixel;

    // The made-up writing: lines of specks, which compress about as badly as a screen full of text.
    private const int LineEveryPx = 24;
    private const int LineHeightPx = 12;
    private const int SpeckPx = 2;
    private const int OneSpeckIn = 32; // For about the 336 KB a picture that was measured for ADR 0016.

    private const int SquarePx = 240;
    private const int SquareTopPx = (Height - SquarePx) / 2;
    private const int SquarePxPerSecond = 480;
    private const long MovingUs = 20_000_000;
    private const long StillUs = 5_000_000;

    private readonly byte[] _page = new byte[Stride * Height];
    private readonly byte[] _pixels = new byte[Stride * Height];
    private readonly PictureJpeg _picture = new(Width, Height);
    private readonly MirrorScope _agreed;
    private readonly Func<PenView?> _view;
    private readonly Backdrop _backdrop;
    private PenView? _shown;
    private PenRegion _part;
    private PictureHeader _header;
    private long? _startUs;
    private bool _isSent;
    private bool _isRefused;

    // Where the picture of the view changed: with the last drawing, and since it was sent.
    private ChangedTiles _changes;
    private ViewTiles _tiles;

    public static string WhatItShows =>
        "This test version sends only made-up pictures, not your screen. "
        + "Whoever holds it can control this PC, click and type.";

    public static void EndThread() => WpfThread.End();

    /// <param name="agreed">What the user agreed to show. The pictures say that they are of that part.</param>
    /// <param name="view">What the iPad covers now, or null when nobody knows.</param>
    public MadeUpPictures(MirrorScope agreed, Func<PenView?> view)
    {
        (_agreed, _view) = (agreed, view);
        _backdrop = new Backdrop(agreed, Width, Height);
        (_changes, _tiles) = Show(view());
        WritePage();
        _page.CopyTo(_pixels.AsSpan());
    }

    public bool KnowsView => _header.View != 0;

    public bool ShowsPresentView => ReferenceEquals(_view(), _shown);

    public bool Draw(long nowUs, out PictureLoss? loss)
    {
        if (!DrawPage(nowUs, out loss))
            return false;
        _changes.CopyPart(
            _pixels.AsSpan((_part.Top * Stride) + (_part.Left * BytesPerPixel)), Stride,
            new PenRegion(0, 0, _part.Width, _part.Height), _picture.Pixels, _picture.Stride);
        _tiles.Add(_changes);
        _changes.Clear();
        return true;
    }

    private bool DrawPage(long nowUs, out PictureLoss? loss)
    {
        loss = null;
        _startUs ??= nowUs;
        var intoUs = (nowUs - _startUs.Value) % (MovingUs + StillUs);
        var view = _view();
        var isMoved = !ReferenceEquals(view, _shown);
        if (isMoved)
            (_changes, _tiles) = Show(view);
        // No known view: the number 0 is a backdrop's.
        if (!KnowsView)
            return false;
        if (intoUs >= MovingUs)
            return isMoved || _isRefused;

        // The square's rows are put back, and drawn again further right.
        _page.AsSpan(SquareTopPx * Stride, SquarePx * Stride).CopyTo(_pixels.AsSpan(SquareTopPx * Stride));
        var left = (int)(intoUs * SquarePxPerSecond / 1_000_000 % (Width - SquarePx));
        for (var y = SquareTopPx; y < SquareTopPx + SquarePx; y++)
            _pixels.AsSpan((y * Stride) + (left * BytesPerPixel), SquarePx * BytesPerPixel).Fill(0x60);
        _backdrop.Changed();
        return true;
    }

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        picture = _header;
        _isRefused = false;
        return _isSent = _picture.TryMake(_part.Width, _part.Height, out jpeg);
    }

    public bool TryCompressTiles(
        out PictureHeader picture, out ReadOnlyMemory<TilePiece> pieces, out ReadOnlyMemory<byte> data)
    {
        picture = _header;
        var isMade = _tiles.TryMake(_picture.TryMakePart, out pieces, out var length);
        data = _picture.Bytes.AsMemory(0, length);
        return isMade;
    }

    public void Sealed(bool isSealed)
    {
        _tiles.Sealed(isSealed);
        (_isSent, _isRefused) = (isSealed, !isSealed);
    }

    public BackdropNeed Backdrop =>
        _isSent && _part != new PenRegion(0, 0, Width, Height) ? _backdrop.Need : BackdropNeed.None;

    public bool TryMakeBackdrop(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg) =>
        _backdrop.TryMake(_pixels, Stride, out picture, out jpeg);

    public void Clear()
    {
        _backdrop.Clear();
        _picture.Clear();
        _changes.Clear();
        _tiles.Clear();
        Array.Clear(_page);
        Array.Clear(_pixels);
    }

    public void Dispose() => Clear();

    /// <summary>
    /// All that holds a picture here. The last two are WPF's memory, so these are copies of them. WPF's encoder may keep more,
    /// which nobody can clear.
    /// </summary>
    internal IReadOnlyList<byte[]> Buffers =>
        [_page, _pixels, _picture.Bytes, _backdrop.Jpeg, _picture.Pixels.ToArray(), _backdrop.Pixels.ToArray()];

    /// <summary>
    /// The page lies over the agreed area, so the view shows a part of the page. Gives the marks for a picture of its size.
    /// </summary>
    private (ChangedTiles Changes, ViewTiles Tiles) Show(PenView? view)
    {
        _shown = view;
        var (number, part) = _agreed.Shown(view);
        var area = _agreed.Area;
        var (left, width) = Along(part.Left - area.Left, part.Width, area.Width, Width);
        var (top, height) = Along(part.Top - area.Top, part.Height, area.Height, Height);
        _part = new PenRegion(left, top, width, height);
        _header = _agreed.Header(number, part, (ushort)width, (ushort)height);
        (_isSent, _isRefused) = (false, false);
        if (_part == new PenRegion(0, 0, Width, Height))
            _backdrop.Forget();
        return (new ChangedTiles(width, height), new ViewTiles(width, height));

        static (int From, int Size) Along(int from, int size, int of, int page)
        {
            var start = Math.Min((int)Math.Round((double)from * page / of), page - 1);
            var end = (int)Math.Round((double)(from + size) * page / of);
            return (start, Math.Max(1, end - start));
        }
    }

    private void WritePage()
    {
        _page.AsSpan().Fill(0xF0);
        // A fixed seed: the same page every time, so that two runs can be compared.
        var random = new Random(1);
        for (var y = 0; y < Height; y += SpeckPx)
        {
            if (y % LineEveryPx >= LineHeightPx)
                continue;
            for (var x = 0; x < Width; x += SpeckPx)
            {
                if (random.Next(OneSpeckIn) != 0)
                    continue;
                for (var row = y; row < y + SpeckPx; row++)
                    _page.AsSpan((row * Stride) + (x * BytesPerPixel), SpeckPx * BytesPerPixel).Fill(0x20);
            }
        }
    }
}

/// <summary>
/// The start options that bring mirroring into a development build: with made-up pictures, or with the real screen. Each
/// mirroring still asks on the PC.
/// </summary>
internal static class MirrorOption
{
    public const string Name = "--mirror-test";
    public const string ScreenName = "--mirror-screen";

    /// <param name="arguments">As Windows gives them: the program's own name first.</param>
    public static bool IsAsked(IReadOnlyList<string> arguments) => arguments.Skip(1).Contains(Name);

    /// <summary>Whether to capture the screen. With both options the pictures are made up.</summary>
    public static bool IsScreenAsked(IReadOnlyList<string> arguments) =>
        arguments.Skip(1).Contains(ScreenName) && !IsAsked(arguments);
}
#endif
