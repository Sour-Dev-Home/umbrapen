using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>The message after a crash. Its data is a <see cref="CrashModel"/>.</summary>
internal sealed partial class CrashPage : UserControl
{
    public CrashPage()
    {
        Look.Follow(this);
        InitializeComponent();
    }

    private CrashModel Model => (CrashModel)DataContext;

    /// <summary>Gives the title bar the page's colour.</summary>
    public void ColourCaptionOf(Window window) => CaptionColour.Follow(window, Ground);

    private async void OnStartAgain(object sender, RoutedEventArgs e) => await Model.StartAgainAsync();

    private void OnReport(object sender, RoutedEventArgs e) => Model.OpenReport();
}
