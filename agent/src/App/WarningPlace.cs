namespace Umbrapen.App;

/// <summary>Where the last line of a question's warning is, in the part of the page that scrolls.</summary>
internal enum WarningPlace
{
    /// <summary>Nobody has looked yet.</summary>
    Unknown,

    /// <summary>Whole or in part below what shows.</summary>
    Below,

    /// <summary>All of it shows.</summary>
    InView,

    /// <summary>Whole or in part above what shows: somebody scrolled past it.</summary>
    Above,
}
