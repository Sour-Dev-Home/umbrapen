using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Umbrapen.Platform;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>What opens outside of the window: "Privacy" and the network settings. No test opens a real program.</summary>
public sealed partial class WindowModelTests
{
    private readonly List<ProcessStartInfo> _started = [];
    private Action _whileStarting = () => { };

    [Fact]
    public void Privacy_opens_exactly_its_page_and_only_when_asked()
    {
        PairWithoutConnecting();
        Refresh();
        Assert.Empty(_started);

        _window.OpenPrivacy();

        AssertOnlyThePage();
        Assert.Null(_window.Notice);
        Assert.Equal(WindowPage.Home, _window.Page);
    }

    [Fact]
    public void Without_a_browser_it_says_a_plain_sentence_once_until_a_click_works()
    {
        _window.Report("Something else.");
        foreach (var error in new Exception[] { new Win32Exception(1155), new FileNotFoundException() })
        {
            _whileStarting = () => throw error;
            _window.OpenPrivacy();
            Assert.Equal($"{WindowModel.NoBrowser}\n\nSomething else.", _window.Notice);
        }

        PlainWordsTests.AssertPlain(_window.Notice!);

        // Also when something newer stands above it.
        _window.Report("Something newer.");
        _whileStarting = () => { };
        _window.OpenPrivacy();
        Assert.Equal("Something newer.\n\nSomething else.", _window.Notice);
    }

    [Fact]
    public void A_click_that_works_leaves_nothing_of_the_missing_browser()
    {
        _whileStarting = () => throw new Win32Exception(1155);
        _window.OpenPrivacy();
        Assert.Equal(WindowModel.NoBrowser, _window.Notice);

        _whileStarting = () => { };
        _window.OpenPrivacy();

        Assert.Null(_window.Notice);
    }

    [Fact]
    public void Without_the_network_settings_the_notice_above_the_button_stays_as_it_is()
    {
        _network.Network = new HomeNetwork.NotPrivate();
        _window.AddDevice();
        var before = _window.Notice;
        Assert.NotNull(before);
        foreach (var error in new Exception[] { new Win32Exception(1155), new FileNotFoundException() })
        {
            _whileStarting = () => throw error;
            _window.OpenNetworkSettings();
            Assert.Equal((before, true), (_window.Notice, _window.OffersNetworkSettings));
        }
    }

    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public void A_click_of_the_pen_while_another_program_starts_slowly_gives_no_access(bool isPrivacy, bool works)
    {
        _whileStarting = () =>
        {
            PenClicksAndWindowsIsSlow();
            if (!works)
                throw new InvalidOperationException("Not what a missing browser throws.");
        };
        Action open = isPrivacy ? _window.OpenPrivacy : _window.OpenNetworkSettings;

        if (works)
            open();
        else
            Assert.Throws<InvalidOperationException>(open);

        AssertThePenGivesNoAccess();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Nor_does_one_while_a_pause_or_a_removal_waits_for_the_pen(bool isPause)
    {
        Connect();
        Refresh();
        var lifts = 0;
        _world.OnLift = () =>
        {
            if (lifts++ == 0)
                PenClicksAndWindowsIsSlow();
        };

        if (isPause)
            _window.SetPaused(true);
        else
            _window.Remove(_window.Devices[0]);

        Assert.NotEqual(0, lifts);
        AssertThePenGivesNoAccess();
    }

    /// <summary>The pen clicks at the beginning, and the click is handled after the wait.</summary>
    private void PenClicksAndWindowsIsSlow()
    {
        _world.LastInputUs = _world.NowMicros;
        _world.NowMicros += 3_000 * World.Ms;
    }

    private void AssertThePenGivesNoAccess()
    {
        Assert.False(_window.MayRemove());
        // The control: it isn't refused for good.
        _world.NowMicros += 3_000 * World.Ms;
        Assert.True(_window.MayRemove());
    }

    private void StartNothing(ProcessStartInfo start)
    {
        _whileStarting();
        _started.Add(start);
    }

    // Written here a second time on purpose.
    private void AssertOnlyThePage() => AssertOnly("https://umbrapen.com/privacy");

    private void AssertOnly(string address)
    {
        var start = Assert.Single(_started);
        Assert.Equal(address, start.FileName);
        Assert.Equal(("", 0, "", true), (start.Arguments, start.ArgumentList.Count, start.Verb, start.UseShellExecute));
    }

    /// <summary>The real button, right after "Report a problem" and in all else like it.</summary>
    private void PrivacyIsBesideTheReport(string name)
    {
        var renderer = new PageRenderer(_window);
        _ = renderer.Render(name);
        // Named also says that there is only one: never in the buttons and in the rows at once.
        var (report, privacy) = ((Button)renderer.Named("Report a problem"), (Button)renderer.Named("Privacy"));
        var together = Assert.IsAssignableFrom<Panel>(privacy.Parent).Children;
        Assert.Equal(together.IndexOf(report) + 1, together.IndexOf(privacy));
        Assert.Equal(
            (report.IsTabStop, report.TabIndex, report.Focusable, report.IsEnabled, report.FontSize, report.Template),
            (privacy.IsTabStop, privacy.TabIndex, privacy.Focusable, privacy.IsEnabled, privacy.FontSize, privacy.Template));
        Assert.Equal("Privacy", new ButtonAutomationPeer(privacy).GetName());

        _started.Clear();
        Click(privacy);
        AssertOnlyThePage();
        renderer.LetGo();
    }

    /// <summary>The real button under the notice about a public network.</summary>
    private void NetworkSettingsOpen(string name)
    {
        var renderer = new PageRenderer(_window);
        _ = renderer.Render(name);
        _started.Clear();
        Click((Button)renderer.Named("Open network settings"));
        AssertOnly("ms-settings:network-status");
        renderer.LetGo();
    }
}
