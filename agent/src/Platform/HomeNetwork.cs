namespace Umbrapen.Platform;

/// <summary>Where the agent may listen (ADR 0012): on one adapter, of a network that Windows marks as private.</summary>
public abstract record HomeNetwork
{
    private HomeNetwork()
    {
    }

    /// <summary>The one adapter to listen on.</summary>
    public sealed record Found(NetworkAdapter Adapter) : HomeNetwork;

    /// <summary>No adapter leads to a network with a router.</summary>
    public sealed record None : HomeNetwork;

    /// <summary>There is a network, but Windows doesn't mark it as private.</summary>
    public sealed record NotPrivate : HomeNetwork;

    /// <summary>Several private networks, one of which can be a VPN: nothing says which one the iPad is on.</summary>
    public sealed record Several : HomeNetwork;

    /// <summary>Chooses among the adapters that are up.</summary>
    public static HomeNetwork Choose(IEnumerable<NetworkAdapter> adapters)
    {
        var reachable = adapters.Where(a => a.IsLan && a.HasRouter).ToList();
        // The firewall rule is for private networks only, so a domain's network wouldn't work either.
        var candidates = reachable.Where(a => a.Category == NetworkCategory.Private).ToList();
        return candidates.Count switch
        {
            1 => new Found(candidates[0]),
            > 1 => new Several(),
            _ => reachable.Count > 0 ? new NotPrivate() : new None(),
        };
    }
}
