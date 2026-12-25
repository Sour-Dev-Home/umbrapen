namespace Umbrapen.App;

/// <summary>Does something that may hang or fail while the program can neither wait for it nor do without an end.</summary>
internal static class Bounded
{
    /// <summary>
    /// Runs this on a thread of its own, because the thread pool may be used up. False when it threw, or took longer:
    /// then it may still happen.
    /// </summary>
    public static bool TryRun(Action action, TimeSpan limit)
    {
        var isDone = false;
        var thread = new Thread(() =>
        {
            try
            {
                action();
                Volatile.Write(ref isDone, true);
            }
#pragma warning disable CA1031 // The caller only hears that it didn't work: an exception's text can hold a path.
            catch (Exception)
#pragma warning restore CA1031
            {
            }
        })
        {
            IsBackground = true,
            Name = "bounded",
        };
        thread.Start();
        return thread.Join(limit) && Volatile.Read(ref isDone);
    }
}
