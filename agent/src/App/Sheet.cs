using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace Umbrapen.App;

/// <summary>
/// A page's frame: a pencil or free room at the top, the words at the lower left, the buttons below them, and maybe rows
/// at the end. In a small window the words and the rows scroll, and the buttons stay. Its template is in Parts.xaml.
/// </summary>
[TemplatePart(Name = WordsPart, Type = typeof(ScrollViewer))]
[TemplatePart(Name = FootPart, Type = typeof(ScrollViewer))]
internal sealed class Sheet : ContentControl
{
    public static readonly DependencyProperty FootProperty = DependencyProperty.Register(
        nameof(Foot), typeof(object), typeof(Sheet));

    public static readonly DependencyProperty RowsProperty = DependencyProperty.Register(
        nameof(Rows), typeof(object), typeof(Sheet));

    public static readonly DependencyProperty HasRowsProperty = DependencyProperty.Register(
        nameof(HasRows), typeof(bool), typeof(Sheet), new PropertyMetadata(true));

    public static readonly DependencyProperty PoseProperty = DependencyProperty.Register(
        nameof(Pose), typeof(PencilPose), typeof(Sheet));

    public static readonly DependencyProperty IsPausedProperty = DependencyProperty.Register(
        nameof(IsPaused), typeof(bool), typeof(Sheet));

    private const string WordsPart = "PART_Words";
    private const string FootPart = "PART_Foot";

    // Of a line's height, more than any font that Umbrapen brings or names needs for it.
    private const double LineSpacing = 1.4;

    // The warning whose end must be seen, and who hears where that is.
    private TextBlock? _warning;
    private Action<WarningPlace>? _looked;
    private ScrollViewer? _words;
    private WarningPlace _place;

    // Opened again, and not back at its first words yet.
    private bool _isOpening;

    private bool _isLooking;

    /// <summary>The buttons, which stay when the words scroll.</summary>
    public object? Foot { get => GetValue(FootProperty); set => SetValue(FootProperty, value); }

    /// <summary>What stands on paper at the page's end, or nothing.</summary>
    public object? Rows { get => GetValue(RowsProperty); set => SetValue(RowsProperty, value); }

    /// <summary>False hides the rows.</summary>
    public bool HasRows { get => (bool)GetValue(HasRowsProperty); set => SetValue(HasRowsProperty, value); }

    public PencilPose Pose { get => (PencilPose)GetValue(PoseProperty); set => SetValue(PoseProperty, value); }

    /// <summary>Whether the pencil has its paused colours.</summary>
    public bool IsPaused { get => (bool)GetValue(IsPausedProperty); set => SetValue(IsPausedProperty, value); }

    public override void OnApplyTemplate()
    {
        base.OnApplyTemplate();
        foreach (var name in new[] { WordsPart, FootPart, "PART_Rows" })
        {
            // The keyboard can scroll what doesn't fit, and stops nowhere else for nothing.
            if (GetTemplateChild(name) is ScrollViewer part)
                part.ScrollChanged += (_, _) => part.Focusable = part.ScrollableHeight > 0;
        }

        _words = GetTemplateChild(WordsPart) as ScrollViewer;
        if (_warning is null || _words is null)
            return;
        // A finger can drag the words too, not only the bar, and Tab gets there while they can scroll.
        _words.PanningMode = PanningMode.VerticalOnly;
        _words.IsTabStop = true;
    }

    /// <summary>
    /// Says after each change of the page where the end of this warning is. Every opening begins at the first words.
    /// </summary>
    public void Watch(TextBlock warning, Action<WarningPlace> looked)
    {
        (_warning, _looked) = (warning, looked);
        IsVisibleChanged += (_, _) =>
        {
            (_isOpening, _place) = (true, WarningPlace.Unknown);
            ScrollToStart();
        };
        // Also when nothing scrolls, and after a change of the window's size or of the text's.
        LayoutUpdated += (_, _) => LookSoon();
    }

    // After the words, the layout and a window that grows for them (FitQuestion) are done, and before the next key or
    // click. In a layout halfway there the warning may be missing its words, and look as if it were in view.
    private void LookSoon()
    {
        if (_isLooking || !IsVisible)
            return;
        _isLooking = true;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded, () =>
        {
            // Which says that the layout is new, also when nothing changed: that mustn't lead back here for ever.
            UpdateLayout();
            _isLooking = false;
            Look();
        });
    }

    // Page Up and Page Down work wherever the focus is, also on the buttons, until the warning was read. Neither jumps over
    // its end, however little room there is. The arrow keys, the wheel, a finger and a screen reader move the words as WPF
    // does: by less than the room that the words keep (WordsLeast) less one line.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (_words is null || e.Key is not (Key.PageUp or Key.PageDown)
            || _place is not (WarningPlace.Below or WarningPlace.Above))
        {
            return;
        }

        var page = _words.ViewportHeight - Line;
        var step = (e.Key, _place) switch
        {
            (Key.PageDown, WarningPlace.Below) => Math.Min(page, WarningEnd - _words.ViewportHeight),
            (Key.PageUp, WarningPlace.Above) => -Math.Min(page, Line - WarningEnd),
            (Key.PageDown, _) => page,
            _ => -page,
        };
        _words.ScrollToVerticalOffset(_words.VerticalOffset + step);
        e.Handled = true;
    }

    // Or the whole window would shake when a finger drags past the end.
    protected override void OnManipulationBoundaryFeedback(ManipulationBoundaryFeedbackEventArgs e) => e.Handled = true;

    private double Line => _warning!.FontSize * LineSpacing;

    // Below the top of the part that scrolls.
    private double WarningEnd => _warning!.TranslatePoint(new Point(0, _warning.ActualHeight), _words).Y;

    private void Look()
    {
        if (!IsVisible || _words is null || _warning is not { ActualHeight: > 0 })
            return;
        if (_isOpening && _words.VerticalOffset > 0)
            return;
        _isOpening = false;
        // Half a pixel for rounding.
        _place = WarningEnd > _words.ViewportHeight + 0.5 ? WarningPlace.Below
            : WarningEnd < Math.Min(Line, _words.ViewportHeight) - 0.5 ? WarningPlace.Above
            : WarningPlace.InView;
        _looked!(_place);
    }

    /// <summary>
    /// How tall the page must be for its first words down to this part, and its buttons, without scrolling. After it was
    /// laid out.
    /// </summary>
    public double HeightToShow(FrameworkElement part)
    {
        var words = (FrameworkElement)((ScrollViewer)GetTemplateChild(WordsPart)).Content;
        var end = part.TranslatePoint(new Point(0, part.ActualHeight), words).Y + words.Margin.Top;
        return end + ((ScrollViewer)GetTemplateChild(FootPart)).ExtentHeight;
    }

    /// <summary>Shows the first words, when a page is opened again.</summary>
    public void ScrollToStart() => (GetTemplateChild(WordsPart) as ScrollViewer)?.ScrollToTop();
}
