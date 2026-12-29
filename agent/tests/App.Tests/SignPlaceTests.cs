#if DEBUG
using System.IO;
using Umbrapen.Core.Pen;

namespace Umbrapen.App.Tests;

/// <summary>Where the sign belongs, when it is open and what is remembered, without a window.</summary>
public sealed class SignPlaceTests : IDisposable
{
    private const long Ms = 1_000;
    private const long GlideUs = 200 * Ms;
    private const int Open = 400;
    private const int Small = 100;
    private const int Height = 44;
    private static readonly (int X, int Y) DragDistance = (4, 4);
    private static readonly SignSize OpenSize = new(Open, Height, Open);
    private static readonly SignSize SmallSize = new(Small, Height, Open);

    // The main monitor without a taskbar at the bottom.
    private static readonly PenRegion Room = new(0, 0, 1920, 1032);

    private readonly string _folder = Path.Combine(Path.GetTempPath(), $"umbrapen-test-{Guid.NewGuid():N}");

    private string FilePath => Path.Combine(_folder, "sign.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder))
            Directory.Delete(_folder, recursive: true);
    }

    [Theory]
    [InlineData(0, 1920, 400, 760)]
    [InlineData(0, 1280, 400, 440)]
    [InlineData(-2560, 2560, 400, -1480)]
    [InlineData(0, 300, 400, 0)]
    public void Unless_it_was_moved_it_is_in_the_middle_of_the_top_and_never_left_of_the_monitor(
        int left, int width, int signWidth, int expected) =>
        Assert.Equal(
            (expected, 0),
            SignPlace.Middle.CornerIn(new PenRegion(left, 0, width, 1000), new SignSize(signWidth, Height, signWidth)));

    [Theory]
    [InlineData(100, 20, false)]
    [InlineData(100, 493, false)]
    [InlineData(100, 495, true)]
    [InlineData(1500, 900, true)]
    public void It_goes_to_the_nearer_edge_and_stays_where_it_was_along_it(int x, int y, bool isAtBottom)
    {
        var place = SignPlace.Nearest(Room, (x, y), OpenSize);

        Assert.Equal(isAtBottom, place.IsAtBottom);
        Assert.Equal((x, isAtBottom ? 1032 - Height : 0), place.CornerIn(Room, OpenSize));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(200)]
    [InlineData(1060)]
    [InlineData(1820)]
    public void The_small_one_stays_too_where_it_was_let_go(int x) =>
        Assert.Equal(x, SignPlace.Nearest(Room, (x, 0), SmallSize).CornerIn(Room, SmallSize).X);

