using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>
/// The colour behind the window's page. Only a pause and its end move it, from plum to deep plum and back. Another page
/// has its colour at once.
/// </summary>
internal sealed class Ground : Border
{
    public static readonly DependencyProperty ColourProperty = DependencyProperty.Register(
        nameof(Colour), typeof(Brush), typeof(Ground), new PropertyMetadata(null, (ground, _) => ((Ground)ground).Turn()));

    /// <summary>False: a new colour is there at once.</summary>
    public static readonly DependencyProperty MovesProperty = DependencyProperty.Register(
        nameof(Moves), typeof(bool), typeof(Ground), new PropertyMetadata(false));

    private static readonly DependencyProperty PartProperty = DependencyProperty.Register(
        "Part", typeof(double), typeof(Ground), new PropertyMetadata(1.0, (ground, _) => ((Ground)ground).Paint()));

    private readonly Glide _glide;
    private Brush? _from;
    private Brush? _to;

    public Ground() => _glide = new(this, PartProperty, Paint);

    /// <summary>What the background becomes.</summary>
    public Brush? Colour { get => (Brush?)GetValue(ColourProperty); set => SetValue(ColourProperty, value); }

    public bool Moves { get => (bool)GetValue(MovesProperty); set => SetValue(MovesProperty, value); }

    private void Turn()
    {
        var moves = Moves && IsVisible && IsField(_to) && IsField(Colour);
        (_from, _to) = (Background, Colour);
        _glide.Start(moves);

        bool IsField(Brush? brush) =>
            brush is not null && (brush == TryFindResource("FieldBrush") || brush == TryFindResource("FieldPausedBrush"));
    }

    private void Paint() => Background = Glide.Between(_from, _to, _glide.Part);
}
