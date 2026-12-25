using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Tests.Shared;
#if DEBUG
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;
#endif

namespace Umbrapen.Session.Tests.Rough;

/// <summary>Hours at the iPad, by a made-up clock: what the agent holds in memory doesn't grow with the time.</summary>
public sealed class LongDrawingTests
{
    private const long Ms = RoughAgent.Ms;
    private const long Minute = 60 * RoughAgent.Second;

    // A pair of lists or queues may be larger at one look than at another. Hours of samples would be megabytes.
    private const long SlackBytes = 16 * 1024;

    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];

    public static TheoryData<int> Seeds => LongRun.Seeds(1);

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Two_hours_of_drawing_with_taps_moved_views_and_lost_connections_hold_no_more_than_ten_minutes(int seed)
    {
        const long StepUs = 4 * Ms;
        const int Minutes = 120;
        var random = new Random(seed);
        using var agent = new RoughAgent(new PenRegion(0, 0, RoughIPad.Numbers, RoughIPad.Numbers));
        var wifi = new MadeUpWifi(agent, random) { Weather = new Weather(Delay: 3, Jitter: 4) };
        using var iPad = new RoughIPad(agent, wifi, random, Id, aheadUs: 1L << 50);
        var losses = 0;
#if DEBUG
        agent.Pen.Watch = agent.Server.Watch = new StrokeWatch((_, _) => losses++, _ => { });
#endif
        var (early, moves, view) = (0L, 0, agent.Pen.View);
        for (var minute = 1; minute <= Minutes; minute++)
        {
            for (var us = 0L; us < Minute; us += StepUs)
            {
                agent.Step(StepUs);
                wifi.Deliver();
                iPad.Step();
                iPad.Drawing.Look();
                if (agent.Pen.View is { } now && now != view)
                {
                    moves += now.Shown.Width < RoughIPad.Numbers ? 1 : 0;
                    view = now;
                }

                if (us % (500 * Ms) == 0)
                    UseFingers(iPad, us % RoughAgent.Second == 0);
            }

            Assert.Null(iPad.Drawing.Mistake);
            if (minute % 7 == 0)
                iPad.StartAgain();
            if (minute == 10)
                early = Weight.Of(agent.Server, agent.Pen, agent.Delay, agent.Taps);
        }

        var late = Weight.Of(agent.Server, agent.Pen, agent.Delay, agent.Taps);
        Assert.True(early > 1_000, $"Only {early} bytes were found, so little was measured");
        Assert.InRange(late, 0, early + SlackBytes);
        Assert.InRange(iPad.Connections, Minutes / 7, (Minutes / 7) + 1);
        // Only where a connection was lost may a stroke have a gap.
        Assert.True(iPad.Drawing.StrokesBegun > 10 * Minutes, $"Only {iPad.Drawing.StrokesBegun} strokes");
        Assert.InRange(iPad.Drawing.Whole, iPad.Drawing.StrokesBegun * 98 / 100, iPad.Drawing.StrokesBegun);
        Assert.InRange(losses, 0, 2 * iPad.Connections);
        Assert.True(agent.Keyboard.Sent > Minutes, $"Only {agent.Keyboard.Sent} taps counted");
        Assert.True(moves > Minutes, $"The view was moved only {moves} times");

        static void UseFingers(RoughIPad iPad, bool taps)
        {
            if (taps)
            {
                iPad.Send(seq => new Message.ButtonEvent(
                    seq, iPad.NowUs, ButtonKind.TwoFingerTap, ButtonPhase.Ended));
            }
            else if (iPad.RestsFor(60 * Ms))
            {
                // To a part and back before the next stroke, whose places count for the whole monitor.
                iPad.Send(seq => new Message.WantedView(seq, iPad.NowUs, 0.3f, 0.2f, 0.4f));
                iPad.Send(seq => new Message.WantedView(seq, iPad.NowUs, 0, 0, 1));
            }
        }
    }

#if DEBUG
    [Fact]
    public void Hours_of_mirroring_with_lost_connections_hold_no_more_than_ten_minutes()
    {
        using var iPad = new MirroredIPad();
        var (early, minutes) = (0L, 240 * LongRun.Times);
        for (var minute = 1; minute <= minutes; minute++)
        {
            for (var second = 0; second < 60; second++)
            {
                iPad.Show();
                iPad.Stroke();
                iPad.Undo();
                Assert.True(iPad.Sends(2));
                iPad.Pass(600);
                _ = iPad.Client!.Messages();
            }

            if (minute % 7 == 0)
            {
                iPad.Drop();
                iPad.Return();
                iPad.TakeOffer();
            }

            if (minute == 10)
                early = Weight.Of(iPad.Server, iPad.Pen);
        }

        Assert.Equal(MirrorState.Running, iPad.Server.MirrorState);
        Assert.True(early > 1_000, $"Only {early} bytes were found, so little was measured");
        Assert.InRange(Weight.Of(iPad.Server, iPad.Pen), 0, early + SlackBytes);
        Assert.True(iPad.Contacts > 60 * minutes);
    }
#endif
}
