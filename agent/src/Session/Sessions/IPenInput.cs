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
    void Handle(Message message, long nowUs);

    /// <summary>
    /// The session is over: lifts the pen first, then forgets everything about it. It is called once, so an
    /// implementation that can't lift the pen keeps trying by itself.
    /// </summary>
    void End();
}
