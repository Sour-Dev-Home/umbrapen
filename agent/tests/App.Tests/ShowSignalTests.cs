using Umbrapen.Platform;

namespace Umbrapen.App.Tests;

public class ShowSignalTests
{
    private readonly string _name = $"umbrapen-test-{Guid.NewGuid():N}";

    [Fact]
    public void A_second_start_reaches_the_running_copy_each_time()
    {
        Assert.False(ShowSignal.TryAsk(_name));

        using var asked = new SemaphoreSlim(0);
        using (ShowSignal.TryCreate(_name, () => asked.Release()))
        {
            for (var i = 0; i < 2; i++)
            {
                Assert.True(ShowSignal.TryAsk(_name));
                Assert.True(asked.Wait(TimeSpan.FromSeconds(20), TestContext.Current.CancellationToken));
            }
        }

        Assert.False(ShowSignal.TryAsk(_name));
    }

    /// <summary>Only the names: an Umbrapen that runs on this PC may listen to the first.</summary>
    [Fact]
    public void Each_kind_of_copy_asks_only_its_own_kind()
    {
        var ordinary = App.SignalFor(new OwnFolder("folder", null));
        var packaged = App.SignalFor(new OwnFolder("folder", "UmbrapenTestOnly_0123456789abc"));

        Assert.Equal("Umbrapen.ShowWindow", ordinary);
        Assert.Equal("Umbrapen.ShowWindow.UmbrapenTestOnly_0123456789abc", packaged);
    }

    [Fact]
    public void The_name_is_free_as_soon_as_the_signal_is_closed()
    {
        for (var i = 0; i < 200; i++)
        {
            using (var signal = ShowSignal.TryCreate(_name, () => { }))
            {
                Assert.NotNull(signal);
                Assert.True(ShowSignal.TryAsk(_name));
            }

            Assert.False(ShowSignal.TryAsk(_name));
        }
    }

    [Fact]
    public void Closing_it_again_does_nothing()
    {
        var signal = ShowSignal.TryCreate(_name, () => { });
        Assert.NotNull(signal);

        signal.Dispose();
        signal.Dispose();
    }

    [Fact]
    public void An_event_that_another_program_made_first_is_not_used()
    {
        // Set by hand and never reset, it would ask without end.
        using var foreign = new EventWaitHandle(false, EventResetMode.ManualReset, _name);

        using var signal = ShowSignal.TryCreate(_name, () => { });

        Assert.Null(signal);
    }

    [Fact]
    public void A_name_that_is_something_else_stops_nothing()
    {
        using var foreign = new Mutex(false, _name);

        using var signal = ShowSignal.TryCreate(_name, () => { });

        Assert.Null(signal);
        Assert.False(ShowSignal.TryAsk(_name));
    }
}
