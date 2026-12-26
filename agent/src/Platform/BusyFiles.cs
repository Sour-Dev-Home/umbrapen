namespace Umbrapen.Platform;

/// <summary>
/// Replaces files that another program, such as a virus scanner or a backup, may have open for a moment. Windows refuses
/// the change then, and a pairing or a setting would be lost for nothing.
/// </summary>
internal static class BusyFiles
{
    /// <summary>In milliseconds. A tenth of a second in all, because a new pairing waits for it.</summary>
    private static readonly int[] Waits = [10, 20, 30, 40];

    /// <summary>Puts <paramref name="next"/> in the place of <paramref name="path"/>.</summary>
    /// <exception cref="IOException">It is still in use, or can't be changed.</exception>
    /// <exception cref="UnauthorizedAccessException">The same, as Windows also says it.</exception>
    public static void Replace(string next, string path, Action<int>? wait = null)
    {
        foreach (var milliseconds in Waits)
        {
            try
            {
                File.Move(next, path, overwrite: true);
                return;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                (wait ?? Thread.Sleep)(milliseconds);
            }
        }

        File.Move(next, path, overwrite: true);
    }
}
