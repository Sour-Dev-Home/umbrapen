namespace Umbrapen.App;

/// <summary>How many connections were refused because of their sender. Never who it was.</summary>
/// <param name="All">Every one of them.</param>
/// <param name="FromOutside">Those from another network, and not from something on this PC.</param>
internal sealed record RefusedSenders(long All, long FromOutside)
{
    public static RefusedSenders operator +(RefusedSenders one, RefusedSenders other) =>
        new(one.All + other.All, one.FromOutside + other.FromOutside);
}
