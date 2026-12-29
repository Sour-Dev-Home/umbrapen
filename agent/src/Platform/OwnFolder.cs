using System.Text.RegularExpressions;

namespace Umbrapen.Platform;

/// <summary>
/// The one folder where this copy keeps everything. An ordinary copy uses Umbrapen's folder in local application data. A
/// copy that runs from a Windows package uses the package's own folder, which goes away with the package. Neither ever
/// looks into the other's (ADR 0020). Nothing else in the program may work out such a path.
/// </summary>
/// <param name="Place">The folder's full path. It may not exist yet.</param>
/// <param name="Family">The package's family name, or null for an ordinary copy.</param>
public sealed partial record OwnFolder(string Place, string? Family)
{
    // All in docs/raw-sources/ms-package-family-name-local-findings.md.
    internal const int Success = 0; // ERROR_SUCCESS, winerror.h
    public const int NoPackage = 15700; // APPMODEL_ERROR_NO_PACKAGE, winerror.h
    private const int MaxFamilyLength = 64; // PACKAGE_FAMILY_NAME_MAX_LENGTH, minappmodel.h

    /// <summary>
    /// Asks Windows, and makes no folder. Null when Windows gives no clear answer: then nothing may be written, because
    /// the keys could end up where uninstalling leaves them.
    /// </summary>
    public static OwnFolder? Read()
    {
        var family = new char[MaxFamilyLength + 1];
        var length = (uint)family.Length;
        var result = NativeMethods.GetCurrentPackageFamilyName(ref length, family);
        // The length counts the zero at the end.
        var isName = result == Success && length > 0 && length <= family.Length;
        return From(result, isName ? new string(family, 0, (int)length - 1) : "", LocalData());
    }

    /// <summary>
    /// The folder of the copy that crashed, for the copy that shows the message. Windows may run that one outside the
    /// package, so it is told the family. Null when it isn't clear.
    /// </summary>
    /// <param name="own">What <see cref="Read"/> says about the copy that shows the message.</param>
    /// <param name="family">The family it was told, or null. Any program of the user can say one.</param>
    public static OwnFolder? OfCrashed(OwnFolder? own, string? family) => OfCrashed(own, family, LocalData());

    /// <summary>Whether it is written like a package's family name, and so can be one part of a path.</summary>
    public static bool IsFamily(string text) => FamilyName().IsMatch(text);

    /// <param name="result">What <c>GetCurrentPackageFamilyName</c> returned.</param>
    /// <param name="family">The name it gave. It counts only when it succeeded.</param>
    /// <param name="localData">The user's local application data, or nothing when Windows doesn't say.</param>
    internal static OwnFolder? From(int result, string family, string localData) => result switch
    {
        // .NET gives an empty text when Windows knows no such folder, and the rest would be a path of somewhere else.
        _ when !Path.IsPathFullyQualified(localData) => null,
        NoPackage => new OwnFolder(Path.Combine(localData, "Umbrapen"), null),
        // Not LocalState, which Windows backs up to the cloud (docs/raw-sources/ms-package-data-folders.md): the log would
        // leave the PC, and an old list that comes back would let removed iPads in.
        Success when IsFamily(family) =>
            new OwnFolder(Path.Combine(localData, "Packages", family, "LocalCache", "Umbrapen"), family),
        _ => null,
    };

    internal static OwnFolder? OfCrashed(OwnFolder? own, string? family, string localData)
    {
        if (own is null || family is null || family == own.Family)
            return own;
        // Only a copy outside any package may be told where to look.
        return own.Family is null ? From(Success, family, localData) : null;
    }

    private static string LocalData() => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);

    // Stricter than Windows may be: a name begins with a letter or a digit and doesn't end with a point.
    [GeneratedRegex(@"\A[A-Za-z0-9][A-Za-z0-9.-]{1,48}[A-Za-z0-9-]_[0-9a-hjkmnp-tv-z]{13}\z", RegexOptions.CultureInvariant)]
    private static partial Regex FamilyName();
}
