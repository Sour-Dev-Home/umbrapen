using System.Net;

namespace Umbrapen.Network;

/// <summary>
/// Every address that this PC has now. It changes while the port is open, from any thread, and asking never waits.
/// Until somebody has said which they are, every address counts as the PC's, so that nobody gets in.
/// </summary>
internal sealed class PcAddresses
{
    private volatile HashSet<IPAddress> _all = [];

    /// <summary>Replaces all of them. From the next connection on.</summary>
    public void Set(IEnumerable<IPAddress> addresses) => _all = [.. addresses];

    public bool Contains(IPAddress address)
    {
        var all = _all;
        return all.Count == 0 || all.Contains(address);
    }
}
