#if DEBUG
using System.Globalization;
using System.Windows;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Pictures;
using Umbrapen.Core.Protocol;
using Umbrapen.Platform.Capture;
using Umbrapen.Tests.Shared;

namespace Umbrapen.App.Tests;

/// <summary>
/// The outline and the mirrored picture on the monitors of other people, which are made up: no window opens and no
/// screen is read. Where the pen lands is in Injection.Tests.
/// </summary>
public sealed class MadeUpScreensTests
{
    private const long Fade = 200_000;

    private static readonly (float Width, float Height)[] Surfaces = [(1024, 768), (768, 1024), (1180, 820)];

    private static readonly (float Left, float Top, float Size)[] Wishes =
        [(0, 0, 0.1f), (1, 0, 0.1f), (0, 1, 0.1f), (1, 1, 0.1f), (0, 0, 1), (0.31f, 0.47f, 0.25f), (1, 1, 0.6f)];

    public static TheoryData<string> Names => MadeUpScreens.Names;

    [Theory]
    [MemberData(nameof(Names))]
    public void The_outline_moves_inside_the_main_monitor_and_rests_on_the_views_pixels(string name)
    {
        var screens = MadeUpScreens.Table[name];
        var (width, height) = (screens.Main.Width, screens.Main.Height);
        var window = ViewOutline.WindowSize(screens.Pen, (width, height));
        Assert.Equal((width, height - 1), window);
        var looks = 0;
        foreach (var surface in Surfaces)
        {
            var rule = new OutlineRule(Fade);
            var nowUs = 0L;
            Assert.Null(rule.Look(View(1, PenView.Start(screens.Pen, surface)), nowUs, isAnimated: true));
            byte number = 1;
            foreach (var (left, top, size) in Wishes)
            {
                var part = PenView.Nearest(screens.Pen, surface, new Message.WantedView(1, 0, left, top, size));
                var view = View(++number, part);
                do
                {
                    looks++;
                    var shown = rule.Look(view, nowUs += 8_333, isAnimated: true)!.Value;
                    // Left and width are rounded apart, so a pixel more is possible on the way.
                    Assert.True(
                        new PenRegion(-1, -1, width + 2, height + 2).Contains(shown), $"{surface}, {view}: {shown}");
                }
                while (rule.IsMoving);

                var rests = rule.Look(view, nowUs, isAnimated: true)!.Value;
                Assert.Equal(
                    new PenRegion(part.Left - screens.Pen.Left, part.Top - screens.Pen.Top, part.Width, part.Height),
                    rests);
                AssertDrawnOn(rests, screens.Main.ScalePercent);
            }
        }

        // It eased from one to the next, so places on the way were looked at too.
        Assert.True(looks > 10 * Surfaces.Length * Wishes.Length, $"Only {looks} looks");

        PenView View(byte number, PenRegion part) => new(number, screens.Pen, part, ViewFingers.Two);
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void A_picture_shows_exactly_the_part_that_the_pen_reaches(string name)
    {
        var screens = MadeUpScreens.Table[name];
        var reach = Reach(screens, screens.Pen);
        // One that is turned can't be shown, whatever stands beside it.
        Assert.Equal(screens.Main.RotationDeg == 0, reach is not null);
        if (reach is not { } scope)
            return;

        Assert.Equal(new PenRegion(0, 0, screens.Main.Width, screens.Main.Height), scope.Cut);
        foreach (var surface in Surfaces)
        {
            foreach (var (left, top, size) in Wishes)
            {
                var part = PenView.Nearest(screens.Pen, surface, new Message.WantedView(1, 0, left, top, size));
                var shown = scope.Shown(new PenView(7, screens.Pen, part, ViewFingers.Two));
                Assert.Equal((7, part), (shown.Number, shown.Part));

                var pixels = new PictureShrinker(part.Width, part.Height, PictureCodec.MaxSidePixels);
                var header = scope.Header(7, part, (ushort)pixels.Width, (ushort)pixels.Height);
                AssertPacked(header);
                Assert.True(scope.Holds(header));
                Assert.Equal(part, PartOf(header, screens.Pen));
                // Not stretched by more than the rounding to whole pixels.
                Assert.InRange((double)pixels.Width * part.Height / part.Width, pixels.Height - 1.5, pixels.Height + 1.5);
            }
        }
    }

    [Fact]
    public void Of_all_outputs_only_the_agreed_monitor_in_its_old_place_is_shown()
    {
        var agreements = 0;
        foreach (var (before, agreedOn) in MadeUpScreens.Table)
        {
            if (Reach(agreedOn, agreedOn.Pen) is not { } agreed)
                continue;
            agreements++;
            foreach (var (after, now) in MadeUpScreens.Table)
            {
                // The main monitor kept its size, is not turned and has the same place from the corner of them all.
                var isSame = now.Main.RotationDeg == 0 && now.Pen == agreedOn.Pen;
                Assert.True(
                    isSame == agreed.Covers(Reach(now, agreedOn.Pen)), $"The agreement of \"{before}\" on \"{after}\"");
                for (var i = 0; i < now.All.Length; i++)
                {
                    Assert.True(
                        (isSame && i == 0) == Output(now, i).Is(agreed.Monitor, now.Corner.Left, now.Corner.Top),
                        $"The agreement of \"{before}\" on \"{after}\", output {i}");
                }
            }
        }

        Assert.True(agreements > 1, $"Only {agreements} agreements");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_monitor_that_comes_or_goes_ends_the_agreement_only_when_the_main_one_moves(bool isOnTheLeft)
    {
        var main = new MadeUpScreen(0, 0, 1920, 1080, 100);
        var alone = new MadeUpScreens(main);
        var two = new MadeUpScreens(main, new MadeUpScreen(isOnTheLeft ? -2560 : 1920, 0, 2560, 1440, 200));

        Assert.Equal(!isOnTheLeft, Reach(alone, alone.Pen)!.Value.Covers(Reach(two, alone.Pen)));
        Assert.Equal(!isOnTheLeft, Reach(two, two.Pen)!.Value.Covers(Reach(alone, two.Pen)));
    }

    /// <summary>What the pen reaches, by the app's own rule, when the monitors are now like this.</summary>
    private static MirrorScope? Reach(MadeUpScreens now, PenRegion penMonitor) => AgentWiring.PenReach(
        () => new MonitorPlace(Name(0), now.Pen, now.Main.RotationDeg), penMonitor)();

    // As a graphics card says it: in desktop pixels, with 1 for not turned and 2 to 4 for the quarter turns.
    private static OutputPlace Output(MadeUpScreens screens, int index)
    {
        var screen = screens.All[index];
        return new OutputPlace(
            Name(index), screen.Left, screen.Top, screen.Left + screen.Width, screen.Top + screen.Height,
            IsAttached: true, (uint)(1 + (screen.RotationDeg / 90)));
    }

    private static string Name(int index) => string.Create(CultureInfo.InvariantCulture, $@"\\.\DISPLAY{index + 1}");

    private static PenRegion PartOf(in PictureHeader header, PenRegion monitor)
    {
        var (left, top) = (Pixel(header.Left, monitor.Width), Pixel(header.Top, monitor.Height));
        return new PenRegion(
            monitor.Left + left, monitor.Top + top, Pixel(header.Right, monitor.Width) - left,
            Pixel(header.Bottom, monitor.Height) - top);

        static int Pixel(float fraction, int of) => (int)Math.Round((double)fraction * of);
    }

    private static void AssertPacked(in PictureHeader header)
    {
        var packet = new byte[PictureCodec.HeaderBytes + 1];
        _ = PictureCodec.Encode(header, [1], packet);
        Assert.True(PictureCodec.TryDecode(packet, out var read, out _, out _));
        Assert.Equal(header, read);
    }

    // WPF multiplies its units with the scaling again.
    private static void AssertDrawnOn(PenRegion pixels, int scalePercent)
    {
        var scale = scalePercent / 100.0;
        var units = ViewOutline.InUnits(pixels, new DpiScale(scale, scale));
        Assert.Equal(pixels.Left, units.Left * scale, 0.01);
        Assert.Equal(pixels.Top, units.Top * scale, 0.01);
        Assert.Equal(pixels.Left + pixels.Width, units.Right * scale, 0.01);
        Assert.Equal(pixels.Top + pixels.Height, units.Bottom * scale, 0.01);
    }
}
#endif
