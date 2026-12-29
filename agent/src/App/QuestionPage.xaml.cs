using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Umbrapen.App;

/// <summary>Whether a new iPad may use the pen. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class QuestionPage : UserControl
{
    public QuestionPage()
    {
        InitializeComponent();
        Frame.Watch(Warning, place => (DataContext as WindowModel)?.WarningLooked(place));
    }

    /// <summary>Enter must never let a stranger in, whatever had the focus before.</summary>
    public void FocusDeny() => Keyboard.Focus(Deny);

    private void OnAllow(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).Answer(allow: true);

    private void OnDeny(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).Answer(allow: false);
}
