#if DEBUG
using System.Globalization;
using System.Text;

namespace Umbrapen.Core.Delay;

/// <summary>A stage of a picture's way on the PC.</summary>
public enum MirrorStage
{
    /// <summary>From the screen's last change to the start of <see cref="Make"/>.</summary>
    Waited,
    Make,
    Compress,
    Seal,
    Send,

    /// <summary>From handing a picture over to the iPad's answer.</summary>
    Answered,

    /// <summary>The same for a packet with only what changed.</summary>
    TilesAnswered,

    /// <summary>The same for a keep-alive of one byte that nothing else was on its way with.</summary>
    KeepAliveAnswered,
}

/// <summary>
/// How long mirroring's stages took and what the pictures were like, in development builds: durations, counts and
/// shares, in memory and in a file only when the user saves one. Everything is rounded up to a step before it is
/// counted, so that <see cref="Histogram"/>, which remembers the longest one, holds nothing more exact. Any thread may
/// use it.
/// </summary>
public sealed class MirrorTimings
{
    /// <summary>
    /// Sizes and shares are shown from this many pictures on: the figures of a single one would say how large a single
    /// change was.
    /// </summary>
    public const int FewestPictures = 20;

    private const int StepUs = 100;
    private const int HighestUs = 100_000;
    private const int LongStepUs = 10_000;

    // After longer than this without a picture the screen stood still, which says nothing about how fast they can go.
    private const int StillAfterUs = 1_000_000;

    // A longer gap isn't movement: a cursor blinks about twice a second. As between two pen samples (DelayStats).
    private const long MovingGapUs = 100_000;

    private const int BytesPerKb = 1_000;
    private const int MostKb = 1_000; // PictureCodec.MaxBytes, rounded up.
    private const int Whole = 1_000; // Shares are counted in tenths of a percent.

    private static readonly int[] Edges = Steps(0, HighestUs, StepUs);
    private static readonly int[] GapEdges = [.. Edges, .. Steps(HighestUs + LongStepUs, StillAfterUs, LongStepUs)];
    private static readonly int[] KbEdges = Steps(0, MostKb, 1);
    internal static readonly int[] ShareEdges = Steps(0, Whole, 1);

    private readonly Lock _turn = new();
    private readonly Histogram[] _stages = [.. Enum.GetValues<MirrorStage>().Select(_ => new Histogram(Edges))];
    private readonly Histogram _gaps = new(GapEdges);
    private readonly Histogram _kb = new(KbEdges);
    private readonly Histogram _reported = new(ShareEdges);
    private readonly TileFigures _tiles = new();
    private readonly SentFigures _sent = new();

    // Pictures that stand for one frame of the screen, for two, and for more.
    private readonly long[] _frames = new long[3];
    private readonly long[] _skips = new long[Enum.GetValues<MirrorSkip>().Length];

    // Why there is no picture yet since the last one or the last reason.
    private MirrorSkip? _skip;
    private long? _pictureUs;
    private long _movingUs;
    private long _movingGaps;
    private long _fullReads;
    private long _finds;

    /// <summary>A picture was sent whose making began at this time.</summary>
    public void AddPicture(long fromUs)
    {
        lock (_turn)
        {
            if (_pictureUs is { } lastUs && fromUs - lastUs is >= 0 and <= StillAfterUs and var gapUs)
            {
                _gaps.Add(InSteps(gapUs));
                if (gapUs <= MovingGapUs)
                    (_movingUs, _movingGaps) = (_movingUs + gapUs, _movingGaps + 1);
            }

            _pictureUs = fromUs;
        }
    }

    public void Add(MirrorStage stage, long us)
    {
        lock (_turn)
            _stages[(int)stage].Add(InSteps(us));
    }

    /// <summary>How many times are written down for a stage. For the tests: <see cref="Text"/> leaves some out.</summary>
    public long CountOf(MirrorStage stage)
    {
        lock (_turn)
            return _stages[(int)stage].Part().Count;
    }

    /// <summary>A picture was made.</summary>
    /// <param name="facts">What its source knows about it.</param>
    /// <param name="fromUs">When its making began, on the agent's clock.</param>
    /// <param name="bytes">Its size when compressed, with its header.</param>
    public void Describe(in PictureFacts facts, long fromUs, int bytes)
    {
        lock (_turn)
        {
            _skip = null;
            if (facts.PresentedUs is { } presentedUs)
                _stages[(int)MirrorStage.Waited].Add(InSteps(fromUs - presentedUs));
            if (facts.Frames is { } frames)
                _frames[Math.Clamp(frames, 1, _frames.Length) - 1]++;
            _kb.Add((bytes + BytesPerKb - 1) / BytesPerKb);
            if (facts.Reported01 is { } share)
                _reported.Add(InShareSteps(share));
            if (facts.Tiles is { } tiles)
                _tiles.Add(tiles);
        }
    }

    /// <summary>A picture went to a client that takes tiles, whole or in pieces.</summary>
    public void AddSent(in SentPicture picture)
    {
        lock (_turn)
            _sent.Add(picture);
    }

    /// <summary>All of the screen was read again, to find what Windows hadn't named as changed (ADR 0023).</summary>
    public void AddFullRead(bool hasFound)
    {
        lock (_turn)
        {
            _fullReads++;
            if (hasFound)
                _finds++;
        }
    }

