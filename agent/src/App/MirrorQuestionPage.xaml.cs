#if DEBUG
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Umbrapen.App;

/// <summary>The question before an iPad sees the monitor. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class MirrorQuestionPage : UserControl
{
    public MirrorQuestionPage() => InitializeComponent();

    /// <summary>Enter must mean no, whatever had the focus before.</summary>
    public void FocusCancel() => Keyboard.Focus(Cancel);

    /// <summary>How tall the page must be so that what the pen can do is in view, after it was laid out.</summary>
    internal double HeightNeeded => Frame.HeightToShow(Danger);

    // Every question begins the same: at its first words, with the rest closed.
    protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (e.Property != VisibilityProperty || !IsInitialized)
            return;
        More.IsExpanded = false;
        Frame.ScrollToStart();
    }

    private void OnShow(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).AnswerMirroring(show: true);

    private void OnCancel(object sender, RoutedEventArgs e) => ((WindowModel)DataContext).AnswerMirroring(show: false);
}
#endif
