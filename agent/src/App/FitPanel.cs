using System.Windows;
using System.Windows.Controls;

namespace Umbrapen.App;

/// <summary>
/// A column of parts. When there is too little room, those that can scroll give way, one after another, each down to its
/// least height. When there is too much, one part takes it. Inside a scroll viewer it fits into <see cref="Room"/>.
/// </summary>
internal sealed class FitPanel : Panel
{
    /// <summary>The least height of a part that gives way. A part without one keeps its height.</summary>
    public static readonly DependencyProperty LeastProperty = Of("Least", double.PositiveInfinity);

    /// <summary>Which part gives way first: the one with the lowest number.</summary>
    public static readonly DependencyProperty TurnProperty = Of("Turn", 0);

    /// <summary>Whether a part takes the room that is left.</summary>
    public static readonly DependencyProperty FillsProperty = Of("Fills", false);

    public static readonly DependencyProperty RoomProperty = DependencyProperty.Register(
        nameof(Room), typeof(double), typeof(FitPanel),
        new FrameworkPropertyMetadata(double.NaN, FrameworkPropertyMetadataOptions.AffectsMeasure));

    private double[] _heights = [];
    private int _filler = -1;

    // How much of the filling part's height is what was left over.
    private double _spare;

    public FitPanel() => AddHandler(ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrolled));

    // A part that scrolls keeps the height it was given when its words grow, so WPF doesn't measure this panel again.
    // Two that share one place stand in a grid there.
    private void OnScrolled(object sender, ScrollChangedEventArgs e)
    {
        if (e.ExtentHeightChange != 0 && e.OriginalSource is FrameworkElement part
            && (InternalChildren.Contains(part) || (part.Parent is Grid shared && InternalChildren.Contains(shared))))
        {
            InvalidateMeasure();
        }
    }

    /// <summary>
    /// The height to fit into where there is no end to it: a scroll viewer's own. NaN: as high as the parts want.
    /// </summary>
    public double Room { get => (double)GetValue(RoomProperty); set => SetValue(RoomProperty, value); }

    public static double GetLeast(DependencyObject part) => (double)part.GetValue(LeastProperty);

    public static void SetLeast(DependencyObject part, double least) => part.SetValue(LeastProperty, least);

    public static int GetTurn(DependencyObject part) => (int)part.GetValue(TurnProperty);

    public static void SetTurn(DependencyObject part, int turn) => part.SetValue(TurnProperty, turn);

    public static bool GetFills(DependencyObject part) => (bool)part.GetValue(FillsProperty);

    public static void SetFills(DependencyObject part, bool fills) => part.SetValue(FillsProperty, fills);

    protected override Size MeasureOverride(Size availableSize)
    {
        var isEndless = double.IsInfinity(availableSize.Height);
        var room = isEndless ? Room : availableSize.Height;
        var parts = InternalChildren.Cast<UIElement>().ToArray();
        _heights = new double[parts.Length];
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i].Measure(new Size(availableSize.Width, double.PositiveInfinity));
            _heights[i] = parts[i].DesiredSize.Height;
        }

        var left = double.IsNaN(room) ? 0 : room - _heights.Sum();
        foreach (var i in Enumerable.Range(0, parts.Length).OrderBy(i => GetTurn(parts[i])))
        {
            if (left >= 0)
                break;
            var gives = Math.Max(0, Math.Min(-left, _heights[i] - GetLeast(parts[i])));
            _heights[i] -= gives;
            left += gives;
        }

        // Without what is left over: a window that fits itself to its content must not get as tall as the screen.
        var needed = _heights.Sum();
        _filler = Array.FindIndex(parts, GetFills);
        if (left > 0 && _filler >= 0)
            _heights[_filler] += left;
        var width = 0d;
        for (var i = 0; i < parts.Length; i++)
        {
            parts[i].Measure(new Size(availableSize.Width, _heights[i]));
            width = Math.Max(width, parts[i].DesiredSize.Width);
        }

        _spare = isEndless ? 0 : Math.Max(0, left);
        return new Size(width, isEndless ? _heights.Sum() : Math.Min(needed, room));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        // The part that fills got all that was left. It may be less by now.
        if (_filler >= 0 && _spare > 0)
        {
            var spare = Math.Max(0, finalSize.Height - (_heights.Sum() - _spare));
            _heights[_filler] += spare - _spare;
            _spare = spare;
        }

        var top = 0d;
        for (var i = 0; i < _heights.Length; i++)
        {
            InternalChildren[i].Arrange(new Rect(0, top, finalSize.Width, _heights[i]));
            top += _heights[i];
        }

        return finalSize;
    }

    private static DependencyProperty Of<T>(string name, T unset) => DependencyProperty.RegisterAttached(
        name, typeof(T), typeof(FitPanel),
        new FrameworkPropertyMetadata(unset, FrameworkPropertyMetadataOptions.AffectsParentMeasure));
}
