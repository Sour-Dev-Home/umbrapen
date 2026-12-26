using System.Windows;
using System.Windows.Media;

namespace Umbrapen.App;

/// <summary>What the round buttons and the rows of Buttons.xaml need besides a button's own properties.</summary>
internal static class Round
{
    /// <summary>Whether this is the page's filled button.</summary>
    public static readonly DependencyProperty IsMainProperty = Of("IsMain", false);

    /// <summary>The background under the mouse.</summary>
    public static readonly DependencyProperty LitProperty = Of<Brush?>("Lit", null);

    /// <summary>The text on that.</summary>
    public static readonly DependencyProperty OnLitProperty = Of<Brush?>("OnLit", null);

    /// <summary>What a row's page is set to now, at the row's end.</summary>
    public static readonly DependencyProperty NowProperty = Of<string?>("Now", null);

    /// <summary>Whether the light under the mouse fades. The styles ask Windows' "Animation effects".</summary>
    public static readonly DependencyProperty MovesProperty = Of("Moves", true);

    public static bool GetMoves(DependencyObject part) => (bool)part.GetValue(MovesProperty);

    public static void SetMoves(DependencyObject part, bool moves) => part.SetValue(MovesProperty, moves);

    public static bool GetIsMain(DependencyObject button) => (bool)button.GetValue(IsMainProperty);

    public static void SetIsMain(DependencyObject button, bool isMain) => button.SetValue(IsMainProperty, isMain);

    public static Brush? GetLit(DependencyObject button) => (Brush?)button.GetValue(LitProperty);

    public static void SetLit(DependencyObject button, Brush? lit) => button.SetValue(LitProperty, lit);

    public static Brush? GetOnLit(DependencyObject button) => (Brush?)button.GetValue(OnLitProperty);

    public static void SetOnLit(DependencyObject button, Brush? onLit) => button.SetValue(OnLitProperty, onLit);

    public static string? GetNow(DependencyObject row) => (string?)row.GetValue(NowProperty);

    public static void SetNow(DependencyObject row, string? now) => row.SetValue(NowProperty, now);

    private static DependencyProperty Of<T>(string name, T unset) =>
        DependencyProperty.RegisterAttached(name, typeof(T), typeof(Round), new PropertyMetadata(unset));
}
