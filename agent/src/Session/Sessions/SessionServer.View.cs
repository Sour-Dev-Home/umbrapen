using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>The view that fingers on the iPad move (spec-v0 §5, "The view").</summary>
internal sealed partial class SessionServer
{
    // The page sends 30 a second at most. More only cost work, and a refused wish isn't answered.
    private const int MaxWishesPerSecond = 40;
    private const int WishBurst = 10;

    // Longer than a message is usually on its way: until then, frames of the view before are no sign of a loss.
    private const long TellAgainAfterUs = 100_000;

    // Outlives the session, so reconnecting gains nothing.
    private TokenBucket _wishes = new(WishBurst, MaxWishesPerSecond, clock.NowMicros);

    /// <summary>
    /// Moves the view and answers in any case, also when a stroke or the edge kept it where it is: the page shows a
    /// view of its own until it hears.
    /// </summary>
    private void Move(Active active, Message.WantedView wanted, long nowUs)
    {
        var isOld = active.LastWish is { } last && !SequenceNumber.IsNewer(wanted.Seq, last);
        if (isOld || !active.Link.IsFresh(wanted.TimeUs, nowUs) || !_wishes.Has(nowUs))
            return;
        _wishes.Take();
        pen.Handle(wanted, nowUs);
        active.LastWish = wanted.Seq;
        TellView(active);
    }

    /// <summary>
    /// Tells the view when it is another one than the page knows: the pen failed while it changed, so the answer never
    /// went out.
    /// </summary>
    private void TellChangedView(Active active)
    {
        if (!ReferenceEquals(pen.View, active.ToldView))
            TellView(active);
    }

    /// <summary>
    /// Tells the view again when the page draws on another one. A full queue drops a message without a word, and every
    /// frame of that page would be dropped from then on.
    /// </summary>
    private void TellViewAgain(Active active, Message.PenFrame frame)
    {
        if (frame.View != pen.View?.Number && clock.NowMicros - active.ToldUs >= TellAgainAfterUs)
            TellView(active);
    }

    private void TellView(Active active)
    {
        if (pen.View is not { } view)
            return;
        (active.ToldView, active.ToldUs) = (view, clock.NowMicros);
        if (active.Link.Send(seq => view.ToMessage(seq, active.LastWish ?? 0)) is { } shown)
            active.Peer.Send(shown);
    }
}
