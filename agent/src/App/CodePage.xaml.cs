using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

namespace Umbrapen.App;

/// <summary>The pairing code. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class CodePage : UserControl
{
    private const string HowToScan = "Open the Umbrapen app on your iPad, and scan this code inside the app.";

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
    }

    private void OnCancel(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).GoHome();

    // As in Sheet: the keyboard can scroll words that don't fit.
    private void OnScrolled(object sender, ScrollChangedEventArgs e) =>
        WordsScroll.Focusable = WordsScroll.ScrollableHeight > 0;
}
