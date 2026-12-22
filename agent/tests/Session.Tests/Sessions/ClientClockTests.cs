using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

public class ClientClockTests
{
    private const long Ms = 1_000;
    private const long Now = 100_000 * Ms;
    private const long ClientAhead = 7_000_000 * Ms;

    private readonly ClientClock _clock = new();

    [Fact]
    public void Without_an_answer_there_is_no_mapping() =>
        Assert.False(_clock.TryGetAge(0, Now, out _));

    [Theory]
    [InlineData(ClientAhead)]
    [InlineData(-Now / 2)]
    public void The_age_uses_the_difference_between_the_clocks(long ahead)
    {
        Answer(sentUs: Now, there: 5 * Ms, back: 5 * Ms, ahead: ahead);

        Assert.Equal(30 * Ms, Age(clientUs: Now + ahead, nowUs: Now + (30 * Ms)));
        Assert.Equal(-20 * Ms, Age(clientUs: Now + ahead + (50 * Ms), nowUs: Now + (30 * Ms)));
    }

    [Fact]
    public void The_time_the_client_took_to_answer_does_not_count()
    {
        Answer(sentUs: Now, there: 5 * Ms, back: 5 * Ms, clientTook: 200 * Ms);

        Assert.Equal(0, Age(clientUs: Now + ClientAhead, nowUs: Now));
    }

    [Fact]
    public void The_answer_with_the_shortest_round_trip_wins_whatever_the_order()
    {
        Answer(sentUs: Now, there: 90 * Ms, back: 10 * Ms);
        Answer(sentUs: Now + (1_000 * Ms), there: 2 * Ms, back: 2 * Ms);
        Answer(sentUs: Now + (2_000 * Ms), there: 10 * Ms, back: 90 * Ms);

        Assert.Equal(0, Age(clientUs: Now + ClientAhead, nowUs: Now));
    }

    [Fact]
    public void The_round_trip_leaves_out_the_time_the_client_took()
    {
        // Arrives later after its ping than the other, but spends less time on the network.
        Answer(sentUs: Now, there: 1 * Ms, back: 1 * Ms, clientTook: 198 * Ms);
        Answer(sentUs: Now + (1_000 * Ms), there: 90 * Ms, back: 10 * Ms);

        Assert.Equal(0, Age(clientUs: Now + ClientAhead, nowUs: Now));
    }

    [Fact]
    public void A_flood_of_answers_is_not_all_kept()
    {
        for (var i = 1; i <= 32; i++)
            Answer(sentUs: Now, there: i, back: 0);
        Answer(sentUs: Now + (5_000 * Ms), there: 40, back: 0);

        Assert.False(_clock.TryGetAge(0, Now + (11_000 * Ms), out _));
    }

    [Fact]
    public void An_answer_counts_up_to_500_ms_after_its_ping()
    {
        Answer(sentUs: Now, there: 250 * Ms, back: (250 * Ms) + 1);
        Assert.False(_clock.TryGetAge(0, Now + (501 * Ms), out _));

        Answer(sentUs: Now, there: 250 * Ms, back: 250 * Ms);
        Assert.True(_clock.TryGetAge(0, Now + (501 * Ms), out _));
    }

    [Fact]
    public void An_answer_is_forgotten_after_10_s()
    {
        Answer(sentUs: Now, there: 0, back: 0);

        Assert.True(_clock.TryGetAge(0, Now + (10_000 * Ms), out _));
        Assert.False(_clock.TryGetAge(0, Now + (10_000 * Ms) + 1, out _));
    }

    [Fact]
    public void When_the_best_answer_expires_the_next_best_takes_over()
    {
        Answer(sentUs: Now, there: 0, back: 0);
        Answer(sentUs: Now + (5_000 * Ms), there: 40 * Ms, back: 0);

        Assert.Equal(0, Age(clientUs: Now + ClientAhead, nowUs: Now));
        // The slow way there reads as a client clock that is 20 ms further ahead.
        Assert.Equal(20 * Ms, Age(clientUs: Now + (12_000 * Ms) + ClientAhead, nowUs: Now + (12_000 * Ms)));
    }

    [Theory]
    [InlineData(1, 0, 0)] // Answers a ping from the future.
    [InlineData(0, 10, 9)] // Sent before it was received.
    [InlineData(-10_000, 0, 20_000)] // Took longer to answer than the whole round trip.
    [InlineData(0, 0, ulong.MaxValue)]
    [InlineData(0, ulong.MaxValue, 0)]
    public void An_answer_that_makes_no_sense_is_ignored(long pingOffsetUs, ulong receivedUs, ulong sentUs)
    {
        _clock.Add(new Message.Pong(0, (ulong)(Now + pingOffsetUs), receivedUs, sentUs), Now);

        Assert.False(_clock.TryGetAge(0, Now, out _));
    }

    [Fact]
    public void Extreme_times_give_a_limited_age_instead_of_wrapping()
    {
        _clock.Add(new Message.Pong(0, (ulong)Now, ulong.MaxValue, ulong.MaxValue), Now);
        Assert.Equal(long.MaxValue, Age(clientUs: 0, nowUs: Now));

        var other = new ClientClock();
        other.Add(new Message.Pong(0, (ulong)Now, 0, 0), Now);
        Assert.True(other.TryGetAge(ulong.MaxValue, Now, out var age));
        Assert.Equal(long.MinValue, age);
    }

    private void Answer(long sentUs, long there, long back, long clientTook = 0, long ahead = ClientAhead)
    {
        var received = sentUs + there + ahead;
        var pong = new Message.Pong(0, (ulong)sentUs, (ulong)received, (ulong)(received + clientTook));
        _clock.Add(pong, sentUs + there + clientTook + back);
    }

    private long Age(long clientUs, long nowUs)
    {
        Assert.True(_clock.TryGetAge((ulong)clientUs, nowUs, out var age));
        return age;
    }
}
