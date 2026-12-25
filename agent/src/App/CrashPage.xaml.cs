using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>The message after a crash. Its data is a <see cref="CrashModel"/>.</summary>
internal sealed partial class CrashPage : UserControl
{
    public CrashPage() => InitializeComponent();

    private CrashModel Model => (CrashModel)DataContext;

    private async void OnStartAgain(object sender, RoutedEventArgs e) => await Model.StartAgainAsync();

    private void OnReport(object sender, RoutedEventArgs e) => Model.OpenReport();

    private void OnBack(object sender, RoutedEventArgs e) => Model.CloseReport();
}
