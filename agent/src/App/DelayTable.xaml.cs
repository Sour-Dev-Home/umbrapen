using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>The delay table. Its data is a <see cref="DelayModel"/>, inside the window of a development build.</summary>
internal sealed partial class DelayTable : UserControl
{
    public DelayTable() => InitializeComponent();

    private void OnStartAgain(object sender, RoutedEventArgs e) => ((DelayModel)DataContext).StartAgain();

    // Through the window's model, which keeps the pen from pressing it.
    private void OnOpenFolder(object sender, RoutedEventArgs e) =>
        (Window.GetWindow(this)?.DataContext as WindowModel)?.OpenDelayFolder();
}
