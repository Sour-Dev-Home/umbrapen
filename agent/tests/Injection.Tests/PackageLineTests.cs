using Umbrapen.PenTest;

namespace Umbrapen.Injection.Tests;

/// <summary>PenTest's first line: an ordinary copy must never look like a packaged one.</summary>
public class PackageLineTests
{
    private const string Name = "Example_1.0.0.0_x64__abc";

    [Fact]
    public void A_packaged_copy_names_its_package() =>
        Assert.Equal($"Runs from the Windows package {Name}", PackageLine.For(PackageLine.Success, Name));

    [Theory]
    [InlineData(PackageLine.NoPackage, "No package")]
    [InlineData(122, "error 122")] // ERROR_INSUFFICIENT_BUFFER, winerror.h
    public void Any_other_answer_names_none(int result, string expected)
    {
        var line = PackageLine.For(result, Name);

        Assert.Contains(expected, line, StringComparison.Ordinal);
        Assert.DoesNotContain(Name, line, StringComparison.Ordinal);
        Assert.DoesNotContain("Runs from", line, StringComparison.Ordinal);
    }
}
