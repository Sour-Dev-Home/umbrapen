using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Umbrapen.App.Tests;

/// <summary>What of the look needs no WPF application. The rest is in WindowModelTests.Look.cs.</summary>
public sealed class LookTests
{
    [Theory]
    // The approved picture's places, with room enough. The shadow keeps its place.
    [InlineData("Alone", 480, 204.0, 138.0)]
    [InlineData("AboveShadow", 480, 104.0, 138.0)]
    [InlineData("Touching", 480, 138.0, 138.0)]
    [InlineData("Lifted", 480, 82.0, 138.0)]
    // Higher where the words come close, and still apart from its shadow.
    [InlineData("Alone", 150, 138.0, 138.0)]
    [InlineData("AboveShadow", 120, 92.0, 108.0)]
    [InlineData("Lifted", 108, 80.0, 96.0)]
    [InlineData("Touching", 120, 108.0, 108.0)]
    // Too little for a pencil.
    [InlineData("Alone", 90, null, null)]
    [InlineData("AboveShadow", 107, null, null)]
    [InlineData("Touching", 0, null, null)]
    [InlineData("None", 480, null, null)]
    public void The_pencil_stays_above_the_words(string pose, double height, double? tip, double? shadow)
    {
        var place = PencilPlace.Of(Enum.Parse<PencilPose>(pose)).In(height);
        Assert.Equal((tip, shadow), (place?.Tip, place?.Shadow));
    }

    [Fact]
    public void The_pencil_never_disappears_or_jumps_on_its_way()
    {
        var poses = Enum.GetValues<PencilPose>().Where(p => p != PencilPose.None).Select(PencilPlace.Of).ToList();
        foreach (var (from, to) in poses.SelectMany(from => poses.Select(to => (from, to))))
        {
            for (var height = 80; height < 300; height++)
            {
                if (from.In(height) is not { } last || to.In(height) is null)
                    continue;
                for (var step = 1; step <= 100; step++)
                {
                    var next = PencilPlace.Between(from, to, step / 100.0).In(height);
                    Assert.NotNull(next);
                    Assert.InRange(next.Value.Tip - last.Tip, -2.5, 2.5);
                    last = next.Value;
                }
            }
        }
    }

    [Fact]
    public void A_colour_on_the_way_is_a_mix_and_at_the_end_the_very_brush()
    {
        var (from, to) = (new SolidColorBrush(Color.FromRgb(0, 100, 200)), new SolidColorBrush(Color.FromRgb(100, 100, 0)));

        Assert.Equal(Color.FromRgb(50, 100, 100), Assert.IsType<SolidColorBrush>(Glide.Between(from, to, 0.5)).Color);
        Assert.Equal(from.Color, Assert.IsType<SolidColorBrush>(Glide.Between(from, to, 0)).Color);
        Assert.Same(to, Glide.Between(from, to, 1));
        Assert.Same(to, Glide.Between(null, to, 0.5));
    }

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
