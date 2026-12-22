using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// The pen behind the session server. A timer of its own calls <see cref="Tick"/>, so that the pen is raised even when
/// the server is stuck, unless it is stuck in the sink. Its lock is taken inside the server's, never the other way
/// round.
/// </summary>
internal sealed class PenInput(IPenSink sink, PenRegion region, IClock clock) : IPenInput
{
    private readonly Lock _turn = new();
    private readonly StrokeFollower _follower = new(sink, region);

    public void Handle(Message message, long nowUs)
    {
        lock (_turn)
        {
            switch (message)
            {
                case Message.Hello hello:
                    _follower.SetSurface(hello.Seq, hello.SurfaceWidthPt, hello.SurfaceHeightPt);
                    break;
                case Message.PenFrame frame:
                    _follower.Apply(frame, nowUs);
                    break;
                default:
                    // Every sample is injected at once, so an EstimateUpdate has nothing left to change. A
                    // ButtonEvent has no action in v1.
                    break;
            }
        }
    }

    /// <summary>Raises a pen whose frames stopped coming. Called at least every 10 ms.</summary>
    public void Tick()
    {
        lock (_turn)
            _follower.Tick(clock.NowMicros);
    }

    public void End()
    {
        lock (_turn)
            _follower.End();
    }
}
