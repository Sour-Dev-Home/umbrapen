using System.ComponentModel;

namespace Umbrapen.App;

/// <summary>
/// What the page shows of one point of the pressure curve. The same handle keeps showing the point with its number, so
/// that a drag or the keyboard's focus stays on it.
/// </summary>
internal sealed class CurveHandle(int index) : INotifyPropertyChanged
{
    // One object for every change: all of its properties are read again.
    private static readonly PropertyChangedEventArgs Everything = new(null);

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Which point it is, from left to right, from 0 on.</summary>
    public int Index { get; } = index;

    /// <summary>The place in the picture, 0..1 from its left.</summary>
    public double Right { get; private set; }

    /// <summary>The place in the picture, 0..1 from its bottom.</summary>
    public double Up { get; private set; }

    public bool IsSelected { get; private set; }

    /// <summary>What a screen reader says.</summary>
    public string Text { get; private set; } = string.Empty;

    public void Show(double right, double up, bool isSelected, string text)
    {
        if ((right, up, isSelected, text) == (Right, Up, IsSelected, Text))
            return;
        (Right, Up, IsSelected, Text) = (right, up, isSelected, text);
        PropertyChanged?.Invoke(this, Everything);
    }
}
