using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.App.Tests;

/// <summary>When the window is left out of pictures of the screen, with Windows simulated.</summary>
public sealed class CaptureRuleTests
{
    private readonly World _world = new();
    private readonly List<bool> _asked = [];
    private readonly CaptureRule _rule;
    private bool _windowsAgrees = true;

    public CaptureRuleTests() => _rule = new CaptureRule(_world)
    {
        Apply = keepOut =>
        {
            _asked.Add(keepOut);
            return _windowsAgrees;
        },
    };

    [Theory]
    [InlineData(nameof(WindowPage.Code))]
    [InlineData(nameof(WindowPage.Question))]
    public void A_code_or_the_question_keeps_the_window_out_at_once(string page)
    {
        _rule.Shows(Enum.Parse<WindowPage>(page));

        Assert.Equal([true], _asked);
        Assert.False(_rule.IsRefused);
    }

    [Theory]
    [InlineData(nameof(WindowPage.Home))]
    [InlineData(nameof(WindowPage.Expired))]
    [InlineData(nameof(WindowPage.Saving))]
    [InlineData(nameof(WindowPage.Paired))]
    [InlineData(nameof(WindowPage.Failed))]
    [InlineData(nameof(WindowPage.Pen))]
    public void Other_pages_leave_the_window_as_it_is(string page)
    {
        _rule.Shows(Enum.Parse<WindowPage>(page));
        DrawnAndAWhileLater();

        Assert.Empty(_asked);
        Assert.False(_rule.AwaitsFrames);
    }

    [Fact]
    public void The_window_comes_back_only_after_two_frames_and_half_a_second()
    {
        _rule.Shows(WindowPage.Code);
        _rule.Shows(WindowPage.Home);
        Assert.True(_rule.AwaitsFrames);
        Later(10_000);
        Assert.Equal([true], _asked);

        _rule.Frame(isOnScreen: true);
        Later(10_000);
        Assert.Equal([true], _asked);

        _rule.Frame(isOnScreen: true);
        Assert.False(_rule.AwaitsFrames);
        Later(499);
        Assert.Equal([true], _asked);
        Later(1);
        Assert.Equal([true, false], _asked);
        Later(10_000);
        Assert.Equal([true, false], _asked);
    }

    [Fact]
    public void A_window_that_is_not_on_the_screen_has_drawn_nothing()
    {
        _rule.Shows(WindowPage.Code);
        _rule.Shows(WindowPage.Home);

        _rule.Frame(isOnScreen: false);
        _rule.Frame(isOnScreen: false);
        _rule.Frame(isOnScreen: true);
        _rule.Frame(isOnScreen: false);
        _rule.Frame(isOnScreen: true);
        Later(10_000);

        Assert.Equal([true], _asked);
        Assert.True(_rule.AwaitsFrames);
    }

    [Fact]
    public void A_new_code_before_the_window_came_back_starts_over()
    {
        _rule.Shows(WindowPage.Code);
        _rule.Shows(WindowPage.Home);
        DrawFrames();
        _rule.Shows(WindowPage.Code);
        Later(10_000);
        _rule.Shows(WindowPage.Home);
        Later(10_000);

        Assert.Equal([true, true], _asked);
    }

    [Fact]
    public void A_refusal_is_said_only_while_the_secret_shows()
    {
        _windowsAgrees = false;

        _rule.Shows(WindowPage.Code);
        Assert.True(_rule.IsRefused);

        _rule.Shows(WindowPage.Home);
        Assert.False(_rule.IsRefused);
        DrawnAndAWhileLater();
        // Nothing was set, so nothing is taken back.
        Assert.Equal([true], _asked);
    }

    [Fact]
    public void A_refusal_to_let_it_back_in_is_tried_again()
    {
        _rule.Shows(WindowPage.Code);
        _rule.Shows(WindowPage.Home);
        _windowsAgrees = false;
        DrawnAndAWhileLater();
        _windowsAgrees = true;
        Later(250);
        Later(250);

        Assert.Equal([true, false, false], _asked);
    }

    [Fact]
    public void With_mirroring_the_window_never_comes_back()
    {
        _rule.Always = true;

        _rule.Shows(WindowPage.Code);
        _rule.Shows(WindowPage.Home);
        DrawnAndAWhileLater();

        Assert.False(_rule.AwaitsFrames);
        Assert.Equal([true], _asked);
    }

    private void DrawFrames()
    {
        _rule.Frame(isOnScreen: true);
        _rule.Frame(isOnScreen: true);
    }

    private void DrawnAndAWhileLater()
    {
        DrawFrames();
        Later(1_000);
    }

    private void Later(long ms)
    {
        _world.NowMicros += ms * World.Ms;
        _rule.Tick();
    }
}
