#if DEBUG
using System.Globalization;
using System.Text;

namespace Umbrapen.Core.Delay;

/// <summary>One picture as it went to a client that takes tiles. For the figures.</summary>
/// <param name="Bytes">Of the content, without its padding.</param>
/// <param name="PaddedBytes">With it.</param>
/// <param name="Pieces">0 for a whole picture.</param>
/// <param name="Covered01">The share of the picture's tiles that the pieces cover.</param>
public readonly record struct SentPicture(int Bytes, int PaddedBytes, int Pieces, double Covered01);

/// <summary>
/// What went to a client that takes tiles (ADR 0023, step 3): how often a whole picture and how often pieces, and how large.
/// Amounts only, never when. Not thread-safe: <see cref="MirrorTimings"/> has the lock.
/// </summary>
internal sealed class SentFigures
{
    private const int BytesPerKb = 1_000;
    private const int MostKb = 1_000; // PictureCodec.MaxBytes, rounded up.
    private const int MostPieces = 32; // TilesCodec.MaxPieces.

    private readonly Sizes _wholes = new();
    private readonly Sizes _inPieces = new();
    private readonly Histogram _pieces = new([.. Enumerable.Range(0, MostPieces + 1)]);
    private readonly Histogram _covered = new(MirrorTimings.ShareEdges);

    public void Add(in SentPicture picture)
    {
        (picture.Pieces == 0 ? _wholes : _inPieces).Add(picture);
        if (picture.Pieces == 0)
            return;
        _pieces.Add(picture.Pieces);
        _covered.Add(MirrorTimings.InShareSteps(picture.Covered01));
    }

    public void Clear()
    {
        _wholes.Clear();
        _inPieces.Clear();
        _pieces.Clear();
        _covered.Clear();
    }

    /// <summary>Nothing below <see cref="MirrorTimings.FewestPictures"/>.</summary>
    public void Write(StringBuilder text)
    {
        var (wholes, inPieces) = (_wholes.Count, _inPieces.Count);
        var count = wholes + inPieces;
        if (count < MirrorTimings.FewestPictures)
            return;
        text.Append(
            CultureInfo.InvariantCulture,
            // Rounded, because an exact count would tell it for a single picture to who looks twice.
            $"\nSent whole: {wholes * 100.0 / count:F0} %, only what changed: {inPieces * 100.0 / count:F0} %,"
            + $" about {Math.Round(count / 10.0, MidpointRounding.AwayFromZero) * 10:F0}");
        _wholes.Write(text, "Size of a whole picture");
        _inPieces.Write(text, "Size of only what changed");
        var pieces = _pieces.Part();
        if (pieces.Count < MirrorTimings.FewestPictures)
            return;
        var covered = _covered.Part();
        text.Append(
            CultureInfo.InvariantCulture,
            $"\nPieces in one packet: p50 {pieces.P50Us}, p95 {pieces.P95Us}, covering p50 {covered.P50Us / 10.0:F1},"
            + $" p95 {covered.P95Us / 10.0:F1} % of the picture");
    }

    /// <summary>In thousands of bytes, rounded up.</summary>
    private sealed class Sizes
    {
        private static readonly int[] Edges = [.. Enumerable.Range(0, MostKb + 1)];

        private readonly Histogram _bytes = new(Edges);
        private readonly Histogram _padded = new(Edges);

        public long Count => _bytes.Part().Count;

        public void Add(in SentPicture picture)
        {
            _bytes.Add(InKb(picture.Bytes));
            _padded.Add(InKb(picture.PaddedBytes));
        }

        public void Clear()
        {
            _bytes.Clear();
            _padded.Clear();
        }

        public void Write(StringBuilder text, string name)
        {
            var (bytes, padded) = (_bytes.Part(), _padded.Part());
            if (bytes.Count < MirrorTimings.FewestPictures)
                return;
            text.Append(
                CultureInfo.InvariantCulture,
                $"\n{name}: p50 {bytes.P50Us}, p95 {bytes.P95Us} KB, filled up to p50 {padded.P50Us}, p95 {padded.P95Us} KB");
        }

        private static int InKb(int bytes) => (bytes + BytesPerKb - 1) / BytesPerKb;
    }
}
#endif
