using System.Text.Json.Nodes;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Tests.Pen;

/// <summary>Which part a wish becomes, and where the tip lands in it, with docs/protocol/vectors/views.json.</summary>
public sealed class PenViewTests
{
    private static readonly Dictionary<string, JsonNode> Vectors = JsonNode
        .Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", "views.json")))!
        .AsArray().ToDictionary(vector => (string)vector!["name"]!, vector => vector!);

    public static TheoryData<string> Names => [.. Vectors.Keys];

    [Theory]
    [MemberData(nameof(Names))]
    public void A_wish_becomes_the_documented_part_of_the_monitor(string name)
    {
        var vector = Vectors[name];
        var wanted = vector["wanted"]!.AsArray().Select(value => (float)value!).ToArray();

        // A monitor left of and below the main one's corner: everything counts from its own.
        var shown = PenView.Nearest(
            Moved(new PenRegion(0, 0, (int)vector["monitor"]![0]!, (int)vector["monitor"]![1]!)),
            Surface(vector), new Message.WantedView(1, 0, wanted[0], wanted[1], wanted[2]));

        Assert.Equal(Moved(Region(vector["view"]!)), shown);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void The_start_is_the_documented_part_of_the_monitor(string name)
    {
        var vector = Vectors[name];

        var start = PenView.Start(
            Moved(new PenRegion(0, 0, (int)vector["monitor"]![0]!, (int)vector["monitor"]![1]!)), Surface(vector));

        Assert.Equal(Moved(Region(vector["start"]!)), start);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void The_tip_lands_within_a_pixel_of_what_the_iPad_shows_there(string name)
    {
        var vector = Vectors[name];
        var (width, height) = Surface(vector);
        var mapper = new AreaMapper(Region(vector["view"]!), width, height);

        // The corners and the middle of the view. The rest of the points may lie outside it.
        foreach (var point in vector["points"]!.AsArray().Take(5))
        {
            var (x, y) = mapper.Map((float)point!["at"]![0]!, (float)point["at"]![1]!);

            Assert.InRange(x - (double)point["pixel"]![0]!, -1, 1);
            Assert.InRange(y - (double)point["pixel"]![1]!, -1, 1);
        }
    }

    [Fact]
    public void No_wish_reaches_outside_the_monitor_or_leaves_a_strip_empty_that_the_monitor_could_fill()
    {
        var random = new Random(1);
        for (var i = 0; i < 20_000; i++)
        {
            var monitor = new PenRegion(
                random.Next(-500, 500), random.Next(500), random.Next(10, 4000), random.Next(10, 3000));
            var surface = (Width: Side(), Height: Side());

            var shown = PenView.Nearest(monitor, surface, new Message.WantedView(1, 0, Any(), Any(), Any()));

            Assert.True(monitor.Contains(shown));
            Assert.True(
                shown.Width >= Math.Floor(monitor.Width * 0.1) && shown.Height >= Math.Floor(monitor.Height * 0.1));
            // Either it has the surface's shape, each side rounded to a pixel, or the side that is too short for it is
            // the monitor's whole one.
            var shape = (double)surface.Width / surface.Height;
            Assert.True(shown.Width >= ((shown.Height - 1) * shape) - 1 || shown.Width == monitor.Width);
            Assert.True(shown.Height >= ((shown.Width - 1) / shape) - 1 || shown.Height == monitor.Height);
        }

        float Any() => random.Next(4) switch
        {
            0 => float.MaxValue,
            1 => float.MinValue,
            _ => (random.NextSingle() * 3) - 1,
        };

        float Side() => random.Next(20) switch
        {
            0 => float.MaxValue,
            1 => float.Epsilon,
            _ => random.Next(200, 1500),
        };
    }

    [Fact]
    public void Every_place_on_the_monitor_can_be_reached_at_the_starts_size()
    {
        var monitor = new PenRegion(0, 0, 1920, 1080);

        var left = PenView.Nearest(monitor, (4, 3), new Message.WantedView(1, 0, 0, 0, 0.75f));
        var right = PenView.Nearest(monitor, (4, 3), new Message.WantedView(1, 0, 1, 1, 0.75f));

        Assert.Equal((new PenRegion(0, 0, 1440, 1080), new PenRegion(480, 0, 1440, 1080)), (left, right));
    }

    [Theory]
    [InlineData(240, 0, 1440, 1080, 555, 0, 810, 1080)] // The start turns to the other start.
    [InlineData(400, 300, 800, 600, 500, 200, 600, 800)] // Any other keeps its middle and its scale.
    [InlineData(0, 0, 400, 300, 50, 0, 300, 400)] // As far as the monitor's edge allows.
    [InlineData(0, 0, 1920, 1080, 0, 0, 1920, 1080)] // The whole monitor stays whole.
    public void A_turned_iPad_keeps_the_place_and_the_scale(
        int left, int top, int width, int height, int newLeft, int newTop, int newWidth, int newHeight)
    {
        var (shown, monitor) = (new PenRegion(left, top, width, height), new PenRegion(0, 0, 1920, 1080));
        var expected = new PenRegion(newLeft, newTop, newWidth, newHeight);

        Assert.Equal(expected, PenView.Turned(shown, monitor, (4, 3), (3, 4)));
        // The same on a monitor that isn't the first one.
        Assert.Equal(Moved(expected), PenView.Turned(Moved(shown), Moved(monitor), (4, 3), (3, 4)));
    }

    [Fact]
    public void Turning_the_iPad_again_and_again_does_not_move_the_view_away()
    {
        var monitor = new PenRegion(0, 0, 1920, 1080);
        var before = new PenRegion(401, 303, 799, 599);
        var shown = before;

        for (var i = 0; i < 50; i++)
        {
            shown = PenView.Turned(shown, monitor, (1112, 834), (834, 1112));
            shown = PenView.Turned(shown, monitor, (834, 1112), (1112, 834));
        }

        Assert.InRange(shown.Left - before.Left, -3, 3);
        Assert.InRange(shown.Top - before.Top, -3, 3);
        Assert.InRange(shown.Width - before.Width, -3, 3);
        Assert.InRange(shown.Height - before.Height, -3, 3);
    }

    [Fact]
    public void The_message_counts_from_the_corner_of_the_monitor()
    {
        var view = new PenView(
            7, new PenRegion(-1920, 100, 1920, 1080), new PenRegion(-1720, 260, 500, 300), ViewFingers.One);

        Assert.Equal(
            new Message.ShownView(
                3, 7, 9, 1920, 1080, new PixelEdges(0, 0, 1920, 1080), new PixelEdges(200, 160, 700, 460),
                ViewFingers.One),
            view.ToMessage(3, 9));
    }

    private static PenRegion Moved(PenRegion region) =>
        new(region.Left - 1920, region.Top + 100, region.Width, region.Height);

    private static (float Width, float Height) Surface(JsonNode vector) =>
        ((float)vector["surface"]![0]!, (float)vector["surface"]![1]!);

    private static PenRegion Region(JsonNode edges) => new(
        (int)edges[0]!, (int)edges[1]!, (int)edges[2]! - (int)edges[0]!, (int)edges[3]! - (int)edges[1]!);
}
