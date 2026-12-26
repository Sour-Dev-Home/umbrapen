namespace Umbrapen.Platform;

/// <summary>What Windows said about the PC's networks at one look: all that <see cref="HomeNetwork"/> decides from.</summary>
/// <param name="Adapters">Every IPv4 address of the adapters that aren't surely down.</param>
/// <param name="DownAdapters">
/// The <see cref="NetworkAdapter.Index"/> of those that surely are, and yet have a route in the list: nothing arrives
/// through them.
/// </param>
/// <param name="Routes">All IPv4 routes.</param>
public sealed record NetworkFacts(
    IReadOnlyList<NetworkAdapter> Adapters, IReadOnlySet<int> DownAdapters, IReadOnlyList<NetworkRoute> Routes);
