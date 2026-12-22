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
    /// the size of the surface.
    /// </summary>
    /// <param name="message">The message.</param>
    /// <param name="nowUs">When the server took it.</param>
    /// <param name="ageUs">For a <c>PenFrame</c>, how long ago it was sent, by the estimate of the client's clock.</param>
    void Handle(Message message, long nowUs, long? ageUs = null);

    /// <summary>A <c>PenFrame</c> that was too old for the pen. Only for counting.</summary>
    void Skip(Message.PenFrame frame);

    /// <summary>
    /// The session is over: lifts the pen first, then forgets everything about it. It is called once, so an
    /// implementation that can't lift the pen keeps trying by itself.
    /// </summary>
    void End();
}
