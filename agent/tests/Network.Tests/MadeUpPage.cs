#if DEBUG
namespace Umbrapen.Network.Tests;

/// <summary>A small page in a folder of its own, with files around it that nobody may get.</summary>
internal sealed class MadeUpPage : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("umbrapen-page-").FullName;

    public MadeUpPage()
    {
        Folder = Path.Combine(_root, "dist");
        Directory.CreateDirectory(Path.Combine(Folder, "assets"));
        File.WriteAllText(Path.Combine(_root, "outside.html"), "outside the folder");
        File.WriteAllText(Path.Combine(Folder, "index.html"), "<!doctype html>the page");
        File.WriteAllText(Path.Combine(Folder, "assets", "app.js"), "// script");
        File.WriteAllText(Path.Combine(Folder, "assets", "app.css"), "body{}");
        File.WriteAllText(Path.Combine(Folder, "assets", "app.js.map"), "source map");
    }

    public string Folder { get; }

    /// <summary>What the listener of a development build is given.</summary>
    public PageAnswers Read() => PageAnswers.Read(Folder);

    public void Dispose() => Directory.Delete(_root, recursive: true);
}
#endif
