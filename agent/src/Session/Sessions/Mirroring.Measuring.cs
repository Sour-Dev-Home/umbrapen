#if DEBUG
using Umbrapen.Core.Delay;

namespace Umbrapen.Session.Sessions;

/// <summary>The figures of one mirroring, in development builds only.</summary>
internal sealed partial class Mirroring
{
    /// <summary>Where the times go, or null. Set before its offer goes out.</summary>
    public MirrorTimings? Timings { get; set; }

    /// <summary>The same, and says why not. Null also when it is paused, ended or not bound.</summary>
    public bool MayMakePicture(long nowUs, out MirrorSkip? why)
    {
        var turn = TurnAt(nowUs);
        why = turn switch
        {
            Turn.NotDue => MirrorSkip.NotDue,
            Turn.NoRoom => MirrorSkip.NoRoom,
            _ => null,
        };
        return turn == Turn.Yes;
    }

    partial void MeasurePicture(long fromUs) => Timings?.AddPicture(fromUs);

    partial void MeasureAnswer(Content to, long tookUs)
    {
        MirrorStage? stage = to switch
        {
            Content.Picture => MirrorStage.Answered,
            Content.Tiles => MirrorStage.TilesAnswered,
            Content.LoneKeepAlive => MirrorStage.KeepAliveAnswered,
            _ => null,
        };
        if (stage is { } known)
            Timings?.Add(known, tookUs);
    }
}
#endif
