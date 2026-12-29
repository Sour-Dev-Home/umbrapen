using System.Buffers.Text;
using System.Net;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using Umbrapen.Session.Pairing;

namespace Umbrapen.App;

/// <summary>
/// The program hands out only the finished picture of a code. Here it is drawn as in a release, and its content is kept
/// beside it, as a web address, for the iPad of a test that "scans" it.
/// </summary>
internal static class DrawnCode
{
    private static readonly ConditionalWeakTable<ImageSource, string> Texts = [];

    public static ImageSource Draw(IPEndPoint port, QrSecret secret)
    {
        // Before it is erased.
        byte[] content = [1, .. secret.KeyId, .. secret.Secret];
        var image = CodeImage.DrawForTheApp(port, secret);
        Texts.Add(image, $"http://{port}/#{Base64Url.EncodeToString(content)}");
        return image;
    }

    private static string TextOf(ImageSource image) =>
        Texts.TryGetValue(image, out var text) ? text : throw new InvalidOperationException("Another code.");

    extension(WindowModel window)
    {
        /// <summary>What the shown code holds, or null without one.</summary>
        public string? CodeText => window.Code is { } image ? TextOf(image) : null;
    }

    extension(PairingStart.Ready ready)
    {
        public string Link => TextOf(ready.Code);
    }
}
