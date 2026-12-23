using System.Windows.Controls;
using Umbrapen.Platform;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>"Connect iPad" (ADR 0018).</summary>
public sealed partial class WindowModelTests
{
    [Fact]
    public void Connect_iPad_is_off_without_a_paired_iPad()
    {
        Assert.False(_window.CanConnect);

        _window.ConnectDevice();

        Assert.Null(_window.WaitingText);
        Assert.Empty(_network.Opened);
    }

    [Fact]
    public void The_window_says_that_it_waits_for_how_long_and_stops()
    {
        PairWithoutConnecting();
        Assert.True(_window.CanConnect);

        _window.ConnectDevice();

        Assert.Equal((WindowPage.Home, "Waiting for your iPad", false), (_window.Page, _window.Status, _window.CanConnect));
        Assert.StartsWith("Waiting for a paired iPad for another 10:00.", _window.WaitingText, StringComparison.Ordinal);
        _world.NowMicros += 594_500 * World.Ms;
        Refresh();
        Assert.StartsWith("Waiting for a paired iPad for another 0:06.", _window.WaitingText, StringComparison.Ordinal);

        _window.StopWaiting();

        Assert.Equal(("Not connected", null, true), (_window.Status, _window.WaitingText, _window.CanConnect));
        Assert.Equal(0, _network.OpenPorts);
    }

    [Fact]
    public void The_window_no_longer_waits_once_an_iPad_is_connected()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        ConnectPaired();

        // Before the connection's own check, which comes once a second.
        Refresh();

        Assert.True(_window.IsConnected);
        Assert.Equal((null, false), (_window.WaitingText, _window.CanConnect));
    }

    [Fact]
    public void Pausing_ends_the_wait_in_the_window_at_once()
    {
        PairWithoutConnecting();
        _window.ConnectDevice();

        _window.SetPaused(true);

        Assert.Equal((null, false), (_window.WaitingText, _window.CanConnect));
        _window.ConnectDevice();
        _connection.Tick();
        Assert.Equal(0, _network.OpenPorts);
        _window.SetPaused(false);
        Assert.Equal((null, true), (_window.WaitingText, _window.CanConnect));
    }

    [Fact]
    public void The_pen_can_stop_the_wait_but_not_start_it()
    {
        PairWithoutConnecting();
        _world.LastInputUs = _world.NowMicros;

        _window.ConnectDevice();
        Assert.Equal((null, PenGuard.PutItDown), (_window.WaitingText, _window.PenHint));
        Assert.Empty(_network.Opened);

        _world.NowMicros += 2_000 * World.Ms;
        _window.ConnectDevice();
        Assert.NotNull(_window.WaitingText);
        _world.LastInputUs = _world.NowMicros;
        _window.StopWaiting();
        Assert.Null(_window.WaitingText);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_click_that_waited_while_the_port_closed_counts_as_made_back_then(bool penUsed)
    {
        PairWithoutConnecting();
        _window.ConnectDevice();
        _network.OnClose = () =>
        {
            if (penUsed)
                _world.LastInputUs = _world.NowMicros;
            _world.NowMicros += 3_000 * World.Ms;
        };
        _window.StopWaiting();

        Assert.Equal(!penUsed, _window.MayRemove());

        _world.NowMicros += 3_000 * World.Ms;
        Assert.True(_window.MayRemove());
    }

    [Fact]
    public void A_public_network_is_explained_instead_of_waiting()
    {
        PairWithoutConnecting();
        _network.Network = new HomeNetwork.NotPrivate();

        _window.ConnectDevice();

        Assert.Equal((null, true), (_window.WaitingText, _window.OffersNetworkSettings));
        Assert.Contains("public", _window.Notice, StringComparison.Ordinal);

        _network.Network = new HomeNetwork.Found(TestNetwork.Home);
        _window.ConnectDevice();
        Assert.Null(_window.Notice);
        Assert.NotNull(_window.WaitingText);
    }

    private void PairWithoutConnecting()
    {
        Assert.True(((IDeviceKeys)_store).TryAdd([.. Enumerable.Repeat((byte)7, 16)], new byte[32], "iPad"));
        Refresh();
    }

    private void ConnectPaired()
    {
        var client = new TestClient([.. Enumerable.Repeat((byte)7, 16)], new byte[32]);
        _clients.Add(client);
        _world.Activate(_server, client);
    }

    /// <summary>The real buttons, clicked on the page. Leaves no iPad behind.</summary>
    private void WaitsOnTheHomePage(Action<string, string[]> shows)
    {
        Assert.DoesNotContain("Connect iPad", new PageRenderer(_window).Render("home-none-paired"));
        PairWithoutConnecting();
        shows("home-paired", ["Connect iPad"]);
        var renderer = new PageRenderer(_window);
        Assert.DoesNotContain("Stop waiting", renderer.Render("home-not-waiting"));

        Click(Named("Connect iPad"));
        Assert.NotNull(_window.WaitingText);
        shows("home-waiting", [_window.WaitingText, "Stop waiting"]);
        _ = renderer.Render("home-waiting-buttons");
        Assert.False(Named("Connect iPad").IsEnabled);

        Click(Named("Stop waiting"));
        Assert.Null(_window.WaitingText);
        Assert.True(_store.Remove([.. Enumerable.Repeat((byte)7, 16)]));
        Refresh();

        Button Named(string text) => renderer.All<Button>().Single(b => b.Content is string content && content == text);
    }
}
