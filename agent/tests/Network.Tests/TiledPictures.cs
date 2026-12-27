#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>
/// Pictures of a small made-up screen, whole or in tiles, as <c>ScreenPictures</c> makes them. Their "JPEGs" are the plain
/// pixels, so that a made-up iPad can be compared with the PC byte for byte.
/// </summary>
internal sealed class TiledPictures : INamedPictureSource
{
    // 5 by 4 tiles, the last column and row cut.
    public const int Width = 300;
    public const int Height = 200;
    public const int Stride = Width * 4;

    private readonly Lock _turn = new();
    private readonly byte[] _screen = new byte[Stride * Height];
    private readonly byte[] _picture = new byte[Stride * Height];
    private readonly byte[] _bytes = new byte[Stride * Height];
    private readonly ChangedTiles _changes = new(Width, Height);
    private ViewTiles _tiles = new(Width, Height);
    private volatile BackdropNeed _need;
    private volatile byte _view = 1;
    private byte _shown;
    private bool _isSent;
    private bool _isRefused;
    private int _inPieces;
    private int _refusals;
    private volatile bool _isDisposed;

    public static string WhatItShows => "A small made-up screen.";

    /// <summary>What was agreed to. Set when the source is asked for.</summary>
    public MirrorScope Agreed { get; set; }

    /// <summary>The view that the fingers chose last.</summary>
    public byte View
    {
        get => _view;
        set => _view = value;
    }

    /// <summary>After the pieces were made, before anything is sealed.</summary>
    public Action? WhenInPieces { get; set; }

    /// <summary>Whether this piece can't be made.</summary>
    public Func<bool>? Fails { get; set; }

    /// <summary>What a mistake makes of the header of its tiles.</summary>
    public Func<PictureHeader, PictureHeader>? Mistakes { get; set; }

    /// <summary>What it says about a backdrop once it has made a picture.</summary>
    public BackdropNeed Need
    {
        get => _need;
        set => _need = value;
    }

    public BackdropNeed Backdrop => _isSent ? Need : BackdropNeed.None;

    /// <summary>How often it made pieces.</summary>
    public int InPieces => Volatile.Read(ref _inPieces);

    /// <summary>How often it heard that something wasn't sealed.</summary>
    public int Refusals => Volatile.Read(ref _refusals);

    public bool IsDisposed => _isDisposed;

    public bool ShowsPresentView => _view == _shown;

    /// <summary>The whole screen as it is now.</summary>
    public byte[] Screen()
    {
        lock (_turn)
            return [.. _screen];
    }

    /// <summary>Gives a rectangle of the screen other pixels than it had, all of them.</summary>
    public void Change(PenRegion where, byte by)
    {
        Assert.NotEqual(0, by);
        lock (_turn)
        {
            for (var y = where.Top; y < where.Top + where.Height; y++)
            {
                foreach (ref var part in _screen.AsSpan((y * Stride) + (where.Left * 4), where.Width * 4))
                    part += by;
            }
        }
    }

    public bool Draw(long nowUs, out PictureLoss? loss)
    {
        loss = null;
        if (_view != _shown)
        {
            _shown = _view;
            _tiles = new ViewTiles(Width, Height);
            _isSent = false;
        }

        lock (_turn)
            _changes.CopyPart(_screen, Stride, new PenRegion(0, 0, Width, Height), _picture, Stride);
        var isNew = !_changes.IsClear;
        _tiles.Add(_changes);
        _changes.Clear();
        return isNew || !_isSent || _isRefused;
    }

    public bool TryCompress(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        (picture, jpeg) = (Header(_shown), _picture);
        (_isSent, _isRefused) = (true, false);
        return true;
    }

    public bool TryCompressTiles(
        out PictureHeader picture, out ReadOnlyMemory<TilePiece> pieces, out ReadOnlyMemory<byte> data)
    {
        picture = Header(_shown);
        picture = Mistakes?.Invoke(picture) ?? picture;
        var isMade = _tiles.TryMake(Make, out pieces, out var length);
        data = _bytes.AsMemory(0, length);
        if (!isMade)
            return false;
        Interlocked.Increment(ref _inPieces);
        WhenInPieces?.Invoke();
        return true;
    }

