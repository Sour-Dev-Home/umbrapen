#if DEBUG
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

internal sealed partial class PenInput
{
    /// <summary>What finds lost strokes, or null. Set before the first message.</summary>
    public StrokeWatch? Watch
    {
        get => _follower.Watch;
        set => _follower.Watch = value;
    }

    // A pen that throws is one that Windows wouldn't create or move.
    partial void NoteFailure(Message.PenFrame frame, long nowUs) =>
        Watch?.Miss(frame, StrokeLoss.WindowsRefused, nowUs);
}
#endif
