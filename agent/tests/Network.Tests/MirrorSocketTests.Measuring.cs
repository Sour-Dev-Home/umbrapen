#if DEBUG
using System.Text.RegularExpressions;
using Umbrapen.Core.Delay;

namespace Umbrapen.Network.Tests;

/// <summary>The figures of the picture connection. A release has none.</summary>
public sealed partial class MirrorSocketTests
{
    [Fact]
    public async Task The_stages_of_a_picture_are_timed()
    {
        using var mirror = await Mirror.StartAsync();
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();
        await mirror.AnswerAsync();
        mirror.Later(20);
        await mirror.ReceiveAsync();
        // The answer and the second picture cross: the agent may still be handling it.
        await Listening.Eventually(() => mirror.Timings.CountOf(MirrorStage.Answered) > 0);
        var text = mirror.Timings.Text();
        foreach (var stage in new[] { "Make", "Compress", "Seal", "Send" })
            Assert.Contains(stage, text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_picture_is_described_and_each_turn_without_one_says_why()
    {
        using var mirror = await Mirror.StartAsync();
        mirror.Pictures.Facts = new PictureFacts(PresentedUs: mirror.Listening.World.NowMicros - (5 * Ms), Frames: 2);
        await mirror.OpenAsync();
        await mirror.ReceiveAsync();

        // The clock stands still.
        await Listening.Eventually(() => Shows("not due yet 1, no room 0, nothing new 0 "));
        Assert.True(Shows("\nWaited since the last change: p50 5.0, p95 5.0 ms, 1\n"));
        Assert.True(Shows("\nScreen frames in one picture: one 0 %, two 100 %, more 0 %, 1\n"));
        mirror.Later(17);
        await mirror.ReceiveAsync();
        await Listening.Eventually(() => Shows("not due yet 2, "));
        mirror.Later(17);
        await Listening.Eventually(() => Shows("not due yet 2, no room 1, nothing new 0 "));
        // Asked to draw, it finds nothing new, and later Windows says so at once.
        mirror.Pictures.IsStill = true;
        await mirror.AnswerAsync();
        await Listening.Eventually(() => Shows("not due yet 3, no room 1, nothing new 1 "));
        mirror.Pictures.HasNothingNew = true;
        mirror.Later(17);
        await Listening.Eventually(() => Shows("nothing new 2 "));
        // The thread goes on turning, and that adds nothing.
        await Task.Delay(Settle, Listening.Patience());
        Assert.True(Shows("not due yet 3, no room 1, nothing new 2 "));
        Assert.True(Shows("\nMake: [^\n]* 2\n"));

        bool Shows(string pattern) => Regex.IsMatch(mirror.Timings.Text(), pattern);
    }

    [Theory]
    [InlineData(true)] // Asked to draw.
    [InlineData(false)] // While it waits for a change.
    public async Task Without_a_known_view_no_turn_says_that_there_is_nothing_new(bool isAsked)
    {
        using var mirror = await Mirror.StartAsync();
        (mirror.Pictures.KnowsView, mirror.Pictures.IsStill) = (false, true);
        var waits = 0;
        mirror.Pictures.WhileWaiting = () => Interlocked.Increment(ref waits);
        mirror.Pictures.HasNothingNew = !isAsked;

        await mirror.OpenAsync();
        await Listening.Eventually(() => isAsked ? mirror.Pictures.Asked == 1 : Volatile.Read(ref waits) > 3);
        await Task.Delay(Settle, Listening.Patience());

        Assert.DoesNotMatch("nothing new [1-9]", mirror.Timings.Text());
    }

    [Fact]
    public async Task What_went_is_told_apart_and_counted_with_and_without_its_padding()
    {
        var (mirror, pictures, iPad) = await WithCanvasAsync();
        using var _ = mirror;
        for (var i = 0; i < 39; i++)
        {
            pictures.Change(Dot, 1);
            await NextAsync(mirror, iPad);
            await mirror.AnswerAsync();
        }

        await Listening.Eventually(() => mirror.Timings.Text().Contains("Tiles answered: ", StringComparison.Ordinal));
        var text = mirror.Timings.Text();
        // One whole one and 39 of one tile: 64 by 64 pixels of 4 bytes, and 16 bytes before them.
        Assert.Contains("\nSent whole: 2 %, only what changed: 98 %, about 40\n", text, StringComparison.Ordinal);
        Assert.Contains(
            "\nSize of only what changed: p50 17, p95 17 KB, filled up to p50 32, p95 32 KB", text, StringComparison.Ordinal);
        Assert.Contains(
            "\nPieces in one packet: p50 1, p95 1, covering p50 5.0, p95 5.0 % of the picture", text,
            StringComparison.Ordinal);
        Assert.Contains("\nBetween pictures: ", text, StringComparison.Ordinal);
    }
}
#endif
