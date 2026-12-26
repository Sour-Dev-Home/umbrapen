using System.Net;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Platform.Tests;

/// <summary>
/// The choice against a slow reference that writes every address as 32 characters and compares their beginnings.
/// </summary>
public class HomeNetworkRandomTests
{
    // Close together, so that ranges often meet. The last three are no home addresses.
    private static readonly uint[] Places =
        [0xC0A8_0114, 0xC0A8_0014, 0x0A00_0014, 0xAC10_0014, 0xAC20_0014, 0x6440_0014, 0x0B00_0014];

    [Theory]
    [MemberData(nameof(Seeds))]
    public void It_decides_as_the_slow_reference_does(int seed)
    {
        var random = new Random(seed);
        var seen = new Dictionary<Type, int>();
        for (var i = 0; i < 20_000; i++)
        {
            var facts = MakeUp(random);
            var expected = Reference(facts);
            var chosen = HomeNetwork.Choose(facts);
            Assert.True(expected == chosen, $"PC {i}: {chosen.GetType().Name}, not {expected.GetType().Name}");
            seen[chosen.GetType()] = seen.GetValueOrDefault(chosen.GetType()) + 1;
        }

        // Every answer came often enough to mean something.
        Assert.Equal(7, seen.Count);
        Assert.All(seen.Values, times => Assert.InRange(times, 100, int.MaxValue));
    }

    public static TheoryData<int> Seeds() => LongRun.Seeds(usually: 5);

    private static HomeNetwork Reference(NetworkFacts facts)
    {
        var withRouter = facts.Adapters.Where(a => a.IsLan && a.HasRouter).ToList();
        var homes = withRouter.Where(a => a.Category == NetworkCategory.Private).ToList();
        if (withRouter.Count == 0)
            return new HomeNetwork.None();
        if (homes.Count == 0)
            return new HomeNetwork.NotPrivate();
        if (homes.Count > 1)
            return new HomeNetwork.Several();
        var home = homes[0];
        if (home.NetworkId is null)
            return new HomeNetwork.Unclear();
        var bytes = home.Address.GetAddressBytes();
        var isHomeAddress = bytes[0] == 10 || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
        if (!isHomeAddress || home.PrefixLength < 16 || home.PrefixLength > 30)
            return new HomeNetwork.NotHome();

        var own = Bits(home.Address)[..home.PrefixLength];
        foreach (var other in facts.Adapters.Where(a => a.Index != home.Index))
        {
            var its = Bits(other.Address)[..other.PrefixLength];
            if (its.StartsWith(own, StringComparison.Ordinal) || own.StartsWith(its, StringComparison.Ordinal))
                return new HomeNetwork.InTheWay();
        }

        if (facts.Routes.Any(r => r.PrefixLength > 32))
            return new HomeNetwork.Unclear();
        foreach (var route in facts.Routes.Where(r => r.AdapterIndex != home.Index))
        {
            var its = Convert.ToString(route.Destination, 2).PadLeft(32, '0')[..route.PrefixLength];
            if (its.StartsWith(own, StringComparison.Ordinal) && !facts.DownAdapters.Contains(route.AdapterIndex))
                return new HomeNetwork.InTheWay();
        }

        return facts.Routes.Any(r => r.AdapterIndex == home.Index)
            ? new HomeNetwork.Found(home)
            : new HomeNetwork.Unclear();
    }

    private static string Bits(IPAddress address) =>
        string.Concat(address.GetAddressBytes().Select(b => Convert.ToString(b, 2).PadLeft(8, '0')));

    private static NetworkFacts MakeUp(Random random)
    {
        var adapters = new List<NetworkAdapter>();
        for (var index = 1; index <= random.Next(1, 5); index++)
        {
            var isLikely = random.Next(3) == 0 || (index == 1 && random.Next(10) != 0);
            adapters.Add(new(
                $"{index}", index, IsLan: isLikely, HasRouter: isLikely || random.Next(4) == 0,
                random.Next(4) == 0 ? NetworkCategory.Public : NetworkCategory.Private,
                random.Next(20) == 0 ? null : Guid.NewGuid(), new IPAddress(Bytes(Place(random))), Length(random)));
        }

        var routes = new List<NetworkRoute>();
        for (var i = random.Next(6); i > 0; i--)
            routes.Add(new(random.Next(1, 8), Place(random), random.Next(50) == 0 ? 255 : random.Next(33)));
        if (random.Next(10) != 0)
            routes.Add(new(1, 0, 0));
        return new(adapters, new HashSet<int> { 6, 7 }, routes);
    }

    private static int Length(Random random) => random.Next(5) == 0 ? random.Next(33) : random.Next(16, 31);

    /// <summary>One of the places, often with one or two bits turned.</summary>
    private static uint Place(Random random)
    {
        var place = Places[random.Next(Places.Length)];
        for (var turns = random.Next(3); turns > 0; turns--)
            place ^= 1u << random.Next(24);
        return place;
    }

    private static byte[] Bytes(uint address) =>
        [(byte)(address >> 24), (byte)(address >> 16), (byte)(address >> 8), (byte)address];
}