    /// <summary>
    /// A turn made no picture. Counts only when the turn before gave another reason or made one: turns follow each other
    /// as fast as the thread runs, so their number would say nothing.
    /// </summary>
    public void Skip(MirrorSkip why)
    {
        lock (_turn)
        {
            if (_skip != why)
                _skips[(int)why]++;
            _skip = why;
        }
    }

    /// <summary>Forgets everything that was measured.</summary>
    public void Reset()
    {
        lock (_turn)
        {
            foreach (var histogram in (ReadOnlySpan<Histogram>)[.. _stages, _gaps, _kb, _reported])
                histogram.Clear();
            _tiles.Clear();
            _sent.Clear();
            Array.Clear(_frames);
            Array.Clear(_skips);
            (_skip, _pictureUs, _movingUs, _movingGaps, _fullReads, _finds) = (null, null, 0, 0, 0, 0);
        }
    }

    /// <summary>One line for each thing that was measured, or nothing.</summary>
    public string Text()
    {
        var text = new StringBuilder();
        lock (_turn)
        {
            for (var i = 0; i < _stages.Length; i++)
            {
                // Not from the first answer on: the time hints at how much one change held. This makes that harder to
                // see, not impossible, and the other lines still show their counts from the first picture on.
                if ((MirrorStage)i is not (MirrorStage.Answered or MirrorStage.TilesAnswered)
                    || _stages[i].Part().Count >= FewestPictures)
                {
                    AddTimes(text, NameOf((MirrorStage)i), _stages[i], "");
                }
            }

            AddTimes(text, "Between pictures", _gaps, " (pauses over 1 s left out)");
            if (_movingUs > 0)
            {
                text.Append(
                    CultureInfo.InvariantCulture,
                    $"\nPictures a second while moving: {_movingGaps * 1_000_000.0 / _movingUs:F1}"
                    + $" (gaps over 100 ms left out)");
            }

            AddFrames(text);
            AddSkips(text);
            var size = _kb.Part();
            if (size.Count >= FewestPictures)
            {
                text.Append(
                    CultureInfo.InvariantCulture,
                    $"\nSize of a picture: p50 {size.P50Us}, p95 {size.P95Us} KB, {size.Count}");
            }

            var reported = _reported.Part();
            if (reported.Count >= FewestPictures)
            {
                text.Append(
                    CultureInfo.InvariantCulture,
                    $"\nReported by Windows as changed: p50 {reported.P50Us / 10.0:F1}, p95 {reported.P95Us / 10.0:F1} %"
                    + $" of the monitor, {reported.Count}");
            }

            _tiles.Write(text);
            _sent.Write(text);
            if (_fullReads >= FewestPictures)
            {
                // Rounded as the shares of tiles are, but up: a single find says that the lists can't be trusted.
                text.Append(
                    CultureInfo.InvariantCulture,
                    $"\nFull reads that found what Windows had not named: {Math.Ceiling(_finds * 100.0 / _fullReads):F0} %"
                    // An exact number would tell how often something happened on the screen.
                    + $" (rounded up), about {Math.Round(_fullReads / 10.0, MidpointRounding.AwayFromZero) * 10:F0}");
            }
        }

        return text.Length == 0 ? "" : "Mirroring:" + text;
    }

    /// <summary>In tenths of a percent, rounded up. A double can lie a hair above a whole step.</summary>
    internal static long InShareSteps(double share01) => (long)Math.Ceiling(Math.Round(share01 * Whole, 6));

    private static int[] Steps(int from, int to, int step) =>
        [.. Enumerable.Range(0, ((to - from) / step) + 1).Select(i => from + (i * step))];

    private static string NameOf(MirrorStage stage) => stage switch
    {
        MirrorStage.Waited => "Waited since the last change",
        MirrorStage.TilesAnswered => "Tiles answered",
        MirrorStage.KeepAliveAnswered => "Keep-alive answered",
        _ => stage.ToString(),
    };

    /// <summary>Away from zero, so that one below zero, from clocks that disagree, stays below.</summary>
    private static long InSteps(long us) => (us + (Math.Sign(us) * (StepUs - 1))) / StepUs * StepUs;

    private static void AddTimes(StringBuilder text, string name, Histogram times, string note)
    {
        var part = times.Part();
        if (part.Count == 0)
            return;
        text.Append(
            CultureInfo.InvariantCulture,
            $"\n{name}: p50 {part.P50Us / 1000.0:F1}, p95 {part.P95Us / 1000.0:F1} ms, {part.Count}{note}");
        if (part.Negative > 0)
            text.Append(CultureInfo.InvariantCulture, $", {part.Negative} of them below zero");
    }

    private void AddFrames(StringBuilder text)
    {
        var count = _frames.Sum();
        if (count == 0)
            return;
        double Percent(int i) => _frames[i] * 100.0 / count;
        text.Append(
            CultureInfo.InvariantCulture,
            $"\nScreen frames in one picture: one {Percent(0):F0} %, two {Percent(1):F0} %,"
            + $" more {Percent(2):F0} %, {count}");
    }

    private void AddSkips(StringBuilder text)
    {
        if (_skips.Sum() == 0)
            return;
        text.Append(
            CultureInfo.InvariantCulture,
            $"\nNo picture because: not due yet {_skips[(int)MirrorSkip.NotDue]},"
            + $" no room {_skips[(int)MirrorSkip.NoRoom]}, nothing new {_skips[(int)MirrorSkip.NothingNew]}"
            + $" (a run of the same reason counts once)");
    }
}
#endif
