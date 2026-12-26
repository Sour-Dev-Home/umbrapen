using System.Windows;
using System.Windows.Controls;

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
