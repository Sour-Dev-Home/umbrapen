using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Umbrapen.App.Tests;

/// <summary>What of the look needs no WPF application. The rest is in WindowModelTests.Look.cs.</summary>
public sealed class LookTests
{
    [Theory]
    // The approved picture's places, with room enough.
    [InlineData("Alone", 480, 204.0)]
    [InlineData("AboveShadow", 480, 154.0)]
    [InlineData("Touching", 480, 138.0)]
    // Higher where the words come close, with its shadow above them too.
    [InlineData("Alone", 150, 138.0)]
    [InlineData("AboveShadow", 150, 122.0)]
    [InlineData("Touching", 120, 108.0)]
    // Too little for a pencil.
    [InlineData("Alone", 90, null)]
    [InlineData("Touching", 0, null)]
    [InlineData("None", 480, null)]
    public void The_pencil_stays_above_the_words(string pose, double height, double? tip) =>
        Assert.Equal(tip, PencilView.TipAt(Enum.Parse<PencilPose>(pose), height));

    [Fact]
    public void The_title_bars_colour_is_given_as_Windows_wants_it()
    {
        // COLORREF: 0x00BBGGRR, and all ones for Windows' own.
        Assert.Equal(0x006B2F8Cu, CaptionColour.ValueOf(Color.FromRgb(0x8C, 0x2F, 0x6B)));
        Assert.Equal(0xFFFFFFFFu, CaptionColour.ValueOf(null));
        // No window: Windows refuses, and nothing throws.
        Assert.False(CaptionColour.TrySet(0, Colors.Black, Colors.White));
    }

    [Theory]
    [InlineData("Idle", "Idle,Open", Visibility.Visible)]
    [InlineData("Add", "Idle,Open", Visibility.Collapsed)]
    [InlineData(null, "Idle", Visibility.Collapsed)]
    [InlineData("text", null, Visibility.Visible)]
    [InlineData(null, null, Visibility.Collapsed)]
    public void A_part_is_shown_for_the_values_it_names(string? value, string? names, Visibility shown) =>
        Assert.Equal(shown, new ShownIn().Convert(value, typeof(Visibility), names, CultureInfo.InvariantCulture));
}
