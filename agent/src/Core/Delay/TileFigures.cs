#if DEBUG
using System.Globalization;
using System.Text;
using Umbrapen.Core.Pictures;

namespace Umbrapen.Core.Delay;

/// <summary>
/// What sending only changed tiles would have to carry (docs/adr/0023-pictures-in-tiles.md, step 0). Not thread-safe:
/// <see cref="MirrorTimings"/> has the lock.
/// </summary>
internal sealed class TileFigures
{
    // Over this a whole picture would go (ADR 0023, "When a whole picture goes").
    private const double MostTiles01 = 0.6;

    // More than half of the 900 tiles of 1920 by 1920 pixels can't lie apart.
    private const int MostPieces = 450;

    private readonly Histogram _changed = new(MirrorTimings.ShareEdges);
    private readonly Histogram _changedOfDouble = new(MirrorTimings.ShareEdges);
    private readonly Histogram _pieces = new([.. Enumerable.Range(0, MostPieces + 1)]);
    private readonly Histogram _covered = new(MirrorTimings.ShareEdges);
    private long _nearlyWhole;

    public void Add(in PictureTiles tiles)
    {
        _changed.Add(MirrorTimings.InShareSteps(tiles.Changed01));
        _changedOfDouble.Add(MirrorTimings.InShareSteps(tiles.ChangedOfDouble01));
        _pieces.Add(tiles.Pieces);
        _covered.Add(MirrorTimings.InShareSteps(tiles.Covered01));
        if (tiles.Changed01 > MostTiles01)
            _nearlyWhole++;
    }

    public void Clear()
    {
        foreach (var histogram in (ReadOnlySpan<Histogram>)[_changed, _changedOfDouble, _pieces, _covered])
            histogram.Clear();
        _nearlyWhole = 0;
    }

    /// <summary>Nothing below <see cref="MirrorTimings.FewestPictures"/>.</summary>
    public void Write(StringBuilder text)
    {
        var pieces = _pieces.Part();
        if (pieces.Count < MirrorTimings.FewestPictures)
            return;
        text.Append(
            CultureInfo.InvariantCulture,
            $"\nTiles of 64 pixels that changed: {Shares(_changed)}, {pieces.Count}"
            + $"\nTiles of 128 pixels that changed: {Shares(_changedOfDouble)}, {pieces.Count}"
            + $"\nPieces of joined 64-pixel tiles: p50 {pieces.P50Us}, p95 {pieces.P95Us},"
            + $" covering {Shares(_covered)} of the picture, {pieces.Count}"
            // Rounded, because an exact count would tell it for a single picture to who looks twice.
            + $"\nPictures with over 60 % of the 64-pixel tiles changed: {_nearlyWhole * 100.0 / pieces.Count:F0} %,"
            + $" {pieces.Count}");
    }

    private static string Shares(Histogram shares)
    {
        var part = shares.Part();
        return string.Create(
            CultureInfo.InvariantCulture, $"p50 {part.P50Us / 10.0:F1}, p95 {part.P95Us / 10.0:F1} %");
    }
}
#endif
