using System.Diagnostics;
using Umbrapen.Core;

namespace Umbrapen.App;

/// <summary>In which of five parts of the program an error happened. Nothing else of the error is kept.</summary>
internal static class CrashPlace
{
    private const string Own = "Umbrapen.";

    // Mirroring's classes stand beside the others in the same namespaces.
    private static readonly string[] OfPictures = ["Mirror", "Picture", "ScreenPictures", "MadeUpPictures", "Backdrop"];

    /// <param name="error">The error, or null when it wasn't one of .NET's.</param>
    /// <param name="isWindow">Whether it happened on the window's thread.</param>
    public static LogEvent Of(Exception? error, bool isWindow)
    {
        if (isWindow)
            return LogEvent.CrashedWindow;
        // The innermost of our own classes on the way.
        foreach (var frame in error is null ? [] : new StackTrace(error.GetBaseException(), false).GetFrames())
        {
            var type = frame.GetMethod()?.DeclaringType;
            // What the compiler makes of a lambda or an async method lies in the class that it belongs to.
            while (type?.DeclaringType is { } outer)
                type = outer;
            if (type?.Namespace?.StartsWith(Own, StringComparison.Ordinal) == true)
                return Of(type.Namespace, type.Name);
        }

        return LogEvent.CrashedOther;
    }

    internal static LogEvent Of(string space, string name)
    {
        if (space is "Umbrapen.Core.Pictures" or "Umbrapen.Platform.Capture"
            || OfPictures.Any(start => name.StartsWith(start, StringComparison.Ordinal)))
        {
            return LogEvent.CrashedPicture;
        }

        // First, because the pen's connection has "Pen" in its name too.
        if (space is "Umbrapen.Network")
            return LogEvent.CrashedNetwork;
        if (space is "Umbrapen.Injection" or "Umbrapen.Core.Pen" || name.StartsWith("Pen", StringComparison.Ordinal))
            return LogEvent.CrashedPen;
        return space is "Umbrapen.Core.Protocol"
            || space.StartsWith("Umbrapen.Session", StringComparison.Ordinal)
            || name.StartsWith("Connection", StringComparison.Ordinal)
                ? LogEvent.CrashedNetwork
                : LogEvent.CrashedOther;
    }
}
