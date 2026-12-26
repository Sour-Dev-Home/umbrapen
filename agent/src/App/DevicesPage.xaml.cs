using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>The paired iPads. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class DevicesPage : UserControl
{
    public DevicesPage() => InitializeComponent();

    private WindowModel Model => (WindowModel)DataContext;

    private void OnAdd(object sender, RoutedEventArgs e) => Model.AddDevice();

    private void OnBack(object sender, RoutedEventArgs e) => Model.GoHome();

    private void OnRemove(object sender, RoutedEventArgs e)
    {
        var device = (DeviceRow)((FrameworkElement)sender).DataContext;
        if (!Model.MayRemove(device))
            return;
        var answer = MessageBox.Show(
            Window.GetWindow(this)!,
            $"Remove {device.Name}? It can't control the pen until you pair it again.",
            "Umbrapen",
            MessageBoxButton.YesNo,
            MessageBoxImage.Question,
            MessageBoxResult.No);
        if (answer == MessageBoxResult.Yes)
            Model.Remove(device);
    }
}
