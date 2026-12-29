using System.Text.RegularExpressions;

namespace Umbrapen.Platform.Tests;

/// <summary>
/// Which folder is this copy's own. The answers of Windows are made up, except in one test, and no folder is made or
/// read. A real package is only in the maintainer's trial (docs/store-package-test.md).
/// </summary>
public sealed partial class OwnFolderTests
{
    private const string LocalData = @"X:\made up\Local";
    private const string Ours = "UmbrapenTestOnly_0123456789abc";
    private const string Another = "Another.Program_8wekyb3d8bbwe";
    private static readonly OwnFolder Ordinary = new(@"X:\made up\Local\Umbrapen", null);
    private static readonly OwnFolder Packaged = new($@"X:\made up\Local\Packages\{Ours}\LocalCache\Umbrapen", Ours);

    [Fact]
    public void Without_a_package_it_is_the_usual_folder() =>
        Assert.Equal(Ordinary, OwnFolder.From(OwnFolder.NoPackage, "", LocalData));

    [Fact]
    public void In_a_package_it_is_the_packages_own_folder() =>
        Assert.Equal(Packaged, OwnFolder.From(OwnFolder.Success, Ours, LocalData));

    [Theory]
    [InlineData(5)] // ERROR_ACCESS_DENIED
    [InlineData(87)] // ERROR_INVALID_PARAMETER
    [InlineData(122)] // ERROR_INSUFFICIENT_BUFFER
    [InlineData(15699)]
    [InlineData(15701)]
    [InlineData(-1)]
    public void Any_other_answer_of_Windows_gives_no_folder(int result)
    {
        Assert.Null(OwnFolder.From(result, "", LocalData));
        // A name beside an error counts no more.
        Assert.Null(OwnFolder.From(result, Ours, LocalData));
    }

    [Theory]
    [InlineData("")]
    [InlineData("Umbrapen")]
    [InlineData("_0123456789abc")] // No name.
    [InlineData("ab_0123456789abc")] // A name has 3 to 50 characters.
    [InlineData("a23456789012345678901234567890123456789012345678901_0123456789abc")]
    [InlineData("Umbrapen_0123456789ab")] // The publisher's code has 13.
    [InlineData("Umbrapen_0123456789abcd")]
    [InlineData("Umbrapen_0123456789ABC")] // Small letters only.
    [InlineData("Umbrapen_0123456789abi")] // No i, l, o or u.
    [InlineData("Umbrapen_0123456789abl")]
    [InlineData("Umbrapen_0123456789abo")]
    [InlineData("Umbrapen_0123456789abu")]
    [InlineData("Umbra_pen_0123456789abc")]
    [InlineData("Umbrapen_1.0.0.0_x64__0123456789abc")] // A full name.
    [InlineData("..\\Umbrapen_0123456789abc")]
    [InlineData("../Umbrapen_0123456789abc")]
    [InlineData("..._0123456789abc")]
    [InlineData(".Umbrapen_0123456789abc")]
    [InlineData("Umbrapen._0123456789abc")]
    [InlineData("C:Umbrapen_0123456789abc")]
    [InlineData("Umbra pen_0123456789abc")]
    [InlineData("Umbrap\u00e9n_0123456789abc")]
    [InlineData("Umbrapen_012345678\u0669abc")] // A digit, but not one of ours.
    [InlineData("Umbrapen_0123456789abc\n")]
    [InlineData("Umbrapen_0123456789abc\0")]
    [InlineData("Umbrapen_0123456789abc\\..")]
    [InlineData("Umbrapen_0123456789abc ")]
    public void A_name_that_isnt_a_family_name_gives_no_folder(string family)
    {
        Assert.False(OwnFolder.IsFamily(family));
        Assert.Null(OwnFolder.From(OwnFolder.Success, family, LocalData));
        Assert.Null(OwnFolder.OfCrashed(Ordinary, family, LocalData));
    }

    [Theory]
    [InlineData(Ours)]
    [InlineData(Another)]
    [InlineData("a-1_0123456789abc")]
    [InlineData("a2345678901234567890123456789012345678901234567890_hjkmnpqrstvwx")]
    public void Real_forms_are_family_names(string family) => Assert.True(OwnFolder.IsFamily(family));

    [Theory]
    [InlineData("")] // What .NET says when Windows knows no such folder.
    [InlineData("Local")]
    [InlineData(@"\Local")]
    public void Without_the_users_own_place_there_is_no_folder(string localData)
    {
        Assert.Null(OwnFolder.From(OwnFolder.NoPackage, "", localData));
        Assert.Null(OwnFolder.From(OwnFolder.Success, Ours, localData));
        Assert.Null(OwnFolder.OfCrashed(Ordinary, Ours, localData));
    }

    [Fact]
    public void The_message_finds_the_folder_of_the_copy_that_crashed()
    {
        // Windows kept it in the package.
        Assert.Equal(Packaged, OwnFolder.OfCrashed(Packaged, Ours, LocalData));
        // Windows started it outside.
        Assert.Equal(Packaged, OwnFolder.OfCrashed(Ordinary, Ours, LocalData));
        Assert.Equal(Ordinary, OwnFolder.OfCrashed(Ordinary, null, LocalData));
    }

