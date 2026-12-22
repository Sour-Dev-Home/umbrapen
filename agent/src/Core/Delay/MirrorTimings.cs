#if DEBUG
using System.Globalization;
using System.Text;

namespace Umbrapen.Core.Delay;

/// <summary>A stage of a picture's way on the PC. <c>Answered</c> is from handing it over to the iPad's answer.</summary>
public enum MirrorStage
{
    Make,
    Compress,
    Seal,
    Send,
    Answered,
}

/// <summary>
/// How long mirroring's stages took, in development builds: durations and counts, in memory only. Any thread may use
/// it.
/// </summary>
public sealed class MirrorTimings
{
    private const int StepUs = 100;
    private const int HighestUs = 100_000;

    private static readonly int[] Edges = [.. Enumerable.Range(0, (HighestUs / StepUs) + 1).Select(i => i * StepUs)];

    // After longer than this without a picture the screen stood still, which says nothing about how fast they can go.
    private const long StillAfterUs = 1_000_000;

    private readonly Lock _turn = new();
    private readonly Histogram[] _stages = [.. Enum.GetValues<MirrorStage>().Select(_ => new Histogram(Edges))];
    private long? _pictureUs;
    private long _movingUs;
    private long _gaps;

    /// <summary>A picture was sent whose making began at this time.</summary>
    public void AddPicture(long fromUs)
    {
        lock (_turn)
        {
            if (_pictureUs is { } lastUs && fromUs - lastUs <= StillAfterUs)
                (_movingUs, _gaps) = (_movingUs + fromUs - lastUs, _gaps + 1);
            _pictureUs = fromUs;
        }
    }

    public void Add(MirrorStage stage, long us)
    {
        lock (_turn)
            _stages[(int)stage].Add(us);
    }

    /// <summary>One line for each stage that was measured, or nothing.</summary>
    public string Text()
    {
        var text = new StringBuilder();
        lock (_turn)
        {
            for (var i = 0; i < _stages.Length; i++)
            {
                var part = _stages[i].Part();
                if (part.Count == 0)
                    continue;
                text.Append(
                    CultureInfo.InvariantCulture,
                    $"\n{(MirrorStage)i}: p50 {part.P50Us / 1000.0:F1}, p95 {part.P95Us / 1000.0:F1} ms, {part.Count}");
            }

            if (_movingUs > 0)
            {
                text.Append(
                    CultureInfo.InvariantCulture, $"\nPictures a second: {_gaps * 1_000_000.0 / _movingUs:F1}");
            }
        }

        return text.Length == 0 ? "" : "Mirroring, made-up pictures:" + text;
    }
}
#endif
