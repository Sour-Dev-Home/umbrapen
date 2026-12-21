namespace Umbrapen.Core.Tests;

public class SequenceNumberTests
{
    [Theory]
    [InlineData(1u, 0u)]
    [InlineData(0u, uint.MaxValue)]
    [InlineData(5u, uint.MaxValue - 5)]
    [InlineData(int.MaxValue, 0u)]
    public void A_later_message_is_newer_even_across_the_wrap(uint candidate, uint lastApplied) =>
        Assert.True(SequenceNumber.IsNewer(candidate, lastApplied));

    [Theory]
    [InlineData(0u, 1u)]
    [InlineData(uint.MaxValue, 0u)]
    [InlineData(uint.MaxValue - 5, 5u)]
    public void An_earlier_message_is_not_newer_even_across_the_wrap(uint candidate, uint lastApplied) =>
        Assert.False(SequenceNumber.IsNewer(candidate, lastApplied));

    [Theory]
    [InlineData(0u)]
    [InlineData(uint.MaxValue)]
    public void A_repeated_message_is_not_newer(uint seq) => Assert.False(SequenceNumber.IsNewer(seq, seq));

    [Fact]
    public void Half_the_range_apart_neither_message_is_newer()
    {
        Assert.False(SequenceNumber.IsNewer(0x8000_0000, 0));
        Assert.False(SequenceNumber.IsNewer(0, 0x8000_0000));
    }
}
