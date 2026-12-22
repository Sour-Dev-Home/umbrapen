using Umbrapen.Session.Pairing;

namespace Umbrapen.App;

/// <summary>
/// Hands the server's question to the window's own thread. The server holds its lock while it calls, so nothing here
/// waits.
/// </summary>
/// <param name="post">Runs an action on the window's thread later, in the order they were posted.</param>
internal sealed class PostedPrompt(Action<Action> post) : IPairingPrompt
{
    /// <summary>Who shows the question. Set before the server gets its first packet.</summary>
    public WindowModel? Window { get; set; }

    public void Ask(PairingRequest request) => post(() => Window?.Ask(request));

    public void Close(PairingRequest request) => post(() => Window?.Close(request));
}
