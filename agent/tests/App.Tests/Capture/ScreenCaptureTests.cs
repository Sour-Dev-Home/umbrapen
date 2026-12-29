using System.Diagnostics;
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;
using Umbrapen.Platform;
using Umbrapen.Platform.Capture;
using Umbrapen.Session.Sessions;

namespace Umbrapen.App.Tests.Capture;

/// <summary>What is decided around the calls that read the screen, on a monitor that doesn't exist.</summary>
public sealed class ScreenCaptureTests : IDisposable
{
    private const uint Outside = 0xFFFF_00FF;

    // The monitor lies to the right of another one and lower: its pictures still begin at 0, 0.
    private static readonly PenRegion Monitor = new(2560, 100, 64, 48);
    private static readonly MirrorScope Agreed = new(new MonitorPlace("one", Monitor, 0), new PenRegion(2570, 105, 20, 10));

    private readonly FakeDesktop _desktop = new(Monitor.Width, Monitor.Height);
    private readonly ScreenCapture _capture;
    private int _opened;

    public ScreenCaptureTests() => _capture = Capture(Agreed);

    public void Dispose()
    {
        _capture.Dispose();
        _desktop.Dispose();
    }

    private ScreenCapture Capture(MirrorScope agreed) => new(agreed, monitor =>
    {
        Assert.Equal(agreed.Monitor, monitor);
        _opened++;
        return _desktop;
    });

    [Theory]
    [InlineData(10, 5, 20, 10)]
    [InlineData(0, 0, 1, 1)]
    [InlineData(63, 47, 1, 1)]
    [InlineData(0, 0, 64, 1)]
    [InlineData(63, 0, 1, 48)]
    [InlineData(0, 0, 64, 48)]
    public void Only_pixels_of_the_agreed_area_reach_the_buffer(int left, int top, int width, int height)
    {
        var area = new PenRegion(left, top, width, height);
        _desktop.Paint((x, y) => area.Contains(new PenRegion(x, y, 1, 1)) ? Colour(x, y) : Outside);
        using var capture = Capture(Agreed with
        {
            Area = new PenRegion(Monitor.Left + left, Monitor.Top + top, width, height),
        });
        var seen = new List<uint>();

        Assert.True(capture.WaitForChange(out var loss));
        Assert.Null(loss);
        Assert.True(capture.Read(
            0,
            (pixels, stride, part) =>
            {
                Assert.Equal(new PenRegion(0, 0, width, height), part);
                // Everything that is handed on, with what lies between two rows.
                Assert.DoesNotContain(Outside, MemoryMarshal.Cast<byte, uint>(pixels).ToArray());
                Assert.Equal((stride * (height - 1)) + (width * 4), pixels.Length);
                for (var y = 0; y < height; y++)
                    seen.AddRange(MemoryMarshal.Cast<byte, uint>(pixels.Slice(y * stride, width * 4)));
            },
            out loss));

        Assert.Null(loss);
        var expected = from y in Enumerable.Range(top, height)
                       from x in Enumerable.Range(left, width)
                       select Colour(x, y);
        Assert.Equal(expected, seen);

        static uint Colour(int x, int y) => 0xFF00_0000 | (uint)(x << 8) | (uint)y;
    }

    [Fact]
    public void The_whole_picture_is_given_back_once_the_copy_is_done_and_before_it_is_read()
    {
        Assert.True(_capture.WaitForChange(out _));
        Assert.True(_desktop.IsHeld);

        // Only mapping waits for the copy: a picture given back earlier could be another one by the time it is copied.
        Assert.True(_capture.Read(0, (_, _, _) => _desktop.Steps.Add("read"), out _));

        Assert.Equal(["map", "release", "read", "unmap"], _desktop.Steps);
    }

