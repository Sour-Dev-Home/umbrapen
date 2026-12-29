using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Umbrapen.App;

/// <summary>The question before an iPad sees the monitor. Its data is the <see cref="WindowModel"/>.</summary>
internal sealed partial class MirrorQuestionPage : UserControl
{
    public MirrorQuestionPage()
    {
        InitializeComponent();
        Frame.Watch(Danger, place => (DataContext as WindowModel)?.WarningLooked(place));
#if DEBUG
        // True of the test page in Safari only, which a release doesn't have.
        var facts = (Panel)More.Parent;
        facts.Children.Insert(facts.Children.IndexOf(More), new TextBlock
        {
            Text = "This test page isn't protected against someone who tampers with your network. They could see everything and control this PC too.",
            Style = (Style)FindResource("Fact"),
        });
#endif
    }

    /// <summary>Enter must mean no, whatever had the focus before.</summary>
    public void FocusCancel() => Keyboard.Focus(Cancel);

    /// <summary>How tall the page must be so that what the pen can do is in view, after it was laid out.</summary>
    internal double HeightNeeded => Frame.HeightToShow(Danger);

    // Every question begins the same: at its first words, with the rest closed. Also without a window, as in the tests.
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
