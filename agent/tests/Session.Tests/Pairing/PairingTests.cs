using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Session.Tests.Pairing;

/// <summary>Pairing through the server, from QR code to saved device.</summary>
public sealed class PairingTests : IDisposable
{
    private const long Ms = World.Ms;

    private readonly World _world = new();
    private readonly SessionServer _server;
    private readonly List<TestClient> _clients = [];

    public PairingTests() => _server = new SessionServer(_world, _world, _world, _world);

    public void Dispose()
    {
        _server.Dispose();
        _clients.ForEach(c => c.Dispose());
    }

    [Fact]
    public void A_device_is_saved_only_after_allow_and_its_acknowledgement()
    {
        var client = AskedClient("iPad\u202E");
        var question = Assert.IsType<PairingRequest>(_world.Question);
        Assert.Equal("iPad", question.DeviceName);

        _server.AnswerPairing(question, allow: true);
        Assert.Null(_world.Question);
        var key = Assert.IsType<Message.PairingKey>(Assert.Single(client.Messages()));
        Assert.Empty(_world.Devices);
        client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));

        var device = Assert.Single(_world.Devices);
        Assert.Equal("iPad", device.Name);
        Assert.Equal(key.KeyId.ToArray(), device.KeyId);
        Assert.Equal(key.Key.ToArray(), device.Key);
        using var paired = new TestClient(device.KeyId, device.Key);
        _world.Activate(_server, paired);
        paired.Send(_server, _world.PenFrame);
        Assert.Equal(["PenFrame"], _world.Input);
    }

    [Fact]
    public void Every_pairing_makes_a_new_random_key()
    {
        var first = PairedKey();
        var second = PairedKey();

        Assert.NotEqual(first.Key.ToArray(), second.Key.ToArray());
        Assert.NotEqual(first.KeyId.ToArray(), second.KeyId.ToArray());
        Assert.NotEqual(new byte[32], first.Key.ToArray());
    }

    [Fact]
    public void Deny_ends_the_session_and_saves_nothing()
    {
        var client = AskedClient();

        _server.AnswerPairing(_world.Question!, allow: false);

        Assert.Equal((byte)ByeReason.PairingDenied, Assert.IsType<Message.Bye>(Assert.Single(client.Messages())).Reason);
        Assert.Null(_world.Question);
        client.Send(_server, Name("iPad"));
        Assert.Empty(client.Received);
        Assert.Empty(_world.Devices);
    }

    [Fact]
    public void An_acknowledgement_counts_only_after_allow_and_for_the_right_key()
    {
        var client = AskedClient();
        client.Send(_server, seq => new Message.PairingKeyAck(seq, new byte[16]));
        Assert.Empty(_world.Devices);

        _server.AnswerPairing(_world.Question!, allow: true);
        client.Send(_server, seq => new Message.PairingKeyAck(seq, new byte[16]));

        Assert.Empty(_world.Devices);
    }

    [Fact]
    public void A_pairing_session_never_reaches_the_pen()
    {
        var client = AskedClient();
        AnswerPings(client);

        client.Send(_server, _world.PenFrame);
        client.Send(_server, seq => new Message.EstimateUpdate(seq, 1, 0.5f, float.NaN, float.NaN));
        client.Send(_server, seq =>
            new Message.ButtonEvent(seq, (ulong)_world.NowMicros, ButtonKind.DoubleTap, ButtonPhase.Ended));
        client.Send(_server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 800, 600));

        Assert.Empty(_world.Input);
        Assert.Empty(client.Received);
    }

    [Fact]
    public void Pairing_does_not_disturb_a_device_that_is_drawing()
    {
        Assert.True(_world.TryAdd([.. Enumerable.Repeat((byte)0xA, 16)], new byte[32], "A"));
        using var drawing = new TestClient(_world.Devices[0].KeyId, _world.Devices[0].Key);
        _world.Activate(_server, drawing);

        var client = AskedClient();
        _server.AnswerPairing(_world.Question!, allow: false);

        Assert.Equal(0, _world.Ends);
        drawing.Send(_server, _world.PenFrame);
        Assert.Equal(["PenFrame"], _world.Input);
        Assert.NotEmpty(client.Received);
    }

    [Fact]
    public void Of_two_devices_with_one_code_only_the_first_pairs()
    {
        var qr = _server.ShowPairingCode();
        var first = Client(qr);
        var second = Client(qr);
        first.Shake(_server);
        second.Shake(_server);

        first.Send(_server, Name("first"));
        second.Send(_server, Name("second"));

        Assert.Equal("first", _world.Question!.DeviceName);
        Assert.Empty(second.Received);
        var third = Client(qr);
        _server.Receive(third.Init, third);
        Assert.Equal(Datagram.Refused(qr.KeyId, RefusalReason.CodeAlreadyUsed), Assert.Single(third.Received));
        _world.NowMicros += 121_000 * Ms;
        _server.Receive(third.Init, third);
        Assert.Single(third.Received);
    }

    [Fact]
    public void Only_a_name_spends_the_code()
    {
        var qr = _server.ShowPairingCode();
        var silent = Client(qr);
        silent.Shake(_server);
        silent.Send(_server, seq => new Message.Ping(seq, 1));
        silent.Send(_server, seq => new Message.PairingKeyAck(seq, qr.KeyId));
        Assert.Null(_world.Question);

        var client = Client(qr);
        client.Shake(_server);
        client.Send(_server, Name("iPad"));

        Assert.NotNull(_world.Question);
    }

    [Fact]
    public void A_code_expires_after_2_minutes_even_for_a_waiting_handshake()
    {
        var qr = _server.ShowPairingCode();
        _world.NowMicros += 119_000 * Ms;
        var waiting = Client(qr);
        waiting.Shake(_server);

        _world.NowMicros += 1_001 * Ms;
        waiting.Send(_server, Name("iPad"));
        var late = Client(qr);
        _server.Receive(late.Init, late);

        Assert.Null(_world.Question);
        Assert.Empty(late.Received);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_new_code_or_a_closed_window_ends_everything_of_the_old_one(bool hide)
    {
        var old = _server.ShowPairingCode();
        var asked = Client(old);
        asked.Shake(_server);
        asked.Send(_server, Name("iPad"));
        asked.Received.Clear();
        var question = _world.Question!;

        if (hide)
            _server.HidePairingCode();
        else
            _server.ShowPairingCode();
        Assert.Null(_world.Question);
        _server.AnswerPairing(question, allow: true);
        asked.Received.RemoveAll(d => d[0] == (byte)PacketKind.Sealed);
        var late = Client(old);
        _server.Receive(late.Init, late);

        Assert.Empty(asked.Received);
        Assert.Empty(late.Received);
        Assert.Empty(_world.Devices);
    }

    [Fact]
    public void An_answer_to_an_earlier_question_does_not_allow_a_later_device()
    {
        AskedClient();
        var earlier = _world.Question!;
        var later = AskedClient();

        _server.AnswerPairing(earlier, allow: true);

        Assert.Empty(later.Messages());
        Assert.NotNull(_world.Question);
    }

    [Fact]
    public void The_question_waits_60_s()
    {
        var client = AskedClient();
        for (var second = 1; second <= 60; second++)
            PassSecond(client);
        Assert.NotNull(_world.Question);

        _world.NowMicros += 1;
        _server.Tick();

        Assert.Null(_world.Question);
    }

    [Fact]
    public void An_answer_that_comes_after_the_limit_does_nothing()
    {
        var client = AskedClient();
        var question = _world.Question!;
        _world.NowMicros += 61_000 * Ms;

        _server.AnswerPairing(question, allow: true);

        Assert.DoesNotContain(client.Messages(), m => m is Message.PairingKey);
        Assert.Null(_world.Question);
    }

    [Fact]
    public void The_question_goes_away_when_the_device_does()
    {
        AskedClient();

        _world.NowMicros += 3_001 * Ms;
        _server.Tick();

        Assert.Null(_world.Question);
    }

    [Fact]
    public void The_key_is_sent_every_250_ms_for_5_s_and_then_given_up()
    {
        var client = AskedClient();
        _server.AnswerPairing(_world.Question!, allow: true);
        var first = Assert.IsType<Message.PairingKey>(Assert.Single(client.Messages()));

        var copies = 0;
        for (var step = 1; step <= 50; step++)
        {
            _world.NowMicros += 100 * Ms;
            _server.Tick();
            foreach (var message in client.Messages())
            {
                if (message is Message.Ping ping)
                    _world.Answer(_server, client, ping);
                if (message is Message.PairingKey copy)
                {
                    Assert.Equal(first.Key.ToArray(), copy.Key.ToArray());
                    copies++;
                }
            }
        }

        Assert.InRange(copies, 15, 20);
        _world.NowMicros += 1;
        client.Send(_server, seq => new Message.PairingKeyAck(seq, first.KeyId));
        Assert.Empty(_world.Devices);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_device_that_was_not_saved_is_not_told_that_it_finished(bool storageFails)
    {
        var client = AskedClient();
        _server.AnswerPairing(_world.Question!, allow: true);
        var key = client.Messages().OfType<Message.PairingKey>().Single();
        _world.StorageFails = storageFails;

        if (storageFails)
            client.Send(_server, seq => new Message.PairingKeyAck(seq, key.KeyId));
        else
            _server.HidePairingCode();

        Assert.Equal((byte)ByeReason.PairingDenied, Assert.IsType<Message.Bye>(Assert.Single(client.Messages())).Reason);
        Assert.Empty(_world.Devices);
    }

    [Fact]
    public void A_window_that_reports_no_while_it_closes_does_not_undo_allow()
    {
        var client = AskedClient();
        _world.OnClose = request => _server.AnswerPairing(request, allow: false);

        _server.AnswerPairing(_world.Question!, allow: true);

        Assert.IsType<Message.PairingKey>(Assert.Single(client.Messages()));
    }

    [Fact]
    public void A_pen_that_fails_does_not_leave_the_question_open()
    {
        Assert.True(_world.TryAdd([.. Enumerable.Repeat((byte)0xA, 16)], new byte[32], "A"));
        using var drawing = new TestClient(_world.Devices[0].KeyId, _world.Devices[0].Key);
        _world.Activate(_server, drawing);
        AskedClient();
        _world.PenFails = true;

        Assert.Throws<InvalidOperationException>(_server.Dispose);

        Assert.Null(_world.Question);
    }

    [Fact]
    public void Disposing_the_server_takes_the_question_away()
    {
        AskedClient();

        _server.Dispose();

        Assert.Null(_world.Question);
    }

    private static Func<uint, Message> Name(string name) => seq => new Message.DeviceName(seq, name);

    private TestClient Client(QrSecret qr)
    {
        var client = new TestClient(qr.KeyId, qr.Secret);
        _clients.Add(client);
        return client;
    }

    /// <summary>A device that scanned a new code and is waiting for the user, with the first ping answered.</summary>
    private TestClient AskedClient(string name = "iPad")
    {
        var client = Client(_server.ShowPairingCode());
        client.Shake(_server);
        client.Send(_server, Name(name));
        AnswerPings(client);
        return client;
    }

    private Message.PairingKey PairedKey()
    {
        var client = AskedClient();
        _server.AnswerPairing(_world.Question!, allow: true);
        return client.Messages().OfType<Message.PairingKey>().Single();
    }

    private void PassSecond(TestClient client)
    {
        _world.NowMicros += 1_000 * Ms;
        _server.Tick();
        AnswerPings(client);
    }

    /// <summary>For a device that is still waiting: anything but a ping, above all a key, fails the test.</summary>
    private void AnswerPings(TestClient client)
    {
        foreach (var message in client.Messages())
            _world.Answer(_server, client, Assert.IsType<Message.Ping>(message));
    }
}