    [Theory]
    [InlineData("map")]
    [InlineData("release")]
    public void A_call_that_throws_leaves_no_picture_held_and_no_copy(string step)
    {
        _desktop.Paint((_, _) => Outside);
        Assert.True(_capture.WaitForChange(out _));
        Action fails = () => throw new InvalidOperationException(step);
        if (step == "map")
            _desktop.WhileMapping = fails;
        else
            _desktop.WhileReleasing = fails;

        var failure = Assert.Throws<InvalidOperationException>(() => _capture.Read(0, NothingToRead, out _));

        Assert.Equal(step, failure.Message);
        Assert.False(_desktop.IsHeld);
        if (step == "release")
        {
            Assert.Equal(["map", "release", "unmap"], _desktop.Steps);
            AssertCutIsEmpty();
        }

        // Without a map nobody could clear it. The failure ends the capture, and that tries once more.
        _desktop.WhileMapping = null;
        _desktop.Steps.Clear();
        _capture.Dispose();
        Assert.Equal(step == "map" ? ["map", "unmap"] : [], _desktop.Steps);
        Assert.Equal(0, _desktop.Leaked);
    }

    [Fact]
    public void An_end_that_fails_can_be_repeated()
    {
        Assert.True(_capture.WaitForChange(out _));
        _desktop.WhileMapping = () => throw new InvalidOperationException("map");
        Assert.Throws<InvalidOperationException>(() => _capture.Read(0, NothingToRead, out _));
        Assert.Throws<InvalidOperationException>(_capture.Dispose);

        _capture.Dispose();

        Assert.Equal(1, _desktop.Ends);
        Assert.Equal(0, _desktop.Leaked);
    }

    [Fact]
    public void A_wait_is_short_and_nothing_new_is_no_loss()
    {
        _desktop.Result = FakeDesktop.WaitTimeout;

        Assert.False(_capture.WaitForChange(out var loss));

        Assert.Null(loss);
        Assert.Equal(100, _desktop.WaitedMs);
        Assert.False(_capture.Read(0, NothingToRead, out loss));
        Assert.Null(loss);
        _desktop.Result = 0;
        Assert.True(_capture.WaitForChange(out _));
        Assert.Equal((2, 1), (_desktop.Asked, _opened));
    }

    [Fact]
    public void A_mouse_that_moved_is_no_new_picture()
    {
        Assert.True(_capture.WaitForChange(out _));
        Assert.True(_capture.Read(0, (_, _, _) => { }, out _));
        _desktop.Info = new FrameInfo { LastMouseUpdateTime = 5 };

        Assert.False(_capture.WaitForChange(out var loss));

        Assert.Null(loss);
        Assert.False(_desktop.IsHeld);
        Assert.False(_capture.Read(0, NothingToRead, out loss));
        Assert.Null(loss);
    }

    [Fact]
    public void Without_word_of_what_changed_all_of_every_picture_is_read_and_the_card_keeps_nothing()
    {
        _desktop.Paint(Place);
        for (var i = 0; i < 3; i++)
        {
            var parts = new List<PenRegion>();
            Assert.True(_capture.WaitForChange(out _));
            Assert.True(_capture.Read(i, (_, _, part) => parts.Add(part), out _));

            Assert.Equal([All], parts);
            Assert.True(_desktop.IsEmpty(_capture.Own));
            AssertCutIsEmpty();
            Assert.False(_capture.ReadRest(long.MaxValue, NothingToRead, out var loss));
            Assert.Null(loss);
        }
    }

#if DEBUG
    [Fact]
    public void After_the_first_picture_it_knows_the_time_the_frames_and_the_reported_share()
    {
        _desktop.Dirty = [new DesktopRect { Right = 64, Bottom = 48 }];
        TakeOne();
        // The first one tells of a time before the capture began.
        Assert.Equal(default, _capture.Facts);

        // An eighth of 64 by 48 changed, and a quarter moved.
        _desktop.Dirty =
        [
            new DesktopRect { Left = 16, Top = 24, Right = 32, Bottom = 36 },
            new DesktopRect { Left = 40, Right = 56, Bottom = 12 },
        ];
        _desktop.Moved = [new DesktopMove { FromX = 5, To = new DesktopRect { Right = 32, Bottom = 24 } }];
        _desktop.Info = new FrameInfo { LastPresentTime = Stopwatch.GetTimestamp(), AccumulatedFrames = 3 };
        var beforeUs = new SystemClock().NowMicros;
        TakeOne();

        Assert.Equal((3, 0.375), (_capture.Facts.Frames, _capture.Facts.Reported01));
        // The program's own clock, or the time that a picture waited would be nonsense.
        Assert.InRange(_capture.Facts.PresentedUs!.Value, beforeUs - 1_000_000, beforeUs);
    }

