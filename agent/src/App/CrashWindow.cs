using System.ComponentModel;
using System.Windows;

namespace Umbrapen.App;

/// <summary>The window of the message after a crash. No test opens it.</summary>
internal sealed class CrashWindow : Window
{
    private const double PageWidth = 400;
    private const double ReportHeight = 600;

    public CrashWindow(CrashModel model)
    {
        Title = "Umbrapen";
        Width = PageWidth;
        ResizeMode = ResizeMode.CanMinimize;
        SizeToContent = SizeToContent.Height;
        // With large text the words scroll, instead of the buttons leaving the screen.
        MaxHeight = SystemParameters.WorkArea.Height;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        var page = new CrashPage { DataContext = model };
        Content = page;
        page.ColourCaptionOf(this);
        model.PropertyChanged += (_, e) => Fit(e, model.IsReporting);
        model.Started += Close;
    }

    /// <summary>Shows it above the drawing program, also when Windows doesn't let it take the keyboard.</summary>
    public void Open()
    {
        Show();
        Activate();
        Topmost = true;
        Topmost = false;
    }

    // The report needs a height of its own, because it scrolls.
    private void Fit(PropertyChangedEventArgs change, bool isReporting)
    {
        if (change.PropertyName != nameof(CrashModel.IsReporting))
            return;
        SizeToContent = isReporting ? SizeToContent.Manual : SizeToContent.Height;
        if (!isReporting)
            return;
        var room = SystemParameters.WorkArea;
        Height = Math.Min(ReportHeight, room.Height);
        // It grew downwards, and its end must stay on the screen.
        Top = Math.Max(room.Top, Math.Min(Top, room.Bottom - Height));
    }
}
