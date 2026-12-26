using Umbrapen.Session.Sessions;

namespace Umbrapen.App;

/// <summary>A paired iPad that comes back while the code shows (docs/find-the-pc-again.md, way 1).</summary>
internal sealed partial class WindowModel
{
    // How many sessions there had been when the code came. The iPad of an older one didn't scan it.
    private long _sessionsBefore;

    /// <summary>Whether a paired iPad has connected since the code shows, and still is.</summary>
    public bool IsBack { get; private set => Set(ref field, value); }

    private void FollowBack(ServerStatus status) =>
        IsBack = Page == WindowPage.Code && IsConnected && status.Sessions != _sessionsBefore;
}
