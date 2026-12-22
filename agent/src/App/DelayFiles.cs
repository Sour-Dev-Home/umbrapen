using System.IO;
using System.Text;

namespace Umbrapen.App;

/// <summary>
/// The app's own fixed folder for the delay figures. Nobody chooses a place or a name, so a click can't reach any other
/// file.
/// </summary>
internal sealed class DelayFiles(string folder, TimeProvider time, Action<string> show)
{
    // Far more saves than anyone can click in one second.
    private const int MaxSameSecond = 100;

    public DateTime Now => time.GetLocalNow().DateTime;

    /// <summary>Writes a new file, named after the time, and returns its name. Never replaces one.</summary>
    public string Save(string text, DateTime now)
    {
        Directory.CreateDirectory(folder);
        for (var number = 1; ; number++)
        {
            var again = number == 1 ? "" : FormattableString.Invariant($"-{number}");
            var name = FormattableString.Invariant($"delay-{now:yyyyMMdd-HHmmss}{again}.txt");
            var path = Path.Combine(folder, name);
            FileStream file;
            try
            {
                file = new FileStream(path, FileMode.CreateNew);
            }
            catch (IOException) when (number < MaxSameSecond && File.Exists(path))
            {
                continue;
            }

            using (file)
                file.Write(Encoding.UTF8.GetBytes(text));
            return name;
        }
    }

    public void Show()
    {
        Directory.CreateDirectory(folder);
        // With a separator at the end, so that Windows can only take it for a folder.
        show(folder + Path.DirectorySeparatorChar);
    }
}
