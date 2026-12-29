using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>
/// Words that come by themselves. A screen reader hears each new text once: when it comes, or, if its page wasn't open
/// then, when it is first seen.
/// </summary>
internal sealed class NewsText : TextBlock
{
    private bool _isUnsaid;

    // Besides what TextBlock does itself, which WPF keeps.
    static NewsText() => TextProperty.OverrideMetadata(
        typeof(NewsText), new FrameworkPropertyMetadata(string.Empty, OnText));

    public NewsText()
    {
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
        IsVisibleChanged += (_, _) => Tell();
    }

    /// <summary>Tells a screen reader. A test sets it.</summary>
    internal Action<TextBlock> Announce { get; set; } = Raise;

    /// <summary>The words are new, and the user can see them now, unless they have scrolled away from them.</summary>
    public event EventHandler? Told;

    // A live region speaks only when it says that it changed.
    internal static void Raise(TextBlock text) => UIElementAutomationPeer.CreatePeerForElement(text)
        ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

    private static void OnText(DependencyObject sender, DependencyPropertyChangedEventArgs e)
    {
        var words = (NewsText)sender;
        words._isUnsaid = e.NewValue is string { Length: > 0 };
        words.Tell();
    }

    private void Tell()
    {
        if (!_isUnsaid || !IsVisible)
            return;
        _isUnsaid = false;
        Announce(this);
        Told?.Invoke(this, EventArgs.Empty);
    }
}
