using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>A listener that runs.</summary>
/// <param name="Page">Where a browser finds the page.</param>
/// <param name="Close">
/// Closes the port, then ends the pen session with this reason, then closes every connection. None is told to nobody.
/// </param>
/// <param name="IsBroken">Whether it can't take connections now, although it is open. It never waits.</param>
/// <param name="Refused">Whom it has refused since it opened. It never waits.</param>
internal sealed record OpenPort(
    Uri Page, Action<ByeReason> Close, Func<bool> IsBroken, Func<RefusedSenders> Refused);
