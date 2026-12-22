namespace Umbrapen.App;

/// <summary>The parts of <see cref="Agent"/>'s wiring that can be tried without a pen, a port or a window.</summary>
internal static class AgentWiring
{
    public const string MayBeLost =
        "Umbrapen is closing, and the last change to the pen settings may be lost. "
        + "Please check them the next time you open Umbrapen.";

    /// <summary>Shows a notice from the window's thread, later: the window may not be there yet.</summary>
    public static Action<string> Notices(Action<Action> post, Func<WindowModel> window) =>
        notice => post(() => window().Report(notice));

#if DEBUG
    /// <summary>
    /// A notice for a failure of mirroring, which leaves the pen working: apart from the one report of the pen's own.
    /// </summary>
    public static Action<Exception> MirrorFailures(Action<string> tell) => failure => tell(
        $"Mirroring stopped ({failure.GetType().Name}). The pen still works. To try again, quit and start Umbrapen.");
#endif

    /// <summary>
    /// The end of the agent. The wait for the last save comes after the pen is gone, and before the store, which also
    /// keeps a second copy from starting, is let go: that copy would read the old settings.
    /// </summary>
    /// <param name="releasePen">Lifts the pen and takes away everything that could move it.</param>
    /// <param name="finishSaving">Waits a bounded time; false when the last choice isn't in the file.</param>
    /// <param name="releaseStore">Lets go of the list of paired devices.</param>
    /// <param name="tell">Tells the user, without waiting for an answer.</param>
    public static void TakeApart(Action releasePen, Func<bool> finishSaving, Action releaseStore, Action<string> tell)
    {
        try
        {
            releasePen();
        }
        finally
        {
            var isSaved = false;
            try
            {
                isSaved = finishSaving();
            }
            finally
            {
                releaseStore();
                // Last, so that a notice that hangs holds nothing up.
                if (!isSaved)
                    tell(MayBeLost);
            }
        }
    }
}
