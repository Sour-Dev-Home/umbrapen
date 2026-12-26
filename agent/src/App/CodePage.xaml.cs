using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;

namespace Umbrapen.App;

/// <summary>The pairing code. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class CodePage : UserControl
{
    private const string HowToScan = "Open the Umbrapen app on your iPad, and scan this code inside the app.";
    private const string ScanAnother = "To add another iPad, scan this code.";

#if DEBUG
    // The test page in Safari gets a code that the Camera app opens. A release has neither, and doesn't name it.
    private const string ForTheTestPage = " For the test page, use the Camera app.";
#else
    private const string ForTheTestPage = "";
#endif

    public CodePage()
    {
        InitializeComponent();
        Words.Text = $"{HowToScan} Don't let anyone else scan it, and stop sharing your screen first.{ForTheTestPage}";
        WordsWhenSeen.SetBinding(TextBlock.TextProperty, new Binding(nameof(WindowModel.SeenByOthersText))
        {
            StringFormat = $"{HowToScan} {{0}}{ForTheTestPage}",
        });
        WordsWhenBack.SetBinding(TextBlock.TextProperty, new Binding(nameof(WindowModel.SeenByOthersText))
        {
            StringFormat = $"{ScanAnother} {{0}}",
            TargetNullValue = $"{ScanAnother} Don't let anyone else scan it.",
        });
    }

    /// <summary>Tells a screen reader. A test sets it.</summary>
    internal Action<TextBlock> Announce { get; set; } = PenMessages.Raise;

    // Ends the code, and never the connection.
    private void OnLeave(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).GoHome();

    // The side that shows now begins at its start, and takes the keyboard from the other one.
    private void OnSwitched(object sender, DataTransferEventArgs e)
    {
        var side = (ScrollViewer)sender;
        if (side.Visibility != Visibility.Visible)
            return;
        side.ScrollToTop();
        if (!IsVisible)
            return;
        if ((side == BackSide ? ScanSide : BackSide).IsKeyboardFocused)
        {
            side.Focusable = true;
            Keyboard.Focus(side);
        }

        Announce(side == BackSide ? BackTitle : ScanTitle);
    }

    // They stand first.
    private void OnKeptOutTold(object? sender, EventArgs e) => ScanSide.ScrollToTop();

    // As in Sheet: the keyboard can scroll words that don't fit. Where it already is, it stays.
    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        var side = (ScrollViewer)sender;
        side.Focusable = side.ScrollableHeight > 0 || side.IsKeyboardFocused;
    }
}
