namespace Umbrapen.App;

/// <summary>A listener that runs.</summary>
/// <param name="Page">Where a browser finds the page.</param>
/// <param name="Listener">Disposing it closes the port and every connection.</param>
/// <param name="IsBroken">Whether it can't take connections now, although it is open. It never waits.</param>
/// <param name="Refused">Whom it has refused since it opened. It never waits.</param>
internal sealed record OpenPort(Uri Page, IDisposable Listener, Func<bool> IsBroken, Func<RefusedSenders> Refused);
