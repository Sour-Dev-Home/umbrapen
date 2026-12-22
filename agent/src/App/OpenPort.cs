namespace Umbrapen.App;

/// <summary>A listener that runs.</summary>
/// <param name="Page">Where a browser finds the page.</param>
/// <param name="Listener">Disposing it closes the port and every connection.</param>
internal sealed record OpenPort(Uri Page, IDisposable Listener);
