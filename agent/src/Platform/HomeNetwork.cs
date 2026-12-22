namespace Umbrapen.Platform;

/// <summary>Where the agent may listen (ADR 0012): on one adapter, of a network that Windows marks as private.</summary>
/// <param name="Adapter">The adapter, or nothing.</param>
/// <param name="IsOnlyPublic">Whether there is a network, but Windows doesn't mark it as private.</param>
public sealed record HomeNetwork(NetworkAdapter? Adapter, bool IsOnlyPublic)
{
    /// <summary>Chooses among the adapters that are up. The same ones give the same choice, whatever their order.</summary>
    public static HomeNetwork Choose(IEnumerable<NetworkAdapter> adapters)
    {
        var reachable = adapters.Where(a => a.IsLan && a.HasRouter).ToList();
        var adapter = reachable
            // The firewall rule is for private networks only, so a domain's network wouldn't work either.
            .Where(a => a.Category == NetworkCategory.Private)
            .OrderBy(a => Convert.ToHexString(a.Address.GetAddressBytes()), StringComparer.Ordinal)
            .FirstOrDefault();
        return new HomeNetwork(adapter, adapter is null && reachable.Count > 0);
    }
}
