using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>
/// The button and the question of mirroring (ADR 0016): in a release always, unless crash reports would hold the memory, in
/// a development build with the start option.
/// </summary>
internal sealed partial class MainWindow
{
    private MirrorQuestionPage? _mirrorPage;

    // Where the window was before the question made it taller, or null.
    private (double Top, double Height, double GrownTop)? _usual;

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

    private void AddMirroring()
    {
        if (!_model.OffersMirroring)
            return;
        _mirrorPage = new MirrorQuestionPage();
        Root.Children.Add(_mirrorPage);
        var ask = new Button { Content = "Show my screen on it", Style = (Style)FindResource("FieldButton") };
        ask.SetBinding(IsEnabledProperty, new Binding(nameof(WindowModel.CanAskToMirror)));
        ask.SetBinding(VisibilityProperty, new Binding(nameof(WindowModel.Home))
        {
            Converter = (IValueConverter)FindResource("ShownIn"),
            ConverterParameter = nameof(HomeState.Connected),
        });
        ask.Click += (_, _) => _model.AskToMirror();
        // The filled button beside a connected iPad, in the place of Pause.
        Round.SetIsMain(ask, true);
        HomePart.Buttons.Children.Insert(0, ask);
        Round.SetIsMain(HomePart.Pause, false);
    }

    // With large text or a long name, what the pen can do would be out of view while "Show my screen" is in reach.
    private void FitQuestion()
    {
        if (_model.Page != WindowPage.MirrorQuestion)
        {
            GrowBack();
            return;
        }

        // After the question has its words, and before it is drawn. A maximised window has no more room to give.
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            if (_model.Page != WindowPage.MirrorQuestion || !IsOnScreen || WindowState != WindowState.Normal)
                return;
            UpdateLayout();
            GrowBy(_mirrorPage!.HeightNeeded - _mirrorPage.ActualHeight, RoomAroundIt());
        });
    }

    // Of the monitor that the window is on, without the taskbar. Windows says it in pixels.
    private Rect RoomAroundIt()
    {
        var area = System.Windows.Forms.Screen.FromHandle(new WindowInteropHelper(this).Handle).WorkingArea;
        var scale = VisualTreeHelper.GetDpi(this);
        return new Rect(
            area.X / scale.DpiScaleX, area.Y / scale.DpiScaleY, area.Width / scale.DpiScaleX, area.Height / scale.DpiScaleY);
    }

    /// <summary>Makes the window this much taller, as far as the screen goes, until <see cref="GrowBack"/>.</summary>
    internal void GrowBy(double missing, Rect room)
    {
        if (missing <= 0 || _usual is not null)
            return;
        var usual = (Top, Height);
        Height = Math.Max(Height, Math.Min(Height + missing, room.Height));
        Top = Math.Max(room.Top, Math.Min(Top, room.Bottom - Height));
        _usual = (usual.Top, usual.Height, Top);
    }

    internal void GrowBack()
    {
        if (_usual is not { } usual)
            return;
        _usual = null;
        Height = usual.Height;
        // Unless the user moved it. Windows rounds the place to whole pixels.
        if (Math.Abs(Top - usual.GrownTop) < 1)
            Top = usual.Top;
    }

    private void FocusCancel()
    {
        if (_model.Page == WindowPage.MirrorQuestion)
            Dispatcher.BeginInvoke(DispatcherPriority.Input, () => _mirrorPage?.FocusCancel());
    }
}
