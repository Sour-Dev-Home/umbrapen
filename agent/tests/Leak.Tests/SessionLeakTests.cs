#if DEBUG
using System.Security.Cryptography;
using Umbrapen.App;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Leak.Tests;

/// <summary>Strokes, connections and pairings, from the iPad's packets to a made-up pen device.</summary>
public sealed class SessionLeakTests
{
    [Fact]
    public void Strokes_leave_nothing_behind()
    {
        using var desk = new Desk();
        using var pairing = desk.Asks();
        using var client = desk.Connect(desk.Allow(pairing));
        // A stroke has ten samples. Keeping even one of them would be over the first limit.
        using var growth = new Growth(bytesEach: 30, nativeBytesEach: 1_500)
        {
            Links = () => Subscribers.Of(desk.Window, desk.Window.Pen),
        };
        var strokes = 0;

        growth.AssertNone(few: 500, number =>
        {
            strokes++;
            // Now and then one whose start is lost, which goes to the event log, and the fingers.
            desk.Stroke(client, isWhole: number % 50 != 0);
            if (number % 10 == 0)
                desk.UseFingers(client);
        });

        // The controls: all of it reached the pen, the keyboard and the watch for lost strokes.
        Assert.True(desk.Device.Taken > 9 * strokes, $"Only {desk.Device.Taken} for {strokes} strokes");
        Assert.InRange(desk.Keyboard.Sent, strokes / 10, strokes);
        Assert.InRange(desk.Lost, strokes / 50, strokes / 10);
    }

    [Fact]
    public void Pairings_connections_refusals_and_removals_leave_nothing_behind()
    {
        using var desk = new Desk();
        // Less than one key, name and session would take.
        using var growth = new Growth(bytesEach: 300, nativeBytesEach: 100_000)
        {
            Links = () => Subscribers.Of(desk.Window, desk.Window.Pen, desk.Server),
        };

        growth.AssertNone(few: 9, _ =>
        {
            using (var refused = growth.Watch(desk.Asks()))
            {
                desk.Window.Answer(allow: false);
                // As the port says of every connection that ends. The others below go with the iPad that is removed.
                desk.Server.Ended(refused);
            }

            using var pairing = growth.Watch(desk.Asks());
            var key = growth.Watch(desk.Allow(pairing));
            using var first = growth.Watch(desk.Connect(key));
            desk.Stroke(first);
            // The same iPad again, before the PC knows that the first connection is gone.
            using var second = growth.Watch(desk.Connect(key));
            desk.Stroke(second);
            SendBroken(desk, key, growth);
            // Nobody answers any more.
            desk.Later(4_000);
            Assert.False(desk.Window.IsConnected);

            using var third = growth.Watch(desk.Connect(key));
            desk.Window.SetPaused(true);
            desk.Window.SetPaused(false);
            desk.Later(3_000);
            desk.AddOnAPublicNetwork();
            desk.Window.Remove(Assert.Single(desk.Window.Devices));
            Assert.Empty(desk.Window.Devices);
            desk.Later(1_000);
        });
    }

    /// <summary>A wrong secret, an unknown iPad, noise, and a handshake that nobody finishes.</summary>
    private static void SendBroken(Desk desk, Message.PairingKey key, Growth growth)
    {
        var (id, secret) = (key.KeyId.ToArray(), key.Key.ToArray());
        var senders = new[] { (id, new byte[32]), (RandomNumberGenerator.GetBytes(16), secret), (id, secret) };
        foreach (var (sender, says) in senders)
        {
            using var broken = growth.Watch(new TestClient(sender, says));
            desk.Server.Receive(broken.Init, broken);
            // A late packet of it.
            desk.Server.Receive(RandomNumberGenerator.GetBytes(60), broken);
        }
    }
}
#endif
