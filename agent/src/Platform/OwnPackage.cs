namespace Umbrapen.Platform;

/// <summary>The Windows package that this copy of Umbrapen runs from.</summary>
/// <param name="Name">The name in the package's identity.</param>
/// <param name="IsFromStore">For the words in the window only. No firewall rule counts because of it.</param>
public readonly record struct OwnPackage(string Name, bool IsFromStore)
{
    private const int Success = 0; // ERROR_SUCCESS, winerror.h
    private const int Store = 3; // PackageOrigin_Store, appmodel.h
    private const int MaxNameLength = 127; // PACKAGE_FULL_NAME_MAX_LENGTH, minappmodel.h
    private const int PartsOfAName = 5; // Name, version, kind of PC, resource and publisher, with _ between them.

    /// <summary>
    /// Asks Windows. Nothing for an ordinary copy, and also when Windows gives no clear answer: <see cref="OwnFolder"/>
    /// tells those two apart.
    /// </summary>
    public static OwnPackage? Read()
    {
        var name = new char[MaxNameLength + 1];
        var length = (uint)name.Length;
        if (NativeMethods.GetCurrentPackageFullName(ref length, name) != Success)
            return null;

        // The length counts the zero at the end.
        var fullName = new string(name, 0, (int)length - 1);
        var result = NativeMethods.GetStagedPackageOrigin(fullName, out var origin);
        return From(fullName, result == Success ? origin : 0);
    }

    /// <param name="fullName">The package's full name.</param>
    /// <param name="origin">What Windows says about where it comes from, or 0 when it doesn't know.</param>
    internal static OwnPackage? From(string fullName, int origin) =>
        fullName.Split('_') is [{ Length: > 0 } name, ..] and { Length: PartsOfAName }
            ? new OwnPackage(name, origin == Store)
            : null;
}
