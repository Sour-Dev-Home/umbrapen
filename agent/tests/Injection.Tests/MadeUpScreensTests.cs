using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Injection.Tests;

/// <summary>
/// Where the pen lands on the monitors of other people, from the iPad's frame to what Windows is given. The monitors and
/// Windows are made up.
/// </summary>
public sealed class MadeUpScreensTests
{
    private const long Ms = 1_000;
    private const int InvalidParameter = 87; // ERROR_INVALID_PARAMETER

    private static readonly (float Width, float Height)[] Surfaces = [(1024, 768), (768, 1024), (1180, 820), (744, 1133)];

    // Null is the view that a session starts with.
    private static readonly (float Left, float Top, float Size)?[] Views =
        [null, (0, 0, 1), (0, 0, 0.1f), (1, 0, 0.1f), (0, 1, 0.1f), (1, 1, 0.1f), (-9, 9, 0.4f), (0.31f, 0.47f, 0.25f)];

    public static TheoryData<string> Names => MadeUpScreens.Names;

    [Theory]
    [MemberData(nameof(Names))]
    public void Corners_edges_and_middle_of_the_iPad_land_on_those_of_its_view(string name)
    {
        var screens = MadeUpScreens.Table[name];
        foreach (var surface in Surfaces)
        {
            foreach (var view in Views)
            {
                using var desk = new Desk(screens, surface, view);
                var part = desk.Part;
                Assert.True(screens.Pen.Contains(part));
                // Without a wish the view has the iPad's shape, so it may be narrower than the monitor.
                if (view is { } wanted)
                    Assert.Equal(wanted.Size < 1, part != screens.Pen);
                foreach (var y in (float[])[0, 0.5f, 1])
                {
                    foreach (var x in (float[])[0, 0.5f, 1])
                    {
                        desk.Draw(PenPhase.Down, x, y);
                        var landed = desk.Windows.Contact!.Value;
                        desk.Draw(PenPhase.Up, x, y);

                        var where = $"{surface}, view {view}, at {x}, {y}";
                        AssertLands(part.Left, part.Width, x, landed.X, where);
                        AssertLands(part.Top, part.Height, y, landed.Y, where);
                        Assert.Same(screens.Main, screens.At(landed.X, landed.Y));
                    }
                }

                Assert.Equal(0, desk.Windows.Refused);
            }
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void Every_corner_of_the_main_monitor_can_be_reached_and_nothing_beside_it(string name)
    {
        var screens = MadeUpScreens.Table[name];
        var (width, height) = (screens.Main.Width, screens.Main.Height);
        foreach (var surface in Surfaces)
        {
            foreach (var size in (float[])[1, 0.1f])
            {
                foreach (var (x, y) in ((int, int)[])[(0, 0), (1, 0), (0, 1), (1, 1)])
                {
                    using var desk = new Desk(screens, surface, (x, y, size));
                    Assert.Equal(size < 1, desk.Part != screens.Pen);
                    desk.Draw(PenPhase.Down, x, y);

                    // In Windows' desktop pixels, where the main monitor's corner is 0, 0 whatever stands beside it.
                    var landed = desk.Windows.Contact!.Value;
                    Assert.Equal(
                        (x * (width - 1), y * (height - 1)),
                        (landed.X + screens.Corner.Left, landed.Y + screens.Corner.Top));
                }
            }
        }
    }

    public static TheoryData<string, string, bool, bool> Changes
    {
        get
        {
            var data = new TheoryData<string, string, bool, bool>();
            foreach (var (before, after) in ((string, string)[])
            [
                ("a larger one to the left", "one, 100 %"),
                ("left and above", "one, 100 %"),
                ("left and right", "one to the right that begins higher"),
                ("the main one upright between two", "one upright, 125 %"),
                ("one, 100 %", "a larger one to the left"),
                ("one, 300 %", "one small, 175 %"),
                ("one laptop, 150 %", "one upright, 125 %"),
                ("one very wide", "one above, off centre"),
            ])
            {
                foreach (var endArrives in (bool[])[true, false])
                {
                    data.Add(before, after, endArrives, true);
                    data.Add(before, after, endArrives, false);
                }
            }

            return data;
        }
    }

    [Theory]
    [MemberData(nameof(Names))]
    public void After_a_change_the_pen_lands_on_the_main_monitor_and_nowhere_else(string after)
    {
        var now = MadeUpScreens.Table[after];
        foreach (var (before, screens) in MadeUpScreens.Table)
        {
            // No change for the pen, whatever stands beside it.
            if (screens.Pen == now.Pen)
                continue;
            using var desk = new Desk(screens, (1024, 768), (0, 0, 1));
            desk.Draw(PenPhase.Down, 0.5f, 0.5f);
            desk.Follow(now.Pen);
            Assert.Null(desk.Windows.Contact);

            desk.Windows.Screens = now;
            foreach (var (x, y) in ((float, float)[])[(0, 0), (1, 1), (0.5f, 0.5f)])
            {
                desk.Draw(PenPhase.Down, x, y);
                var landed = desk.Windows.Contact!.Value;
                AssertLands(desk.Part.Left, desk.Part.Width, x, landed.X, $"from {before}, at {x}, {y}");
                AssertLands(desk.Part.Top, desk.Part.Height, y, landed.Y, $"from {before}, at {x}, {y}");
                Assert.Same(now.Main, now.At(landed.X, landed.Y));
                desk.Draw(PenPhase.Up, x, y);
            }

            Assert.Equal(0, desk.Windows.Refused);
        }
    }

    // For the moment until the pen has followed (ADR 0014, "The view"): it still has the old rectangle. What Windows does
    // with a place beside all monitors isn't known here, so it is made up both ways.
    [Theory]
    [MemberData(nameof(Changes))]
    public void Monitors_that_change_during_a_stroke_leave_no_pen_down(
        string before, string after, bool endArrives, bool refusesBeside)
    {
        var screens = MadeUpScreens.Table[before];
        using var desk = new Desk(screens, (1024, 768), (0, 0, 1));
        desk.Windows.RefusesBeside = refusesBeside;
        desk.Draw(PenPhase.Down, 0.05f, 0.05f);
        for (var i = 0; i < 10; i++)
            desk.Draw(PenPhase.Move, 0.1f + (i * 0.04f), 0.1f + (i * 0.04f));
        Assert.NotNull(desk.Windows.Contact);

        desk.Windows.Screens = MadeUpScreens.Table[after];
        // Up to the far corner, which is beside every monitor after some of these changes.
        for (var i = 0; i < 60; i++)
            desk.Draw(PenPhase.Move, 0.5f + (i / 118f), 0.5f + (i / 118f));
        var (farX, farY) = (screens.Pen.Left + screens.Pen.Width - 1, screens.Pen.Top + screens.Pen.Height - 1);
        var endsBeside = desk.Windows.Screens.At(farX, farY) is null;
        if (endsBeside && refusesBeside)
            Assert.True(desk.Windows.Refused > 0);
        else
            Assert.Equal((farX, farY), desk.Windows.Contact);
        if (endArrives)
        {
            desk.Draw(PenPhase.Up, 1, 1);
            Assert.Null(desk.Windows.Contact);
        }

        desk.Wait(110 * Ms);
        Assert.Null(desk.Windows.Contact);
        desk.Wait(150 * Ms);
        Assert.False(desk.Windows.IsInRange);

        // The monitors are as they were: the next stroke draws where it should.
        desk.Windows.Screens = screens;
        var refused = desk.Windows.Refused;
        desk.Draw(PenPhase.Down, 1, 1);
        Assert.Equal((farX, farY), desk.Windows.Contact);
        desk.Draw(PenPhase.Up, 1, 1);
        Assert.Null(desk.Windows.Contact);
        Assert.Equal(refused, desk.Windows.Refused);
    }

    private static void AssertLands(int from, int pixels, float at, int landed, string where)
    {
        var expected = at switch { 0 => from, 1 => from + pixels - 1, _ => from + (pixels / 2) };
        var slack = at is 0 or 1 ? 0 : 1;
        Assert.True(Math.Abs(landed - expected) <= slack, $"{where}: {landed} instead of {expected}");
    }

    /// <summary>The real way of a frame to Windows, with made-up monitors at its end.</summary>
    private sealed class Desk : IDisposable
    {
        private readonly SyntheticPointerSink _sink;
        private readonly StrokeFollower _follower;
        private long _nowUs = 1_000_000 * Ms;
        private uint _seq;
        private ushort _stroke;

        public Desk(MadeUpScreens screens, (float Width, float Height) surface, (float Left, float Top, float Size)? view)
        {
            Windows = new MadeUpWindows { Screens = screens };
            _sink = new SyntheticPointerSink(screens.Pen, Windows.Open);
            _follower = new StrokeFollower(_sink, screens.Pen);
            _follower.SetSurface(++_seq, surface.Width, surface.Height);
            if (view is { } wanted)
                _follower.ShowView(new Message.WantedView(++_seq, 0, wanted.Left, wanted.Top, wanted.Size), _nowUs);
        }

        public MadeUpWindows Windows { get; }

        public PenRegion Part => _follower.View!.Shown;

        public void Follow(PenRegion monitor) => _follower.Follow(monitor);

        /// <summary>One frame, 8 ms after the one before.</summary>
        public void Draw(PenPhase phase, float x, float y)
        {
            Wait(8 * Ms);
            if (phase == PenPhase.Down)
                _stroke++;
            var sample = new PenSample(
                (ulong)_nowUs, x, y, 0.5f, float.NaN, float.NaN, float.NaN, phase, SampleTraits.None, 0);
            _follower.Apply(
                new Message.PenFrame(
                    ++_seq, _stroke, (ulong)_nowUs, new[] { sample }, default, _follower.View!.Number),
                _nowUs);
        }

        public void Wait(long us)
        {
            for (var left = us; left > 0; left -= 10 * Ms)
            {
                _nowUs += Math.Min(left, 10 * Ms);
                _follower.Tick(_nowUs);
            }
        }

        public void Dispose() => _sink.Dispose();
    }

    /// <summary>Keeps a contact until it is raised where it was or its device is gone, whatever it refuses meanwhile.</summary>
    private sealed class MadeUpWindows
    {
        public required MadeUpScreens Screens { get; set; }

        public bool RefusesBeside { get; set; } = true;

        public int Refused { get; private set; }

        /// <summary>Where the pen touches now, as it was sent.</summary>
        public (int X, int Y)? Contact { get; private set; }

        public bool IsInRange { get; private set; }

        public IPenDevice Open() => new Device(this);

        private int Take(in PenFrame frame)
        {
            var isUp = frame.Flags.HasFlag(PointerFlags.Up);
            if ((RefusesBeside && Screens.At(frame.X, frame.Y) is null) || (isUp && Contact != (frame.X, frame.Y)))
            {
                Refused++;
                return InvalidParameter;
            }

            Assert.Equal(Contact is null, !isUp && !IsContactUpdate(frame));
            Contact = frame.Flags.HasFlag(PointerFlags.InContact) ? (frame.X, frame.Y) : null;
            IsInRange = frame.Flags.HasFlag(PointerFlags.InRange);
            return 0;
        }

        private static bool IsContactUpdate(in PenFrame frame) =>
            frame.Flags.HasFlag(PointerFlags.InContact) && frame.Flags.HasFlag(PointerFlags.Update);

        private sealed class Device(MadeUpWindows windows) : IPenDevice
        {
            private bool _isGone;

            public int Inject(in PenFrame frame)
            {
                Assert.False(_isGone);
                return windows.Take(frame);
            }

            public void Dispose()
            {
                if (_isGone)
                    return;
                (_isGone, windows.Contact, windows.IsInRange) = (true, null, false);
            }
        }
    }
}
