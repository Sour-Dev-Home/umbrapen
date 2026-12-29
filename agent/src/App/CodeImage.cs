using System.Net;
using System.Runtime.ExceptionServices;
using System.Windows.Media;
using Umbrapen.Session.Pairing;

namespace Umbrapen.App;

/// <summary>
/// The pairing code as a finished picture. Its text exists only in here, while it is drawn. The picture itself holds the
/// secret as long as it is in memory, which nothing can shorten.
/// </summary>
internal static class CodeImage
{
#if DEBUG
    /// <summary>For this build's page: a web address, which the app's core reads too (spec-v0 §5).</summary>
    public static ImageSource Draw(IPEndPoint port, QrSecret secret) =>
        OnItsOwnThread(() => QrImage.Draw(PairingLink.Create(new Uri($"http://{port}/"), secret)));
#else
    public static ImageSource Draw(IPEndPoint port, QrSecret secret) => DrawForTheApp(port, secret);
#endif

    /// <summary>The release's code, which only the app reads.</summary>
    /// <exception cref="ArgumentException">The app would refuse the code.</exception>
    internal static ImageSource DrawForTheApp(IPEndPoint port, QrSecret secret) =>
        OnItsOwnThread(() => AppCode.Draw(port.Address, port.Port, secret, QrImage.Draw));

    /// <summary>
    /// Never the window's thread, which waits for this one, and none of .NET's pool: what WPF leaves behind on a thread
    /// would stay there (<see cref="WpfThread"/>).
    /// </summary>
    private static ImageSource OnItsOwnThread(Func<ImageSource> draw)
    {
        ImageSource? image = null;
        ExceptionDispatchInfo? error = null;
        var thread = new Thread(() =>
        {
            try
            {
                image = draw();
            }
            catch (Exception thrown)
            {
                error = ExceptionDispatchInfo.Capture(thrown);
            }
            finally
            {
                WpfThread.End();
            }
        })
        {
            IsBackground = true,
            Name = "code",
        };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        error?.Throw();
        return image!;
    }
}