    [Fact]
    public void At_every_place_in_every_room_all_of_it_is_inside()
    {
        foreach (var room in new[] { Room, new PenRegion(-2560, 48, 2560, 1392), new PenRegion(0, 0, 640, 360), new PenRegion(0, 0, 420, 300) })
        {
            foreach (var size in new[] { OpenSize, SmallSize })
            {
                for (var part = 0; part <= 20; part++)
                {
                    foreach (var isAtBottom in new[] { false, true })
                    {
                        var (x, y) = new SignPlace(isAtBottom, part / 20.0).CornerIn(room, size);
                        Assert.True(
                            room.Contains(new PenRegion(x, y, size.Width, size.Height)), $"{room} {size} {part}: {x}, {y}");
                        // At its edge, and not only somewhere inside.
                        Assert.Equal(isAtBottom ? room.Top + room.Height - size.Height : room.Top, y);
                    }
                }
            }
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(0.3)]
    [InlineData(0.5)]
    [InlineData(1)]
    public void The_end_with_Stop_stays_when_the_size_changes(double along)
    {
        var place = new SignPlace(false, along);

        var (open, small) = (place.CornerIn(Room, OpenSize).X, place.CornerIn(Room, SmallSize).X);

        Assert.Equal(along >= 0.5, place.KeepsRightEnd);
        Assert.Equal(place.KeepsRightEnd ? open + Open : open, place.KeepsRightEnd ? small + Small : small);
    }

    [Fact]
    public void A_smaller_room_takes_it_along()
    {
        var place = new SignPlace(true, 1);

        Assert.Equal((1520, 988), place.CornerIn(Room, OpenSize));
        // A lower resolution, and a taskbar that came at the bottom.
        Assert.Equal((880, 628), place.CornerIn(new PenRegion(0, 0, 1280, 672), OpenSize));
    }

    [Fact]
    public void It_starts_open_and_is_small_after_five_seconds()
    {
        var opening = new SignOpening();
        opening.ShowWords(0);

        Assert.True(opening.IsOpen(0, isInUse: false));
        Assert.True(opening.IsOpen(4_999 * Ms, isInUse: false));
        Assert.False(opening.IsOpen(5_000 * Ms, isInUse: false));
    }

    [Fact]
    public void The_mouse_opens_it_at_once_and_a_second_after_it_left_it_is_small()
    {
        var opening = new SignOpening();
        opening.ShowWords(0);
        Assert.False(opening.IsOpen(9_000 * Ms, isInUse: false));

        Assert.True(opening.IsOpen(10_000 * Ms, isInUse: true));
        Assert.True(opening.IsOpen(60_000 * Ms, isInUse: true));

        Assert.True(opening.IsOpen(60_999 * Ms, isInUse: false));
        Assert.False(opening.IsOpen(61_000 * Ms, isInUse: false));
    }

    [Fact]
    public void New_words_open_it_for_five_seconds_and_the_mouse_takes_none_of_them()
    {
        var opening = new SignOpening();
        opening.ShowWords(0);
        Assert.False(opening.IsOpen(9_000 * Ms, isInUse: false));

        opening.ShowWords(20_000 * Ms);

        Assert.True(opening.IsOpen(20_100 * Ms, isInUse: true));
        Assert.True(opening.IsOpen(24_999 * Ms, isInUse: false));
        Assert.False(opening.IsOpen(25_000 * Ms, isInUse: false));
    }

    [Fact]
    public void A_click_that_is_no_drag_does_nothing()
    {
        var move = new SignMove(SignPlace.Middle);
        move.Press((800, 20), (760, 0), DragDistance);
        Assert.True(move.IsHeld);

        Assert.False(move.Follow((804, 16)));
        Assert.Equal((760, 0), move.CornerIn(Room, OpenSize, 0));

        Assert.False(move.LetGo(Room, OpenSize, 0, GlideUs));
        Assert.Equal((SignPlace.Middle, false, false), (move.Place, move.IsHeld, move.IsGliding));
        Assert.False(move.Follow((900, 500)));
        Assert.Equal((760, 0), move.CornerIn(Room, OpenSize, 0));
    }

    // What Windows says beside a mouse message: nothing, a pen, a finger, and the same as a negative number.
    [Theory]
    [InlineData(0, false, false, true)]
    [InlineData(1, false, false, true)]
    [InlineData(0xFF51_5702, false, false, false)]
    [InlineData(0xFF51_5782, false, false, false)]
    [InlineData(unchecked((int)0xFF51_5702), false, false, false)]
    // Without that mark, WPF's word or the iPad's pen is enough.
    [InlineData(0, true, false, false)]
    [InlineData(0, false, true, false)]
    public void Mouse_messages_of_a_pen_or_a_finger_are_told_apart(
        long mark, bool hasStylusDevice, bool isPenInUse, bool isMouse) =>
        Assert.Equal(isMouse, SignWindow.IsTheMouse((nint)mark, hasStylusDevice, isPenInUse));

    [Fact]
    public void A_drag_takes_it_along_inside_the_room_and_then_it_glides_to_the_nearer_edge()
    {
        var move = Dragged((840, 600));
        // As far from the pointer as it was when the mouse was pressed.
        Assert.Equal((800, 580), move.CornerIn(Room, OpenSize, 0));
        Assert.True(move.Follow((5_000, -300)));
        Assert.Equal((1520, 0), move.CornerIn(Room, OpenSize, 0));
        Assert.True(move.Follow((840, 600)));

        Assert.True(move.LetGo(Room, OpenSize, 0, GlideUs));

        Assert.True(move.IsGliding);
        Assert.Equal((800, 580), move.CornerIn(Room, OpenSize, 0));
        // Eased: a quarter of the time is less than a quarter of the way, and half of it is half.
        Assert.Equal((800, 606), move.CornerIn(Room, OpenSize, GlideUs / 4));
        Assert.Equal((800, 784), move.CornerIn(Room, OpenSize, GlideUs / 2));
        Assert.Equal((800, 988), move.CornerIn(Room, OpenSize, GlideUs));
        Assert.False(move.IsGliding);
        Assert.Equal(move.Place.CornerIn(Room, OpenSize), move.CornerIn(Room, OpenSize, GlideUs));
    }

    [Fact]
    public void Without_animations_it_is_there_at_once()
    {
        var move = Dragged((840, 600));

        Assert.True(move.LetGo(Room, OpenSize, 0, glideUs: 0));

        Assert.False(move.IsGliding);
        Assert.Equal((800, 988), move.CornerIn(Room, OpenSize, 0));
    }

    [Fact]
    public void Without_a_monitor_it_goes_back_where_it_was()
    {
        var move = Dragged((840, 600));

        Assert.False(move.LetGo(null, OpenSize, 0, GlideUs));

        Assert.Equal((SignPlace.Middle, false), (move.Place, move.IsHeld));
        Assert.Equal((760, 0), move.CornerIn(Room, OpenSize, 0));
    }

    [Fact]
    public void Whatever_changes_during_a_drag_or_a_glide_all_of_it_stays_inside()
    {
        var narrow = new PenRegion(0, 0, 640, 360);
        var move = Dragged((1900, 900));
        IsInside();
        Assert.True(move.LetGo(Room, OpenSize, 0, GlideUs));
        for (var part = 0; part <= 10; part++)
            IsInside(part * GlideUs / 10);

        void IsInside(long nowUs = 0)
        {
            foreach (var room in new[] { Room, narrow })
            {
                foreach (var size in new[] { SmallSize, OpenSize, new SignSize(600, 70, 600) })
                {
                    var (x, y) = move.CornerIn(room, size, nowUs);
                    Assert.True(room.Contains(new PenRegion(x, y, size.Width, size.Height)), $"{room} {size}: {x}, {y}");
                }
            }
        }
    }

    [Theory]
    [InlineData(false, 0.123456)]
    [InlineData(true, 1)]
    public void The_place_is_there_after_a_restart(bool isAtBottom, double along)
    {
        var place = new SignPlace(isAtBottom, along);
        var file = new SignFile(FilePath, run: work => work());
        Assert.Equal(SignPlace.Middle, file.Place);

        file.Keep(place);

        Assert.Equal(place, file.Place);
        Assert.Equal(place, new SignFile(FilePath).Place);
        // Nothing but the file itself stays.
        Assert.Equal([FilePath], Directory.GetFiles(_folder));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{")]
    [InlineData("\0\0\0\0")]
    [InlineData("[1, 2]")]
    [InlineData("""{"schema":1}""")]
    [InlineData("""{"schema":1,"edge":"top"}""")]
    [InlineData("""{"schema":1,"along":0.2}""")]
    [InlineData("""{"schema":2,"edge":"bottom","along":0.2}""")]
    [InlineData("""{"schema":1,"edge":"left","along":0.2}""")]
    [InlineData("""{"schema":1,"edge":"bottom","along":-0.1}""")]
    [InlineData("""{"schema":1,"edge":"bottom","along":1.1}""")]
    [InlineData("""{"schema":1,"edge":"bottom","along":"NaN"}""")]
    [InlineData("""{"schema":1,"edge":"bottom","along":1e999}""")]
    [InlineData("too large")]
    public void A_broken_file_means_the_middle_and_the_next_move_replaces_it(string content)
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(
            FilePath, content == "too large" ? """{"schema":1,"edge":"bottom","along":0.2}""" + new string(' ', 100_000) : content);

        var file = new SignFile(FilePath, run: work => work());

        Assert.Equal(SignPlace.Middle, file.Place);
        file.Keep(new SignPlace(true, 0.2));
        Assert.Equal(new SignPlace(true, 0.2), new SignFile(FilePath).Place);
    }

    [Fact]
    public void A_file_that_cannot_be_read_or_written_is_no_error()
    {
        // A folder has its name, so neither works.
        Directory.CreateDirectory(FilePath);
        var file = new SignFile(FilePath, run: work => work());

        file.Keep(new SignPlace(true, 0.2));

        Assert.Equal(new SignPlace(true, 0.2), file.Place);
        Assert.Equal(SignPlace.Middle, new SignFile(FilePath).Place);
    }

    /// <summary>One that was pressed 40 right of and 20 below its corner, and dragged to here.</summary>
    private static SignMove Dragged((int X, int Y) pointer)
    {
        var move = new SignMove(SignPlace.Middle);
        move.Press((800, 20), (760, 0), DragDistance);
        Assert.True(move.Follow(pointer));
        return move;
    }
}
#endif
