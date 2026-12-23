#if DEBUG
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>The button and the question of mirroring (ADR 0016), in development builds with the start option.</summary>
internal sealed partial class MainWindow
{
    private MirrorQuestionPage? _mirrorPage;

    // A question may have been behind another program since it appeared: the two seconds begin again, and so does the
    // focus on Cancel.
    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        if (_model.Page != WindowPage.MirrorQuestion)
            return;
        _model.Reappeared();
        FocusDeny();
    }

    partial void AddMirroring()
    {
        if (!_model.OffersMirroring)
            return;
        // From its first moment on the screen, and once more before each question, which needs the answer. A run that
        // offers mirroring never lets the window back in.
        _model.Captures.Always = true;
        SourceInitialized += (_, _) => _ = KeepOut(keepOut: true);
        // No handle made here: a question in a window that was never shown is one nobody sees.
        _model.KeepsOutOfCaptures =
            () => CaptureShield.TrySet(new WindowInteropHelper(this).Handle, keepOut: true);
        _mirrorPage = new MirrorQuestionPage();
        Root.Children.Add(_mirrorPage);
        var ask = new Button
        {
            Content = "Show the main monitor on the iPad",
            HorizontalAlignment = HorizontalAlignment.Stretch,
            Margin = (Thickness)FindResource("GapBelow"),
        };
        ask.SetBinding(IsEnabledProperty, new Binding(nameof(WindowModel.CanAskToMirror)));
        ask.Click += (_, _) => _model.AskToMirror();
        HomeExtra.Children.Add(ask);
        _model.MirroringStarted += StepAside;
    }

    partial void FocusCancel()
    {
        if (_model.Page == WindowPage.MirrorQuestion)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _mirrorPage?.FocusCancel());
    }
}
#endif
