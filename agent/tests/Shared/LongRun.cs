using System.Globalization;
using Xunit;

namespace Umbrapen.Tests.Shared;

/// <summary>
/// How long the tests with random input run. Normally a few fixed seeds. With UMBRAPEN_LONG_TESTS=20 there are 20 times
/// as many, for a run by hand. The seed is the test's argument, so a failure names it.
/// </summary>
internal static class LongRun
{
    private const string Variable = "UMBRAPEN_LONG_TESTS";
    private const int FirstSeed = 20261224;

    public static int Times { get; } =
        int.TryParse(
            Environment.GetEnvironmentVariable(Variable), NumberStyles.None, CultureInfo.InvariantCulture, out var times)
            ? Math.Clamp(times, 1, 10_000)
            : 1;

    public static TheoryData<int> Seeds(int usually) => [.. Enumerable.Range(FirstSeed, usually * Times)];
}
