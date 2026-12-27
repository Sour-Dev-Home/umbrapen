namespace Umbrapen.Day.Tests;

/// <summary>A rule doesn't hold.</summary>
internal sealed class BrokenRuleException(Rule rule, string detail)
    : Exception($"{rule.Name}: {detail}\nFrom: {rule.Source}")
{
    public Rule Rule => rule;
}

/// <summary>
/// Remembers the first broken rule, because the program catches some exceptions itself, and how often each rule was
/// really put to the test.
/// </summary>
internal sealed class Judge
{
    private readonly Dictionary<string, int> _tested = [];
    private BrokenRuleException? _broken;

    public IReadOnlyDictionary<string, int> Tested => _tested;

    /// <summary>Something that could break the rule happened, and didn't.</summary>
    public void Saw(Rule rule) => _tested[rule.Name] = _tested.GetValueOrDefault(rule.Name) + 1;

    /// <summary>The same, asked at that moment.</summary>
    public void Test(Rule rule, bool holds, string detail)
    {
        Saw(rule);
        Require(rule, holds, detail);
    }

    /// <summary>For what is asked all the time, mostly when nothing could break it.</summary>
    public void Require(Rule rule, bool holds, string detail)
    {
        if (!holds)
            Broke(rule, detail);
    }

    public void Broke(Rule rule, string detail) => _broken ??= new BrokenRuleException(rule, detail);

    /// <summary>Asked often, outside everything that could catch it.</summary>
    public void Rule()
    {
        if (_broken is not null)
            throw _broken;
    }
}