    [Theory]
    [InlineData(1, 0, 1.0)] // More than the monitor, as when areas overlap.
    [InlineData(300, 0, null)] // More than there is room for.
    [InlineData(1, FakeDesktop.AccessLost, null)]
    public void What_Windows_reports_never_ends_the_pictures(int areas, int result, double? expected)
    {
        TakeOne();
        _desktop.Dirty = [.. Enumerable.Repeat(new DesktopRect { Right = 640, Bottom = 480 }, areas)];
        _desktop.AreasResult = result;

        TakeOne();

        Assert.Equal((1, expected), (_capture.Facts.Frames, _capture.Facts.Reported01));
        _capture.Dispose();
        Assert.Equal(default, _capture.Facts);
    }

#endif
    [Theory]
    [InlineData(0, 32u, 0, 2)]
    [InlineData(0, 64u, 0, 4)] // Full.
    [InlineData(0, 0u, 0, 0)]
    [InlineData(0, 80u, IDesktopFrames.MoreData, 0)] // A yes with more than there was room for.
    [InlineData(0, 24u, IDesktopFrames.MoreData, 0)] // One and a half areas.
    [InlineData(0, uint.MaxValue, IDesktopFrames.MoreData, 0)]
    [InlineData(FakeDesktop.AccessLost, 32u, FakeDesktop.AccessLost, 0)]
    public void A_list_that_was_cut_short_is_no_list(int result, uint usedBytes, int expected, int count)
    {
        Assert.Equal(expected, IDesktopFrames.Checked(result, usedBytes, room: 4, size: 16, out var counted));
        Assert.Equal(count, counted);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(FakeDesktop.AccessLost)] // The first list came and the second didn't.
    public void No_place_of_a_change_stays(int result)
    {
        TakeOne();
        _desktop.Dirty = [new DesktopRect { Left = 16, Right = 32, Bottom = 12 }];
        _desktop.Moved = [new DesktopMove { FromX = 5, To = new DesktopRect { Right = 32, Bottom = 24 } }];
        _desktop.MovedResult = result;
        var wereThere = false;
        _desktop.WhileReporting = () => wereThere = _capture.HasAreas;

        TakeOne();

        // The control.
        Assert.True(wereThere);
        Assert.False(_capture.HasAreas);
    }

    /// <summary>
    /// Our own part only: Windows' two calls can't be timed here. Not part of a normal run:
    /// <c>Umbrapen.App.Tests -explicit only -showLiveOutput</c>.
    /// </summary>
    [Fact(Explicit = true)]
    public void Adding_up_the_most_areas_costs_less_than_a_twentieth_of_a_millisecond()
    {
        const int Rounds = 1_000;
        var took = new double[Rounds];
        TakeOne();
        _desktop.Dirty = [.. Enumerable.Repeat(new DesktopRect { Right = 1, Bottom = 1 }, 256)];
        _desktop.Moved = [.. Enumerable.Repeat(new DesktopMove { To = new DesktopRect { Right = 1, Bottom = 1 } }, 256)];
        var (from, round) = (0L, 0);
        _desktop.WhileReporting = () => from = Stopwatch.GetTimestamp();
        _desktop.WhileMapping = () => took[round] = Stopwatch.GetElapsedTime(from).TotalMicroseconds;

        for (; round < Rounds; round++)
            TakeOne();

        Array.Sort(took);
        TestContext.Current.TestOutputHelper!.WriteLine(
            $"256 areas and 256 moves: median {took[Rounds / 2]:F1} µs, p95 {took[Rounds * 95 / 100]:F1} µs");
        Assert.InRange(took[Rounds / 2], 0, 50);
    }

