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
    public void A_wish_becomes_the_documented_part_of_the_area(string name)
    {
        var vector = Vectors[name];
        var area = Region(vector["area"]!);
        var wanted = vector["wanted"]!.AsArray().Select(value => (float)value!).ToArray();

        var shown = PenView.Nearest(area, new Message.WantedView(1, 0, wanted[0], wanted[1], wanted[2]));

        Assert.Equal(Region(vector["view"]!), shown);
        Assert.True(area.Contains(shown));
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void The_tip_lands_within_a_pixel_of_what_the_iPad_shows_there(string name)
    {
        var vector = Vectors[name];
        var (view, surface) = (Region(vector["view"]!), vector["surface"]!);
        var mapper = new AreaMapper(view, (float)surface[0]!, (float)surface[1]!);

        // The corners and the middle of the view. The rest of the points may lie outside it.
        foreach (var point in vector["points"]!.AsArray().Take(5))
        {
            var (x, y) = mapper.Map((float)point!["at"]![0]!, (float)point["at"]![1]!);

            Assert.InRange(x - (double)point["pixel"]![0]!, -1, 1);
            Assert.InRange(y - (double)point["pixel"]![1]!, -1, 1);
        }
    }

    [Fact]
    public void No_wish_reaches_outside_the_area_or_gets_another_shape_or_less_than_a_tenth()
    {
        var random = new Random(1);
        for (var i = 0; i < 20_000; i++)
        {
            var area = new PenRegion(
                random.Next(-500, 500), random.Next(500), random.Next(10, 4000), random.Next(10, 3000));

            var shown = PenView.Nearest(area, new Message.WantedView(1, 0, Any(), Any(), Any()));

            Assert.True(area.Contains(shown));
            var (wide, high) = ((double)shown.Width / area.Width, (double)shown.Height / area.Height);
            Assert.True(shown.Width >= Math.Floor(area.Width * 0.1) && shown.Height >= Math.Floor(area.Height * 0.1));
            // Each side is rounded to a pixel.
            Assert.InRange(wide - high, -0.5 * ((1.0 / area.Width) + (1.0 / area.Height)) - 1e-9,
                (0.5 * ((1.0 / area.Width) + (1.0 / area.Height))) + 1e-9);
        }

        float Any() => random.Next(4) switch
        {
            0 => float.MaxValue,
            1 => float.MinValue,
            _ => (random.NextSingle() * 3) - 1,
        };
    }

    [Fact]
    public void The_message_counts_from_the_corner_of_the_monitor()
    {
        var view = new PenView(
            7, new PenRegion(-1920, 100, 1920, 1080), new PenRegion(-1820, 200, 1000, 600),
            new PenRegion(-1720, 260, 500, 300));

        Assert.Equal(
            new Message.ShownView(
                3, 7, 9, 1920, 1080, new PixelEdges(100, 100, 1100, 700), new PixelEdges(200, 160, 700, 460)),
            view.ToMessage(3, 9));
    }

    private static PenRegion Region(JsonNode edges) => new(
        (int)edges[0]!, (int)edges[1]!, (int)edges[2]! - (int)edges[0]!, (int)edges[3]! - (int)edges[1]!);
}
