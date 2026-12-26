using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>The delay table's page. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class MeasurementsPage : UserControl
{
    public MeasurementsPage() => InitializeComponent();

    // Through the window's model, which keeps the pen from pressing it.
    private void OnSave(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).SaveDelay();

    private void OnBack(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).GoHome();
}
