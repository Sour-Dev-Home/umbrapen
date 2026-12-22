namespace Umbrapen.App.Tests;

/// <summary>The order in which the agent's parts are taken apart. No agent is made.</summary>
public sealed class AgentWiringTests
{
    private readonly List<string> _steps = [];

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_last_save_is_waited_for_between_the_pen_and_the_store(bool isSaved)
    {
        TakeApart(() => _steps.Add("pen"), isSaved);

        string[] expected = isSaved
            ? ["pen", "wait", "store"]
            : ["pen", "wait", "store", AgentWiring.MayBeLost];
        Assert.Equal(expected, _steps);
    }

    [Fact]
    public void A_pen_that_fails_to_go_does_not_skip_the_wait()
    {
        Assert.Throws<InvalidOperationException>(
            () => TakeApart(() => throw new InvalidOperationException("The pen broke"), isSaved: false));

        Assert.Equal(["wait", "store", AgentWiring.MayBeLost], _steps);
    }

    private void TakeApart(Action releasePen, bool isSaved) => AgentWiring.TakeApart(
        releasePen,
        () =>
        {
            _steps.Add("wait");
            return isSaved;
        },
        () => _steps.Add("store"), _steps.Add);
}
