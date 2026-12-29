using System.Net;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>A listener that runs.</summary>
/// <param name="At">Its address and number, for the code.</param>
/// <param name="Close">
/// Closes the port, then ends the pen session with this reason, then closes every connection. None is told to nobody.
/// </param>
/// <param name="IsBroken">Whether it can't take connections now, although it is open. It never waits.</param>
/// <param name="Refused">Whom it has refused since it opened. It never waits.</param>
internal sealed record OpenPort(
    IPEndPoint At, Action<ByeReason> Close, Func<bool> IsBroken, Func<RefusedSenders> Refused);
