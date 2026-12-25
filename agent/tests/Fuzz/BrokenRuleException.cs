namespace Umbrapen.Fuzz;

/// <summary>The code under test did something that the spec doesn't allow.</summary>
internal sealed class BrokenRuleException(string message) : Exception(message);
