using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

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
        if (!IsVisibleOnPage)
            return;
        UpdateLayout();
        BringIntoView(new Rect(0, 0, 1, 1));
    }

    // IsVisible is false too in a page that is only drawn into a picture.
    private bool IsVisibleOnPage => ((WindowModel)DataContext).Page is WindowPage.Home or WindowPage.Devices;

    private void OnSaved(object sender, DataTransferEventArgs e)
    {
        if (SaveLine.Text.Length == 0 || !IsVisibleOnPage)
            return;
        UpdateLayout();
        SaveLine.BringIntoView();
    }

    // A fixed address of Windows' own settings app.
    private void OnNetworkSettings(object sender, RoutedEventArgs e) =>
        Process.Start(new ProcessStartInfo("ms-settings:network-status") { UseShellExecute = true })?.Dispose();
}
