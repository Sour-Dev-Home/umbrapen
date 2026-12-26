using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;

namespace Umbrapen.App;

/// <summary>Why the pen page refused something, and how saving went. Its data is a <see cref="PenModel"/>.</summary>
internal sealed partial class PenMessages : UserControl
{
    public PenMessages() => InitializeComponent();

    /// <summary>Tells a screen reader. A test sets it.</summary>
    internal Action<TextBlock> Announce { get; set; } = Raise;

    // Three pages have these messages, and only the one that is open speaks.
    private void OnSaid(object sender, DataTransferEventArgs e)
    {
        if (IsVisible)
            Announce((TextBlock)sender);
    }

    // A live region speaks only when it says that it changed.
    internal static void Raise(TextBlock text) => UIElementAutomationPeer.CreatePeerForElement(text)
        ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
}
