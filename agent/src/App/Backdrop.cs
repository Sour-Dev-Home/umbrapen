#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>
/// A small picture of the whole agreed area, which the iPad keeps behind the sharp one of the view: what a moving view
/// uncovers is then blurry for a moment and not empty (ADR 0016, step 5). Used by the thread that makes the pictures,
/// but for <see cref="Clear"/>.
/// </summary>
/// <param name="agreed">What the user agreed to show.</param>
/// <param name="width">Of the pixels that it is made from, which show all of the agreed area.</param>
/// <param name="height">The same.</param>
internal sealed class Backdrop(MirrorScope agreed, int width, int height)
{
    public const int MaxSidePixels = 960;
    private const int Quality = 60;

    private readonly PictureShrinker _shrinker = new(width, height, MaxSidePixels);
    private readonly PictureJpeg _picture = new(
        Math.Min(width, MaxSidePixels), Math.Min(height, MaxSidePixels), Quality);

    // Where the pixels changed since the last one was made, once that one showed all of them.
    private readonly ChangedTiles _changes = new(width, height);
    private bool _isWhole;

    private bool _isStale;
    private bool _isSent;

    public BackdropNeed Need => !_isSent ? BackdropNeed.Missing : _isStale ? BackdropNeed.Stale : BackdropNeed.None;

    /// <summary>What the next one holds, and its JPEG.</summary>
    internal ReadOnlySpan<byte> Pixels => _picture.Pixels;

    internal byte[] Jpeg => _picture.Bytes;

    /// <summary>Whether no place of a change is left.</summary>
    internal bool HasNoMarks => _changes.IsClear && _shrinker.IsClear;

    /// <summary>The agreed area may have changed anywhere.</summary>
    public void Changed() => (_isStale, _isWhole) = (true, false);

    /// <summary>The agreed area changed in these tiles, at its full size.</summary>
    public void Changed(ChangedTiles where)
    {
        _isStale = true;
        _changes.Add(where);
    }

    /// <summary>The iPad may have something else behind the view: a picture of the whole area that went as the view.</summary>
    public void Forget() => _isSent = false;

    /// <summary>False when nothing of it changed since the last one that the iPad has.</summary>
    public bool TryMake(ReadOnlySpan<byte> pixels, int stride, out PictureHeader picture, out ReadOnlyMemory<byte> jpeg)
    {
        _isStale = false;
        picture = agreed.Header(0, agreed.Area, (ushort)_shrinker.Width, (ushort)_shrinker.Height);
        jpeg = default;
        if (!Shrink(pixels, stride) && _isSent)
            return false;
        return _isSent = _picture.TryMake(_shrinker.Width, _shrinker.Height, out jpeg);
    }

    private bool Shrink(ReadOnlySpan<byte> pixels, int stride)
    {
        if (!_isWhole)
        {
            _changes.Clear();
            _isWhole = true;
            return _shrinker.Write(pixels, stride, _picture.Pixels, _picture.Stride);
        }

        var isNew = false;
        while (_changes.TryTake(out var piece))
            isNew |= _shrinker.WritePart(pixels, stride, _picture.Pixels, _picture.Stride, piece);
        // No figures are kept of a backdrop, and marks tell where something changed.
        _ = _shrinker.TakeTiles();
        return isNew;
    }

    /// <summary>As <see cref="IPictureSource.Clear"/>.</summary>
    public void Clear()
    {
        _changes.Clear();
        _shrinker.Clear();
        _picture.Clear();
    }
}
#endif
