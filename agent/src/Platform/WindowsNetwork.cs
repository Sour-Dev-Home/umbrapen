namespace Umbrapen.Platform;

/// <summary>What Windows says about the network of an adapter.</summary>
/// <param name="Category">Private, public or a domain's.</param>
/// <param name="Id">Its id, or nothing when the adapter is on more than one network.</param>
internal readonly record struct WindowsNetwork(NetworkCategory Category, Guid? Id)
{
    /// <summary>One adapter with two entries: it is private only when both are, and has an id only when it is the same.</summary>
    public WindowsNetwork With(WindowsNetwork other) => new(
        Category == NetworkCategory.Private ? other.Category : Category,
        Id == other.Id ? Id : null);
}