    public bool TryMakeBackdrop(out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        Need = BackdropNeed.None;
        (picture, jpeg) = (Header(0) with { Width = 30, Height = 20 }, new byte[] { 5, 6, 7 });
        return true;
    }

    public void Sealed(bool isSealed)
    {
        _tiles.Sealed(isSealed);
        if (isSealed)
            return;
        (_isSent, _isRefused) = (false, true);
        Interlocked.Increment(ref _refusals);
    }

    public void Clear() => _tiles.Clear();

    public void Dispose() => _isDisposed = true;

    public PictureHeader Header(byte view) => Agreed.Header(view, Agreed.Area, Width, Height);

    private bool Make(PenRegion place, int at, out int length)
    {
        length = 0;
        if (Fails?.Invoke() == true)
            return false;
        for (var y = 0; y < place.Height; y++)
        {
            _picture.AsSpan(((place.Top + y) * Stride) + (place.Left * 4), place.Width * 4).CopyTo(_bytes.AsSpan(at + length));
            length += place.Width * 4;
        }

        return true;
    }
}

/// <summary>An iPad that takes tiles: it paints what comes, and looks at how it was packed.</summary>
internal sealed class PaintingIPad
{
    private static readonly HashSet<int> _sizes =
        [8_000, 16_000, 32_000, 64_000, .. Enumerable.Range(2, 14).Select(i => i * 64_000), 1_000_000];

    private readonly TilePiece[] _pieces = new TilePiece[TilesCodec.MaxPieces];
    private PictureCanvas? _canvas;

    /// <summary>What it shows of the view.</summary>
    public byte[] Pixels { get; private set; } = [];

    /// <summary>What it shows it of.</summary>
    public PictureHeader Whole { get; private set; }

    public int Wholes { get; private set; }

    public int Tiles { get; private set; }

    public int Backdrops { get; private set; }

    /// <summary>Takes the content of one packet.</summary>
    public void Take(byte[] inside)
    {
        if (TilesCodec.IsTiles(inside))
        {
            TakeTiles(inside);
            return;
        }

        Assert.True(PictureCodec.TryDecode(inside, out var picture, out var jpeg, out _));
        if (picture is not { } header)
            return;
        AssertSize(inside, PictureCodec.CanvasHeaderBytes + jpeg.Length);
        if (header.View == 0)
        {
            Assert.Equal(0, header.Canvas);
            Backdrops++;
            return;
        }

        _canvas = PictureCanvas.BeginWith(header);
        Assert.NotNull(_canvas);
        (Whole, Pixels) = (header, jpeg.ToArray());
        Wholes++;
    }

    private void TakeTiles(byte[] inside)
    {
        Assert.True(TilesCodec.TryDecode(inside, _pieces, out var header, out var count, out var data, out _));
        var pieces = _pieces.AsSpan(0, count);
        Assert.NotEqual(0, count);
        Assert.NotNull(_canvas);
        Assert.True(_canvas.Takes(header, pieces));
        AssertSize(inside, TilesCodec.HeaderBytes + (count * TilesCodec.EntryBytes) + data.Length);
        foreach (var piece in pieces)
        {
            var place = _canvas.PlaceOf(piece);
            Assert.Equal(place.Width * place.Height * 4, piece.Length);
            for (var y = 0; y < place.Height; y++)
            {
                data[..(place.Width * 4)].CopyTo(
                    Pixels.AsSpan(((place.Top + y) * TiledPictures.Stride) + (place.Left * 4)));
                data = data[(place.Width * 4)..];
            }
        }

        Tiles++;
    }

    private static void AssertSize(byte[] inside, int content)
    {
        Assert.Contains(inside.Length + PictureChannel.OverheadBytes, _sizes);
        Assert.False(inside.AsSpan(content).ContainsAnyExcept((byte)0));
    }
}
#endif
