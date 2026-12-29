using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>What the user must know. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class NoticePart : UserControl
{
    public NoticePart()
    {
        InitializeComponent();
        DataContextChanged += (_, e) =>
        {
            if (e.OldValue is WindowModel before)
                before.Noticed -= ShowStart;
            if (e.NewValue is WindowModel model)
                model.Noticed += ShowStart;
        };
    }

    // The words around it may be scrolled far down. Only the start: it can be taller than its room.
    private void ShowStart()
    {
        // Not IsVisible, which is false too in a page that is only drawn into a picture.
        if (((WindowModel)DataContext).Page is not (WindowPage.Home or WindowPage.Devices))
            return;
        UpdateLayout();
        BringIntoView(new Rect(0, 0, 1, 1));
    }

    // A fixed address of Windows' own settings app.
    private void OnNetworkSettings(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:network-status") { UseShellExecute = true })?.Dispose();
}
