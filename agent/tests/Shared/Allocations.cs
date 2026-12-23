using Xunit;

namespace Umbrapen.Tests.Shared;

/// <summary>
/// Shows that code allocates nothing each time it runs. One measurement isn't enough: now and then a round counted a few
/// kilobytes that the code under test didn't allocate. Likely, but only inferred: something that the runtime allocates
/// once on this thread. An allocation of the code's own is in every round, if it happens each time the code runs. One
/// that is rarer than once per round passes: a single round without it is enough.
/// </summary>
internal static class Allocations
{
    private const int MaxRounds = 5;

    /// <summary>Fails unless one of up to five rounds allocates nothing. A whole round runs before them, unmeasured.</summary>
    /// <param name="prepare">
    /// Makes the work of one round, from the round's number: 0 for the unmeasured one, then 1 and on. What it
    /// allocates itself doesn't count.
    /// </param>
    /// <returns>How many rounds ran, with the unmeasured one.</returns>
    public static int AssertNone(Func<int, Action> prepare)
    {
        prepare(0)();
        var bytes = new List<long>(MaxRounds);
        for (var round = 1; round <= MaxRounds; round++)
        {
            var work = prepare(round);
            var before = GC.GetAllocatedBytesForCurrentThread();
            work();
            bytes.Add(GC.GetAllocatedBytesForCurrentThread() - before);
            if (bytes[^1] == 0)
                return round + 1;
        }

        Assert.Fail($"Every round allocated. Bytes: {string.Join(", ", bytes)}");
        return 0;
    }
}
