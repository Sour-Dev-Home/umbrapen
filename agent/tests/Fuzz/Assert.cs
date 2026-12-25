using System.Diagnostics.CodeAnalysis;

namespace Umbrapen.Fuzz;

/// <summary>What the targets and the files shared with the tests check with. A failure is a finding.</summary>
internal static class Assert
{
    public static void True([DoesNotReturnIf(false)] bool condition, string? message = null)
    {
        if (!condition)
            throw new BrokenRuleException(message ?? "Expected true");
    }

    public static void False([DoesNotReturnIf(true)] bool condition, string? message = null) =>
        True(!condition, message ?? "Expected false");

    public static void Equal<T>(T expected, T actual, string? message = null) =>
        True(EqualityComparer<T>.Default.Equals(expected, actual), $"{message ?? "Not equal"}: {expected}, {actual}");

    public static void Bytes(ReadOnlySpan<byte> expected, ReadOnlySpan<byte> actual, string message)
    {
        if (!expected.SequenceEqual(actual))
            throw new BrokenRuleException($"{message}: {Convert.ToHexString(expected)}, {Convert.ToHexString(actual)}");
    }

    public static void Null(object? value) => True(value is null, $"Expected null: {value}");

    public static void Same(object? expected, object? actual) =>
        True(ReferenceEquals(expected, actual), "Not the same object");
}