    [Fact]
    public void The_message_never_looks_out_of_its_own_package_and_guesses_nothing()
    {
        Assert.Null(OwnFolder.OfCrashed(Packaged, Another, LocalData));
        Assert.Equal(Packaged, OwnFolder.OfCrashed(Packaged, null, LocalData));
        Assert.Null(OwnFolder.OfCrashed(null, null, LocalData));
        Assert.Null(OwnFolder.OfCrashed(null, Ours, LocalData));
    }

    /// <summary>Real Windows. Only the answer is looked at, never the folder.</summary>
    [Fact]
    public void This_test_program_runs_from_no_package()
    {
        var folder = OwnFolder.Read();

        Assert.NotNull(folder);
        Assert.Null(folder.Family);
    }

    /// <summary>
    /// A second place that works a folder out would sooner or later write a package's files where uninstalling leaves
    /// them. The search is for text on one line: it misses a path put together from parts, and <c>new("name")</c>.
    /// </summary>
    [Fact]
    public void Nobody_else_works_out_a_folder()
    {
        var found = Sources()
            .SelectMany(file => File.ReadLines(file)
                .Where(line => AnyFolder().IsMatch(line))
                .Select(line => $"{Path.GetFileName(file)}: {line.Trim()}"))
            .Order(StringComparer.Ordinal);

        // Whole lines, so that no file is free to do more. That the search finds them is its control.
        Assert.Equal(
            [
                // The page that is served, which is only read.
                "ConnectionParts.cs: var page = PageAnswers.Read(Path.Combine(AppContext.BaseDirectory, \"page\"));",
                // A rule's path, which is only compared.
                "Firewall.cs: var expanded = Environment.ExpandEnvironmentVariables(path);",
                "OwnFolder.cs: private static string LocalData() => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);",
            ],
            found);
    }

    [Theory]
    [InlineData("Environment.GetFolderPath(folder)")]
    [InlineData("Environment.SpecialFolder.LocalApplicationData")]
    [InlineData("Path.GetTempPath()")]
    [InlineData("Path.GetTempFileName()")]
    [InlineData("Directory.CreateTempSubdirectory()")]
    [InlineData("Environment.GetEnvironmentVariable(\"TEMP\")")]
    [InlineData("Environment.GetEnvironmentVariables()")]
    [InlineData("Environment.ExpandEnvironmentVariables(\"%TEMP%\")")]
    [InlineData("SHGetKnownFolderPath(id)")]
    [InlineData("ApplicationData.Current.LocalFolder")]
    [InlineData("IsolatedStorageFile.GetUserStoreForAssembly()")]
    [InlineData(@"Path.Combine(home, ""AppData"")")]
    [InlineData("AppContext.BaseDirectory")]
    [InlineData("AppDomain.CurrentDomain.BaseDirectory")]
    [InlineData("Environment.CurrentDirectory")]
    [InlineData("Directory.GetCurrentDirectory()")]
    [InlineData(@"var folder = ""C:\\Umbrapen"";")]
    [InlineData(@"var folder = @""d:\Umbrapen"";")]
    [InlineData(@"var folder = ""C:/Umbrapen"";")]
    [InlineData(@"File.WriteAllText(""notes.txt"", text)")]
    [InlineData(@"File.AppendAllText($""{name}.txt"", text)")]
    [InlineData(@"Directory.CreateDirectory(@""notes"")")]
    [InlineData(@"new FileStream(""notes.txt"", FileMode.Create)")]
    [InlineData(@"new StreamWriter(""notes.txt"")")]
    [InlineData(@"new FileInfo(""notes.txt"")")]
    public void The_search_finds_each_way(string code) => Assert.Matches(AnyFolder(), code);

    private static IEnumerable<string> Sources()
    {
        var at = new DirectoryInfo(AppContext.BaseDirectory);
        while (at is not null && !File.Exists(Path.Combine(at.FullName, "Umbrapen.slnx")))
            at = at.Parent;
        Assert.NotNull(at);
        var obj = $"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}";
        return Directory.EnumerateFiles(Path.Combine(at.FullName, "src"), "*.cs", SearchOption.AllDirectories)
            .Where(file => !file.Contains(obj, StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(
        "GetFolderPath|SpecialFolder|GetTempPath|GetTempFile|CreateTemp|EnvironmentVariable|KnownFolder|AppData|ApplicationData|IsolatedStorage"
        + "|BaseDirectory|CurrentDirectory"
        + @"|""[a-z]:[\\/]" // A drive.
        + @"|\b(File\.\w+|Directory\.\w+|new (FileStream|StreamWriter|FileInfo|DirectoryInfo))\([$@]*""", // A fixed name.
        RegexOptions.IgnoreCase)]
    private static partial Regex AnyFolder();
}
