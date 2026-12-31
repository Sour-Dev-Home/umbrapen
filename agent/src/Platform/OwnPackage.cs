namespace Umbrapen.Platform;

/// <summary>The Windows package that this copy of Umbrapen runs from.</summary>
/// <param name="Name">The name in the package's identity.</param>
/// <param name="IsFromStore">
/// Whether Windows says that the Store signed the package, and this program is one of its files. Only then may the
/// firewall rule be the wider one of a package (F2 in docs/own-network-check.md), and the window's words follow it too.
/// Everything unknown is a no.
/// </param>
public readonly record struct OwnPackage(string Name, bool IsFromStore)
{
    private const int Success = 0; // ERROR_SUCCESS, winerror.h
    private const int Unknown = 0; // PackageOrigin_Unknown, appmodel.h
    private const int Store = 3; // PackageOrigin_Store, appmodel.h. The others are in raw-sources/ms-package-origin-and-path.md
    private const int MaxNameLength = 127; // PACKAGE_FULL_NAME_MAX_LENGTH, minappmodel.h
    private const int MaxFolderLength = 1023; // Our own limit. A longer path is an error of Windows' call, and so a no.
    private const int PartsOfAName = 5; // Name, version, kind of PC, resource and publisher, with _ between them.

    /// <summary>
    /// Asks Windows. Nothing for an ordinary copy, and also when Windows gives no clear answer: <see cref="OwnFolder"/>
    /// tells those two apart.
    /// </summary>
    /// <param name="program">The full path of the program that runs.</param>
    public static OwnPackage? Read(string program)
    {
        var name = new char[MaxNameLength + 1];
        var length = (uint)name.Length;
        var result = NativeMethods.GetCurrentPackageFullName(ref length, name);
        var fullName = TextOf(result, name, length);

        var folder = new char[MaxFolderLength + 1];
        length = (uint)folder.Length;
        result = NativeMethods.GetCurrentPackagePath(ref length, folder);
        return Join(
            program, fullName, TextOf(result, folder, length),
            known => (NativeMethods.GetStagedPackageOrigin(known, out var origin), origin));
    }

    /// <summary>One answer that is missing or failed is enough for a no.</summary>
    /// <param name="fullName">The package's full name, or nothing when Windows named none.</param>
    /// <param name="folder">The package's folder, or nothing when Windows named none.</param>
    /// <param name="askOrigin">Asks where the package of this name comes from: the call's result, and the origin.</param>
    internal static OwnPackage? Join(
        string program, string? fullName, string? folder, Func<string, (int Result, int Origin)> askOrigin)
    {
        if (fullName is null)
            return null;
        var (result, origin) = askOrigin(fullName);
        var isInside = folder is not null && Holds(folder, program);
        return From(fullName, result == Success ? origin : Unknown, isInside);
    }

    /// <param name="fullName">The package's full name.</param>
    /// <param name="origin">What Windows says about where it comes from, or 0 when it doesn't know.</param>
    /// <param name="holdsProgram">Whether the program that runs is in the package's folder.</param>
    internal static OwnPackage? From(string fullName, int origin, bool holdsProgram) =>
        fullName.Split('_') is [{ Length: > 0 } name, ..] and { Length: PartsOfAName }
            ? new OwnPackage(name, origin == Store && holdsProgram)
            : null;

    /// <summary>
    /// Any program can be started with a package's identity (raw-sources/ms-windows-start-as-an-ordinary-user.md), so the
    /// identity alone doesn't say that the Store signed this one.
    /// </summary>
    internal static bool Holds(string folder, string program) =>
        Path.IsPathFullyQualified(folder) && Path.IsPathFullyQualified(program)
        // Path.GetFullPath takes away "..", which could lead out again.
        && Path.GetFullPath(program).StartsWith(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder)) + '\\', StringComparison.OrdinalIgnoreCase);

    /// <summary>What a call of Windows wrote. Its length counts the zero at the end.</summary>
    internal static string? TextOf(int result, char[] text, uint length) =>
        result == Success && length > 1 && length <= text.Length ? new string(text, 0, (int)length - 1) : null;
}
