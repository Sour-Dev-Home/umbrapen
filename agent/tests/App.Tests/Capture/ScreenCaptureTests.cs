#if DEBUG
using System.Runtime.InteropServices;
using Umbrapen.Core.Pen;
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
            (pixels, stride) =>
            {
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
        Assert.True(_capture.Read((_, _) => _desktop.Steps.Add("read"), out _));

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

        var failure = Assert.Throws<InvalidOperationException>(() => _capture.Read(NothingToRead, out _));

        Assert.Equal(step, failure.Message);
        Assert.False(_desktop.IsHeld);
        // Without a map nobody can clear it. It goes with the capture, which the failure ends.
        if (step == "release")
        {
            Assert.Equal(["map", "release", "unmap"], _desktop.Steps);
            AssertCutIsEmpty();
        }

        _capture.Dispose();
        Assert.Equal(0, _desktop.Leaked);
    }

    [Fact]
    public void A_wait_is_short_and_nothing_new_is_no_loss()
    {
        _desktop.Result = FakeDesktop.WaitTimeout;

        Assert.False(_capture.WaitForChange(out var loss));

        Assert.Null(loss);
        Assert.Equal(100, _desktop.WaitedMs);
        Assert.False(_capture.Read(NothingToRead, out loss));
        Assert.Null(loss);
        _desktop.Result = 0;
        Assert.True(_capture.WaitForChange(out _));
        Assert.Equal((2, 1), (_desktop.Asked, _opened));
    }

    [Fact]
    public void A_mouse_that_moved_is_no_new_picture()
    {
        Assert.True(_capture.WaitForChange(out _));
        Assert.True(_capture.Read((_, _) => { }, out _));
        _desktop.Info = new FrameInfo { LastMouseUpdateTime = 5 };

        Assert.False(_capture.WaitForChange(out var loss));

        Assert.Null(loss);
        Assert.False(_desktop.IsHeld);
        Assert.False(_capture.Read(NothingToRead, out loss));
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
        Assert.True(_capture.Read((_, _) => { }, out _));
        _desktop.Result = result;

        Assert.False(_capture.WaitForChange(out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        // Access that comes back changes nothing: nobody asks Windows again.
        _desktop.Result = 0;
        Assert.False(_capture.WaitForChange(out loss));
        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(_capture.Read(NothingToRead, out loss));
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
        Assert.True(_capture.Read((_, _) => { }, out loss));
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
        Assert.True(_capture.Read((_, _) => { }, out _));
        _desktop.Info = new FrameInfo { LastPresentTime = presentTime, ProtectedContentMaskedOut = 1 };

        Assert.Equal(isPicture, _capture.WaitForChange(out var loss));

        Assert.Null(loss);
        Assert.Equal(isPicture, _capture.Read((_, _) => { }, out loss));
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

        Assert.False(capture.Read(NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(desktop.IsHeld);
    }

    [Fact]
    public void An_agreed_area_that_is_not_on_the_monitor_is_not_read()
    {
        using var capture = Capture(Agreed with { Area = new PenRegion(Monitor.Left + 60, Monitor.Top, 10, 10) });
        Assert.True(capture.WaitForChange(out _));

        Assert.False(capture.Read(NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
    }

    [Fact]
    public void A_picture_that_Windows_took_away_meanwhile_is_not_read()
    {
        _desktop.Paint((_, _) => Outside);
        Assert.True(_capture.WaitForChange(out _));
        _desktop.ReleaseResult = FakeDesktop.AccessLost;

        Assert.False(_capture.Read(NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.Equal(["map", "release", "unmap"], _desktop.Steps);
        AssertCutIsEmpty();
    }

    [Fact]
    public void A_graphics_card_that_is_gone_before_the_copy_is_read_loses_the_screen()
    {
        Assert.True(_capture.WaitForChange(out _));
        _desktop.MapResult = unchecked((int)0x887A_0005); // DXGI_ERROR_DEVICE_REMOVED

        Assert.False(_capture.Read(NothingToRead, out var loss));

        Assert.Equal(PictureLoss.Unknown, loss);
        Assert.False(_desktop.IsHeld);
        Assert.Equal(["map", "release"], _desktop.Steps);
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
            (pixels, _) =>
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
            Assert.True(_capture.Read((_, _) => { }, out _));

        _capture.Dispose();
        _capture.Dispose();

        Assert.Equal(1, _desktop.Ends);
        Assert.False(_desktop.IsHeld);
        Assert.Equal(0, _desktop.Leaked);
    }

    private static void NothingToRead(ReadOnlySpan<byte> pixels, int stride) => Assert.Fail("Read all the same.");

    private unsafe void AssertCutIsEmpty()
    {
        Assert.Equal(0, _desktop.Device.Map(_capture.Cut, out var pixels, out var stride));
        for (var y = 0; y < Agreed.Area.Height; y++)
            Assert.False(new Span<byte>((byte*)pixels + (y * stride), Agreed.Area.Width * 4).ContainsAnyExcept((byte)0));
        _desktop.Device.Unmap(_capture.Cut);
    }
}
#endif
