using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>Expired, saving, paired and failed. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class PairingEndPage : UserControl
{
    public PairingEndPage() => InitializeComponent();

    private void OnAdd(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).AddDevice();

    private void OnHome(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).GoHome();
}
