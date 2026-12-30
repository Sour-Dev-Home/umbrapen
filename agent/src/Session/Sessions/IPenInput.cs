using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Session.Sessions;

/// <summary>
/// Turns the active session's pen messages into pen movement. The server calls it one call at a time, holding its
/// lock, so it must not wait for another thread that uses the server.
/// </summary>
internal interface IPenInput
{
    /// <summary>
    /// A <c>PenFrame</c> or <c>ButtonEvent</c> that passed the age limit, or an <c>EstimateUpdate</c>, which carries
    /// no time: it can be old, so it may only change samples that haven't been injected yet. Or a <c>Hello</c>, with
    /// the size of the surface, or a <c>WantedView</c>.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="nowUs">When the server took it.</param>
    /// <param name="ageUs">For a <c>PenFrame</c>, how long ago it was sent, by the estimate of the client's clock.</param>
    /// <param name="arrival">For a <c>PenFrame</c>, how it came in. Only for the delay figures.</param>
    void Handle(Message message, long nowUs, long? ageUs = null, Arrival arrival = default);

    /// <summary>A <c>PenFrame</c> that was too old for the pen. Only for counting.</summary>
    void Skip(Message.PenFrame frame);

    /// <summary>What the iPad covers now, or null before its surface is known. It never waits for the pen's lock.</summary>
    PenView? View { get; }

    /// <summary>The monitor that the pen has now, as Windows counts for the pen. It never waits for the pen's lock.</summary>
    PenRegion Monitor { get; }

    /// <summary>
    /// When the pen last did anything in Windows, or null: a touch, a move, hovering, and being raised or taken away,
    /// because a click counts when the pen rises.
    /// </summary>
    long? LastInputUs { get; }

    /// <summary>How hard the Pencil presses now, or null when it doesn't touch. It never waits for the pen's lock.</summary>
    float? Pressing01 { get; }

    /// <summary>
    /// Whether a stroke counts as open, for finger taps only (spec-v0 §4.7). It waits for the pen's lock and lets go of
    /// it again.
    /// </summary>
    bool IsStrokeOpen { get; }

    /// <summary>
    /// The time given to <see cref="Handle"/> with the last frame in which the Pencil touched, was followed and was taken
    /// by Windows, or null. A touch too light to draw counts. It waits for the pen's lock and lets go of it again.
    /// </summary>
    long? LastContactUs { get; }

    /// <summary>
    /// Takes the pen away while the session goes on. The stroke that was under way doesn't continue. Like
    /// <see cref="End"/>, an implementation that can't lift the pen throws and keeps trying by itself.
    /// </summary>
    void Interrupt();

    /// <summary>
    /// The pen's monitor has other edges. Takes the pen away where it is, as <see cref="Interrupt"/> does, and only then
    /// moves on. When the pen can't be lifted it throws and has changed nothing: call it again. It opens no device.
    /// </summary>
    void Follow(PenRegion monitor);

    /// <summary>
    /// The session is over: lifts the pen first, then forgets everything about it. It is called once, so an
    /// implementation that can't lift the pen keeps trying by itself.
    /// </summary>
    void End();
}
