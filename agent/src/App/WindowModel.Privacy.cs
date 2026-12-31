using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Umbrapen.App;

/// <summary>
/// What opens outside of the window: the page on Umbrapen's website that says what is stored and sent, in the person's
/// own browser, and Windows' network settings.
/// </summary>
internal sealed partial class WindowModel
{
    /// <summary>The only web address that the program opens. Nothing is added to it.</summary>
    internal const string PrivacyAddress = "https://umbrapen.com/privacy";

    /// <summary>One paragraph, because it is taken away as one.</summary>
    internal const string NoBrowser =
        "Windows couldn't open your browser. You can read the page at umbrapen.com/privacy.";

    // A fixed address of Windows' own settings app.
    private const string NetworkSettings = "ms-settings:network-status";

    private const string BetweenNotices = "\n\n";

    /// <summary>Hands an address to Windows. It does nothing only in tests: none may open a real browser.</summary>
    public Action<ProcessStartInfo> StartOutside { get; init; } = _ => { };

    /// <summary>Opens the page about privacy, only when somebody asks for it.</summary>
    public void OpenPrivacy()
    {
        var isOpen = TryOpen(PrivacyAddress);
        // What an earlier click said is over, and must not be there twice.
        ForgetNoBrowser();
        if (!isOpen)
            Report(NoBrowser);
    }

    /// <summary>
    /// Opens the place in Windows' settings where a network is made private. When that fails, the notice above the
    /// button already says what to do.
    /// </summary>
    public void OpenNetworkSettings() => _ = TryOpen(NetworkSettings);

    private bool TryOpen(string address)
    {
        try
        {
            // Only the shell knows which program is the person's. It can take seconds to start one, and the window waits.
            WhileBusy(() => StartOutside(new ProcessStartInfo(address) { UseShellExecute = true }));
            return true;
        }
        catch (Exception e) when (e is Win32Exception or FileNotFoundException)
        {
            return false;
        }
    }

    private void ForgetNoBrowser()
    {
        if (Notice?.Split(BetweenNotices) is not { } said || Array.IndexOf(said, NoBrowser) < 0)
            return;
        var rest = string.Join(BetweenNotices, said.Where(words => words != NoBrowser));
        Notice = rest.Length > 0 ? rest : null;
    }
}
