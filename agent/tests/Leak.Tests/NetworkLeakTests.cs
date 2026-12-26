using Umbrapen.Platform;

namespace Umbrapen.Leak.Tests;

/// <summary>
/// The look at the PC's network, once a second while the port is open. It only reads, and shows nothing of what it read.
/// </summary>
public sealed class NetworkLeakTests
{
    [Fact]
    public void Looking_at_the_network_leaves_nothing_behind()
    {
        // Windows' objects for the networks are .NET objects too. A look takes about 16 ms, so there are few of them.
        using var growth = new Growth(bytesEach: 200, nativeBytesEach: 20_000);

        growth.AssertNone(few: 50, _ => HomeNetwork.Choose(NetworkReader.Read()), mostTimes: 4);
    }

    [Fact]
    public void Reading_the_routes_leaves_nothing_behind()
    {
        // A list that isn't freed is 104 bytes for each route, and even a PC with one adapter has about a dozen.
        using var growth = new Growth(bytesEach: 20, nativeBytesEach: 300);

        growth.AssertNone(few: 5_000, _ => RouteTable.Read(), mostTimes: 4);
    }
}
