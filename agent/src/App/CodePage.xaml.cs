using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>The pairing code. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class CodePage : UserControl
{
    public CodePage() => InitializeComponent();

    private void OnCancel(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).GoHome();

    // As in Sheet: the keyboard can scroll words that don't fit.
    private void OnScrolled(object sender, ScrollChangedEventArgs e) =>
        WordsScroll.Focusable = WordsScroll.ScrollableHeight > 0;
}
