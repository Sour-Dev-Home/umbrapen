namespace Umbrapen.App.Tests;

/// <summary>The order in which the agent's parts are taken apart. No agent is made.</summary>
public sealed class AgentWiringTests
{
    private readonly List<string> _steps = [];

    [Fact]
    public void The_pen_goes_before_the_store()
    {
        AgentWiring.TakeApart(() => _steps.Add("pen"), () => _steps.Add("store"));

        Assert.Equal(["pen", "store"], _steps);
    }

    [Fact]
    public void A_pen_that_fails_to_go_does_not_keep_the_store()
    {
        Assert.Throws<InvalidOperationException>(() => AgentWiring.TakeApart(
            () => throw new InvalidOperationException("The pen broke"), () => _steps.Add("store")));

        Assert.Equal(["store"], _steps);
    }

    [Fact]
    public void The_pause_key_ends_the_pictures_before_it_waits_for_the_window()
    {
        Action? posted = null;

        AgentWiring.PauseKey(() => _steps.Add("end"), action =>
        {
            _steps.Add("post");
            posted = action;
        }, () => _steps.Add("toggle"))();

        Assert.Equal(["end", "post"], _steps);
        posted!();
        Assert.Equal("toggle", _steps[^1]);
    }
}
