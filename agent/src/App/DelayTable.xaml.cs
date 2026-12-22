using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>The delay table. Its data is a <see cref="DelayModel"/>, inside the window of a development build.</summary>
internal sealed partial class DelayTable : UserControl
{
    public DelayTable() => InitializeComponent();

    private void OnStartAgain(object sender, RoutedEventArgs e) => ((DelayModel)DataContext).StartAgain();

    // Both through the window's model, which keeps the pen from pressing them.
    private void OnSave(object sender, RoutedEventArgs e) => Model?.SaveDelay();

    private void OnOpenFolder(object sender, RoutedEventArgs e) => Model?.OpenDelayFolder();

    private WindowModel? Model => Window.GetWindow(this)?.DataContext as WindowModel;
}
