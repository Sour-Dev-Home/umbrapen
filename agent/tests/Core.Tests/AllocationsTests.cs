using Umbrapen.Tests.Shared;
using Xunit.Sdk;

namespace Umbrapen.Core.Tests;

public sealed class AllocationsTests
{
    // Kept in a field, so that the runtime can't leave the allocation out.
    private byte[]? _kept;

    [Fact]
    public void An_allocation_in_every_call_fails_with_the_bytes_of_every_round()
    {
        var failure = Assert.Throws<FailException>(() => Allocations.AssertNone(_ => () => _kept = new byte[1]));

        Assert.Equal(5, failure.Message.Split("Bytes: ")[1].Split(", ").Count(bytes => bytes != "0"));
        Assert.NotNull(_kept);
    }

    [Fact]
    public void An_allocation_in_one_round_only_passes_in_the_next()
    {
        var rounds = Allocations.AssertNone(round => () =>
        {
            if (round <= 1)
                _kept = new byte[1];
        });

        Assert.Equal(3, rounds);
    }
}