    private void TakeOne()
    {
        Assert.True(_capture.WaitForChange(out _));
        Assert.True(_capture.Read(0, (_, _, _) => { }, out var loss));
        Assert.Null(loss);
    }

    [Theory]
    [InlineData(FakeDesktop.AccessLost)]
    [InlineData(unchecked((int)0x887A_0005))] // DXGI_ERROR_DEVICE_REMOVED
    [InlineData(unchecked((int)0x887A_0006))] // DXGI_ERROR_DEVICE_HUNG
    [InlineData(unchecked((int)0x887A_0007))] // DXGI_ERROR_DEVICE_RESET
    [InlineData(unchecked((int)0x887A_0001))] // DXGI_ERROR_INVALID_CALL
    [InlineData(unchecked((int)0x8007_0005))] // E_ACCESSDENIED
    [InlineData(1)] // S_FALSE: whatever isn't a plain yes.
    public void Every_error_loses_the_screen_for_good_and_without_a_guess(int result)
    {
        Assert.True(_capture.WaitForChange(out _));
        Assert.True(_capture.Read(0, (_, _, _) => { }, out _));
        _desktop.Result = result;

        Assert.False(_capture.WaitForChange(out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        // Access that comes back changes nothing: nobody asks Windows again.
        _desktop.Result = 0;
        Assert.False(_capture.WaitForChange(out loss));
        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(_capture.Read(0, NothingToRead, out loss));
        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.Equal((2, 1), (_desktop.Asked, _opened));
    }

    [Fact]
    public void The_first_picture_counts_although_nothing_has_changed_yet()
    {
        // A screen that stands still: Windows has no time of a change to tell.
        _desktop.Info = default;
        _desktop.Result = FakeDesktop.WaitTimeout;
        Assert.False(_capture.WaitForChange(out var loss));
        Assert.Null(loss);
        _desktop.Result = 0;

        Assert.True(_capture.WaitForChange(out loss));
        Assert.True(_capture.Read(0, (_, _, _) => { }, out loss));
        Assert.Null(loss);

        // From the second on, it is only the mouse.
        Assert.False(_capture.WaitForChange(out loss));
        Assert.Null(loss);
    }

    [Theory]
    [InlineData(1L, true)]
    [InlineData(0L, false)] // Only the mouse moved.
    public void A_picture_in_which_Windows_blacked_something_out_counts_as_any_other(long presentTime, bool isPicture)
    {
        Assert.True(_capture.WaitForChange(out _));
        Assert.True(_capture.Read(0, (_, _, _) => { }, out _));
        _desktop.Info = new FrameInfo { LastPresentTime = presentTime, ProtectedContentMaskedOut = 1 };

        Assert.Equal(isPicture, _capture.WaitForChange(out var loss));

        Assert.Null(loss);
        Assert.Equal(isPicture, _capture.Read(0, (_, _, _) => { }, out loss));
        Assert.Null(loss);
        Assert.False(_desktop.IsHeld);
    }

    [Fact]
    public void A_monitor_that_Windows_does_not_give_is_asked_for_only_once()
    {
        var asked = 0;
        using var capture = new ScreenCapture(Agreed, _ =>
        {
            asked++;
            return null;
        });

        Assert.False(capture.WaitForChange(out var loss));
        Assert.Equal(PictureLoss.NotStarted, loss);
        Assert.False(capture.WaitForChange(out loss));

        Assert.Equal(PictureLoss.NotStarted, loss);
        Assert.Equal(1, asked);
    }

    [Theory]
    [InlineData(48, 64)] // Rotated.
    [InlineData(65, 48)]
    [InlineData(64, 47)]
    public void A_picture_of_another_size_than_the_agreed_monitor_is_not_read(int width, int height)
    {
        using var desktop = new FakeDesktop(width, height);
        using var capture = new ScreenCapture(Agreed, _ => desktop);
        Assert.True(capture.WaitForChange(out _));

        Assert.False(capture.Read(0, NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(desktop.IsHeld);
    }

    [Fact]
    public void An_agreed_area_that_is_not_on_the_monitor_is_not_read()
    {
        using var capture = Capture(Agreed with { Area = new PenRegion(Monitor.Left + 60, Monitor.Top, 10, 10) });
        Assert.True(capture.WaitForChange(out _));

        Assert.False(capture.Read(0, NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
    }

    [Fact]
    public void A_picture_that_Windows_took_away_meanwhile_is_not_read()
    {
        _desktop.Paint((_, _) => Outside);
        Assert.True(_capture.WaitForChange(out _));
        _desktop.ReleaseResult = FakeDesktop.AccessLost;

        Assert.False(_capture.Read(0, NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.Equal(["map", "release", "unmap"], _desktop.Steps);
        AssertCutIsEmpty();
    }

    [Fact]
    public void A_graphics_card_that_is_gone_before_the_copy_is_read_loses_the_screen()
    {
        Assert.True(_capture.WaitForChange(out _));
        _desktop.MapResult = unchecked((int)0x887A_0005); // DXGI_ERROR_DEVICE_REMOVED

        Assert.False(_capture.Read(0, NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(_desktop.IsHeld);
        // Once more to clear the copy, and then no more.
        Assert.Equal(["map", "release", "map"], _desktop.Steps);
    }

    [Fact]
    public void While_Windows_is_asked_what_changed_the_copy_is_still_empty()
    {
        TakeOne();
        _desktop.Paint((_, _) => 0xFF12_3456);
        var asked = 0;
        _desktop.WhileReporting = () =>
        {
            asked++;
            AssertCutIsEmpty();
        };

        TakeOne();

        Assert.Equal(1, asked);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_copy_is_empty_again_as_soon_as_it_was_read(bool fails)
    {
        _desktop.Paint((_, _) => 0xFF12_3456);
        Assert.True(_capture.WaitForChange(out _));
        var isThere = false;

        var failure = Record.Exception(() => _capture.Read(
            0,
            (pixels, _, _) =>
            {
                isThere = pixels.ContainsAnyExcept((byte)0);
                if (fails)
                    throw new InvalidOperationException();
            },
            out _));

        Assert.True(isThere);
        Assert.Equal(fails, failure is not null);
        Assert.Equal(["map", "release", "unmap"], _desktop.Steps);
        AssertCutIsEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_end_gives_everything_back_once(bool isHeld)
    {
        Assert.True(_capture.WaitForChange(out _));
        if (!isHeld)
            Assert.True(_capture.Read(0, (_, _, _) => { }, out _));

        _capture.Dispose();
        _capture.Dispose();

        Assert.Equal(1, _desktop.Ends);
        Assert.False(_desktop.IsHeld);
        Assert.Equal(0, _desktop.Leaked);
    }

    // From here on the parts of ADR 0023, step 1. The agreed area begins at 10, 5 on the monitor and is 20 by 10.

    [Fact]
    public void Only_the_parts_that_Windows_names_are_read_at_their_places_in_the_area()
    {
        TakeOne();
        _desktop.Paint(Place);
        _desktop.Dirty =
        [
            Rect(12, 6, 15, 8), // Inside.
            Rect(0, 0, 11, 6), // Cut to one pixel.
            Rect(40, 0, 64, 48), // Beside the area.
        ];
        _desktop.Moved = [new DesktopMove { FromX = 20, FromY = 10, To = Rect(28, 13, 32, 17) }];

        var parts = ReadParts();

        Assert.Equal(
            [
                new PenRegion(2, 1, 3, 2), new PenRegion(0, 0, 1, 1), new PenRegion(18, 8, 2, 2), // Where it went to.
                new PenRegion(10, 5, 4, 4), // Where it came from.
            ],
            parts);
        AssertCutIsEmpty();
        Assert.False(_capture.HasAreas);
        // The card keeps the whole area for the read that is owed.
        Assert.False(_desktop.IsEmpty(_capture.Own));
    }

    [Fact]
    public void A_change_beside_the_area_is_waited_for_with_one_pixel()
    {
        TakeOne();
        _desktop.Dirty = [Rect(40, 0, 64, 48)];
        _desktop.Steps.Clear();

        Assert.Equal([new PenRegion(0, 0, 1, 1)], ReadParts());

        Assert.Equal(["map", "release", "unmap"], _desktop.Steps);
    }

    public static TheoryData<string> WholeReads =>
        ["nothing named", "upside down", "empty", "off the monitor", "negative", "overflowing", "moved from outside", "too many", "failed",
            "nearly all", "a list too short"];

    [Theory]
    [MemberData(nameof(WholeReads))]
    public void All_of_the_area_is_read_when_the_lists_cannot_be_trusted(string why)
    {
        TakeOne();
        // The control: a list like the first part of most cases is read in parts.
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        Assert.NotEqual([All], ReadParts());
        switch (why)
        {
            case "nothing named":
                _desktop.Dirty = [];
                break;
            case "upside down":
                _desktop.Dirty = [Rect(12, 6, 15, 8), Rect(15, 8, 12, 6)];
                break;
            case "empty":
                _desktop.Dirty = [Rect(12, 6, 15, 8), Rect(12, 6, 12, 8)];
                break;
            case "off the monitor":
                _desktop.Dirty = [Rect(12, 6, 15, 8), Rect(0, 0, 65, 1)];
                break;
            case "negative":
                _desktop.Dirty = [Rect(12, 6, 15, 8), Rect(-1, 0, 5, 5)];
                break;
            case "overflowing":
                // As an int its width is -1, and its area 1.
                _desktop.Dirty =
                    [Rect(12, 6, 15, 8), Rect(int.MinValue, int.MinValue, int.MaxValue, int.MaxValue)];
                break;
            case "moved from outside":
                _desktop.Moved = [new DesktopMove { FromX = int.MaxValue, FromY = 0, To = Rect(12, 6, 15, 8) }];
                break;
            case "too many":
                _desktop.Dirty = [.. Enumerable.Repeat(Rect(12, 6, 15, 8), 257)];
                break;
            case "failed":
                _desktop.AreasResult = FakeDesktop.AccessLost;
                break;
            case "nearly all":
                _desktop.Dirty = [Rect(10, 5, 30, 13)];
                break;
            case "a list too short":
                _desktop.MovedResult = FakeDesktop.AccessLost;
                break;
            default:
                Assert.Fail(why);
                break;
        }

        Assert.Equal([All], ReadParts());

        Assert.False(_capture.HasAreas);
        // Nothing is owed after it, so the card's copy of the picture before is gone too.
        Assert.True(_desktop.IsEmpty(_capture.Own));
        Assert.False(_capture.ReadRest(long.MaxValue, NothingToRead, out var loss));
        Assert.Null(loss);
    }

    [Fact]
    public void All_is_read_once_soon_after_the_last_part_though_no_new_picture_comes()
    {
        TakeOne();
        _desktop.Paint(Place);
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        Assert.Single(ReadParts(nowUs: 1_000_000));
        _desktop.Result = FakeDesktop.WaitTimeout;
        Assert.False(_capture.WaitForChange(out _));
        Assert.False(_capture.ReadRest(1_000_000 + ScreenCapture.RestUs - 1, NothingToRead, out _));
        var seen = new List<uint>();

        Assert.True(_capture.ReadRest(
            1_000_000 + ScreenCapture.RestUs,
            (pixels, stride, part) =>
            {
                Assert.Equal(All, part);
                for (var y = 0; y < part.Height; y++)
                    seen.AddRange(MemoryMarshal.Cast<byte, uint>(pixels.Slice(y * stride, part.Width * 4)));
            },
            out var loss));

        Assert.Null(loss);
        Assert.Equal(from y in Enumerable.Range(5, 10) from x in Enumerable.Range(10, 20) select Place(x, y), seen);
        AssertCutIsEmpty();
        Assert.True(_desktop.IsEmpty(_capture.Own));
        Assert.False(_capture.ReadRest(long.MaxValue, NothingToRead, out _));
    }

    [Fact]
    public void While_the_screen_never_rests_all_is_read_within_two_seconds()
    {
        TakeOne();
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        const long EveryUs = 100_000;
        long? readUs = null;

        for (var nowUs = 0L; readUs is null && nowUs < 5_000_000; nowUs += EveryUs)
        {
            Assert.Single(ReadParts(nowUs));
            if (_capture.ReadRest(nowUs, (_, _, _) => { }, out _))
                readUs = nowUs;
        }

        // The rest is for a wait and a picture.
        Assert.InRange(readUs!.Value, 1_000_000, 1_900_000);
    }

    [Fact]
    public void A_newer_picture_stays_held_while_all_of_the_last_one_is_read()
    {
        TakeOne();
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        _ = ReadParts(nowUs: 0);
        Assert.True(_capture.WaitForChange(out _));
        _desktop.Steps.Clear();

        Assert.True(_capture.ReadRest(ScreenCapture.RestUs, (_, _, _) => { }, out _));

        Assert.True(_desktop.IsHeld);
        Assert.DoesNotContain("release", _desktop.Steps);
        Assert.Single(ReadParts());
    }

    [Fact]
    public void A_graphics_card_that_is_gone_when_all_is_read_loses_the_screen()
    {
        TakeOne();
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        _ = ReadParts(nowUs: 0);
        _desktop.MapResult = unchecked((int)0x887A_0005); // DXGI_ERROR_DEVICE_REMOVED

        Assert.False(_capture.ReadRest(ScreenCapture.RestUs, NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(_capture.WaitForChange(out loss));
        Assert.Equal(PictureLoss.Unknown, loss);
    }

    [Theory]
    [InlineData("nothing new")]
    [InlineData("a new picture")]
    [InlineData("only the mouse")]
    [InlineData("a lost screen")]
    public void An_end_during_a_wait_wipes_the_card_as_soon_as_the_wait_returns(string how)
    {
        TakeOne();
        _desktop.Paint(Place);
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        _ = ReadParts(nowUs: 0);
        Assert.False(_desktop.IsEmpty(_capture.Own));
        (_desktop.Result, _desktop.Info) = how switch
        {
            "nothing new" => (FakeDesktop.WaitTimeout, _desktop.Info),
            "a lost screen" => (FakeDesktop.AccessLost, _desktop.Info),
            "only the mouse" => (0, default),
            _ => (0, _desktop.Info),
        };
        _desktop.WhileWaiting = () =>
        {
            var other = new Thread(_capture.WipeSoon);
            other.Start();
            other.Join();
            Assert.False(_desktop.IsEmpty(_capture.Own));
        };
        // So that a picture that is held doesn't go back before.
        _desktop.WhileReleasing = () => Assert.True(_desktop.IsEmpty(_capture.Own));

        Assert.Equal(how == "a new picture", _capture.WaitForChange(out _));

        Assert.True(_desktop.IsEmpty(_capture.Own));
        // And nothing black is read as the rest.
        Assert.False(_capture.ReadRest(long.MaxValue, NothingToRead, out _));
        Assert.Single(_desktop.Threads);
    }

    [Fact]
    public void An_end_between_two_calls_wipes_the_card_instead_of_reading_the_rest()
    {
        TakeOne();
        _desktop.Paint(Place);
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        _ = ReadParts(nowUs: 0);

        _capture.WipeSoon();

        Assert.False(_capture.ReadRest(ScreenCapture.RestUs, NothingToRead, out var loss));
        Assert.Null(loss);
        Assert.True(_desktop.IsEmpty(_capture.Own));
    }

    [Theory]
    [InlineData("a part")]
    [InlineData("the rest")]
    public void A_copy_that_could_not_be_read_once_is_wiped_all_the_same(string what)
    {
        TakeOne();
        _desktop.Paint(Place);
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        if (what == "the rest")
            _ = ReadParts(nowUs: 0);
        else
            Assert.True(_capture.WaitForChange(out _));
        // Out of memory for a moment, on a card that works.
        _desktop.MapResult = unchecked((int)0x8007_000E); // E_OUTOFMEMORY
        _desktop.WhileMapped = () => _desktop.MapResult = 0;

        Assert.False(
            what == "the rest"
                ? _capture.ReadRest(ScreenCapture.RestUs, NothingToRead, out var loss)
                : _capture.Read(0, NothingToRead, out loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.True(_desktop.IsEmpty(_capture.Own));
        Assert.True(_desktop.IsEmpty(_capture.Cut));
    }

    [Theory]
    [InlineData("the end")]
    [InlineData("a loss while waiting")]
    [InlineData("a loss while reading")]
    [InlineData("a reader that throws")]
    public void The_card_keeps_nothing_after_an_end(string end)
    {
        TakeOne();
        _desktop.Paint(Place);
        _desktop.Dirty = [Rect(12, 6, 15, 8)];
        _ = ReadParts(nowUs: 0);
        var own = _capture.Own;
        Assert.False(_desktop.IsEmpty(own));
        // Kept past the capture's end, to look into it.
        Marshal.AddRef(own);
        bool? isEmpty = null;
        _desktop.WhileEnding = () =>
        {
            isEmpty = _desktop.IsEmpty(own);
            Marshal.Release(own);
        };
        switch (end)
        {
            case "a loss while waiting":
                _desktop.Result = FakeDesktop.AccessLost;
                Assert.False(_capture.WaitForChange(out _));
                break;
            case "a loss while reading":
                Assert.True(_capture.WaitForChange(out _));
                _desktop.ReleaseResult = FakeDesktop.AccessLost;
                Assert.False(_capture.Read(1, NothingToRead, out _));
                break;
            case "a reader that throws":
                Assert.True(_capture.WaitForChange(out _));
                Assert.Throws<InvalidOperationException>(
                    () => _capture.Read(1, (_, _, _) => throw new InvalidOperationException(), out _));
                Assert.False(_capture.HasAreas);
                break;
            default:
                break;
        }

        _capture.Dispose();

        Assert.True(isEmpty);
    }

    private static DesktopRect Rect(int left, int top, int right, int bottom) =>
        new() { Left = left, Top = top, Right = right, Bottom = bottom };

    /// <summary>Takes the next picture and tells which parts of it were read. Each must hold what the monitor shows there.</summary>
    private List<PenRegion> ReadParts(long nowUs = 0)
    {
        var parts = new List<PenRegion>();
        var first = new List<uint>();
        Assert.True(_capture.WaitForChange(out _));
        Assert.True(_capture.Read(
            nowUs,
            (pixels, stride, part) =>
            {
                Assert.Equal((stride * (part.Height - 1)) + (part.Width * 4), pixels.Length);
                parts.Add(part);
                first.Add(MemoryMarshal.Cast<byte, uint>(pixels)[0]);
            },
            out var loss));
        Assert.Null(loss);
        // Unpainted, the monitor is black.
        for (var i = 0; i < parts.Count; i++)
            Assert.Contains(first[i], new[] { 0u, Place(10 + parts[i].Left, 5 + parts[i].Top) });
        return parts;
    }

    private static PenRegion All => new(0, 0, Agreed.Area.Width, Agreed.Area.Height);

    private static uint Place(int x, int y) => 0xFF00_0000 | (uint)(x << 8) | (uint)y;

    private static void NothingToRead(ReadOnlySpan<byte> pixels, int stride, PenRegion part) =>
        Assert.Fail("Read all the same.");

    private unsafe void AssertCutIsEmpty()
    {
        Assert.Equal(0, _desktop.Device.Map(_capture.Cut, out var pixels, out var stride));
        for (var y = 0; y < Agreed.Area.Height; y++)
            Assert.False(new Span<byte>((byte*)pixels + (y * stride), Agreed.Area.Width * 4).ContainsAnyExcept((byte)0));
        _desktop.Device.Unmap(_capture.Cut);
    }
}
