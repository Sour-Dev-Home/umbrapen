#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>Tells <see cref="StrokeWatch"/> of the frames that never get to the pen. In development builds only.</summary>
internal sealed partial class SessionServer
{
    /// <summary>What finds lost strokes, or null: the pen's own. Set before the first packet.</summary>
    public StrokeWatch? Watch { get; set; }

    partial void NoteHeld(Message? message, bool penWaits, long nowUs)
    {
        if (message is Message.PenFrame frame)
            Watch?.Miss(frame, penWaits ? StrokeLoss.PenWaits : StrokeLoss.MirroringWaits, nowUs);
    }

    partial void NoteNotFresh(Active active, Message.PenFrame frame, long ageUs, long nowUs)
    {
        var why = !active.Link.KnowsClock(nowUs) ? StrokeLoss.ClockUnknown
            : ageUs < 0 ? StrokeLoss.ClockWrong
            : StrokeLoss.TooOld;
        Watch?.Miss(frame, why, nowUs);
    }
}
#endif
