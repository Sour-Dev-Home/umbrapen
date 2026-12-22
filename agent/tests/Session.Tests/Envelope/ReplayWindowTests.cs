using Umbrapen.Session.Envelope;

namespace Umbrapen.Session.Tests.Envelope;

public class ReplayWindowTests
{
    private readonly ReplayWindow _window = new();

    [Fact]
    public void The_first_counter_may_be_anything_even_0()
    {
        Assert.True(_window.IsNew(0));
        Assert.True(_window.IsNew(1_000));
        Accept(0);
        Assert.False(_window.IsNew(0));
    }

    [Fact]
    public void Exactly_the_63_counters_below_the_highest_are_remembered()
    {
        Accept(1_000);

        Assert.True(_window.IsNew(937));
        Assert.False(_window.IsNew(936));
        Assert.False(_window.IsNew(0));
    }

    [Fact]
    public void A_late_counter_is_accepted_once()
    {
        Accept(10);
        Accept(7);

        Assert.False(_window.IsNew(7));
        Assert.True(_window.IsNew(8));
    }

    [Fact]
    public void Asking_changes_nothing()
    {
        Accept(5);

        Assert.True(_window.IsNew(ulong.MaxValue - 1));

        Assert.True(_window.IsNew(4));
        Assert.True(_window.IsNew(6));
    }

    [Theory]
    [InlineData(63)]
    [InlineData(64)]
    [InlineData(65)]
    [InlineData(128)]
    public void A_jump_forgets_only_what_leaves_the_window(int jump)
    {
        Accept(100);
        Accept(100 + (ulong)jump);

        Assert.False(_window.IsNew(100));
        Assert.True(_window.IsNew(100 + (ulong)jump - 1));
        Assert.True(_window.IsNew(100 + (ulong)jump - 62));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(ulong.MaxValue - 5_000)]
    public void It_agrees_with_a_simple_model(ulong start)
    {
        var random = new Random(20261221);
        var accepted = new HashSet<ulong>();
        ulong highest = 0;
        var counter = start;
        for (var i = 0; i < 20_000; i++)
        {
            // Mostly near the front, sometimes far behind or a jump ahead, never past the last allowed counter.
            var step = random.Next(20) == 0 ? random.Next(-200, 200) : random.Next(-70, 4);
            if (step < 0 ? (ulong)-step > counter - start : (ulong)step >= ulong.MaxValue - counter)
                continue;
            var candidate = unchecked(counter + (ulong)step);
            var expected = accepted.Count == 0
                || (!accepted.Contains(candidate) && (candidate > highest || highest - candidate <= 63));

            Assert.True(expected == _window.IsNew(candidate), $"Step {i}: {candidate}, highest {highest}");
            if (!expected)
                continue;
            _window.Accept(candidate);
            accepted.Add(candidate);
            highest = Math.Max(highest, candidate);
            counter = highest;
        }

        Assert.True(accepted.Count > 1_000, $"Only {accepted.Count} were accepted, so little was tested");
    }

    private void Accept(ulong counter)
    {
        Assert.True(_window.IsNew(counter));
        _window.Accept(counter);
    }
}
