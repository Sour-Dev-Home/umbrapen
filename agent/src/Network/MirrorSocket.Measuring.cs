#if DEBUG
using Umbrapen.Core.Delay;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Network;

/// <summary>Where the time of each picture goes, in development builds only.</summary>
internal sealed partial class MirrorSocket
{
    private readonly MirrorTimings? _timings = mirroring.Timings;

    partial void MeasureTurn(IPictureSource source, long turnUs, bool isTurn, bool hasNothingNew)
    {
        MirrorSkip? why = null;
        if (hasNothingNew && source.KnowsView)
            why = MirrorSkip.NothingNew;
        else if (!isTurn)
            _ = mirroring.MayMakePicture(turnUs, out why);
        if (why is { } known)
            _timings?.Skip(known);
    }

    partial void MeasureNothingNew(IPictureSource source)
    {
        if (source.KnowsView)
            _timings?.Skip(MirrorSkip.NothingNew);
    }

    partial void MeasureMade(IPictureSource source, long fromUs, long drawnUs)
    {
        _timings?.Add(MirrorStage.Make, drawnUs - fromUs);
        _timings?.Add(MirrorStage.Compress, listener.Clock.NowMicros - drawnUs);
        _timings?.Describe(source.Facts, fromUs, _writer.Last.Bytes);
    }

    partial void MeasureGone(long fromUs, long sealedUs)
    {
        _timings?.Add(MirrorStage.Seal, sealedUs - fromUs);
        _timings?.Add(MirrorStage.Send, listener.Clock.NowMicros - sealedUs);
    }

    partial void MeasureSent() => _timings?.AddSent(_writer.Last);

    partial void MeasureFullRead(bool? hasFound)
    {
        if (hasFound is { } found)
            _timings?.AddFullRead(found);
    }
}
#endif
