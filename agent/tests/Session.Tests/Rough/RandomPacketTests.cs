using System.Globalization;
using System.Text;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Tests.Sessions;
using Umbrapen.Tests.Shared;

namespace Umbrapen.Session.Tests.Rough;

/// <summary>
/// Random and damaged packets against the whole agent, from strangers and from an iPad that has a key (spec-v0 §3 to
/// §5): no exception, no answer that isn't allowed, no pen that stays down and no large piece of memory.
/// </summary>
public sealed class RandomPacketTests : IDisposable
{
    private const long Ms = RoughAgent.Ms;

    // Far more than any packet needs, and far less than a length or a count from the wire could ask for.
    private const long MostBytesPerPacket = 128 * 1024;

    private static readonly PenRegion Region = new(2560, 360, 1920, 1080);
    private static readonly byte[] Id = [.. Enumerable.Repeat((byte)0xA, 16)];
    private static readonly byte[] Key = [.. Enumerable.Repeat((byte)1, 32)];

    private readonly RoughAgent _agent = new(Region);
    private TestClient _client = new(Id, Key);
    private uint _seq;

    public RandomPacketTests() => _agent.Pair(Id, Key);

    public static TheoryData<int> Seeds => LongRun.Seeds(6);

    public void Dispose()
    {
        _client.Dispose();
        _agent.Dispose();
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Every_damaged_packet_is_dropped_and_changes_nothing(int seed)
    {
        var random = new Random(seed);
        Connect();
        var old = new List<byte[]>();
        for (var i = 0; i < 4_000; i++)
        {
            var good = _client.Seal(seq => Frame(seq, i % 50 == 0 ? PenPhase.Down : PenPhase.Move, (ushort)(i / 50)));
            var bad = old.Count > 0 && random.Next(4) == 0 ? old[random.Next(old.Count)] : Damaged.Copy(good, random);
            var (calls, dropped) = (_agent.Paper.Calls, _agent.Server.DroppedPackets);

            Receive(bad);

            Assert.Equal(dropped + 1, _agent.Server.DroppedPackets);
            Assert.Equal(calls, _agent.Paper.Calls);
            Assert.Empty(_client.Received);

            // The packet itself is still as good as before.
            Receive(good);
            Assert.Equal(dropped + 1, _agent.Server.DroppedPackets);
            Assert.True(_agent.Paper.Calls > calls);
            Assert.True(_agent.Paper.Touches);
            old.Add(good);
            _agent.Pass(10 * Ms);
            AnswerPings();
        }

        AssertThePenComesUp();
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Whatever_an_iPad_with_a_key_sends_the_pen_comes_up_and_the_next_stroke_draws(int seed)
    {
        var random = new Random(seed);
        var late = new List<byte[]>();
        var views = new HashSet<PenRegion?>();
        var (leftDown, injected) = (0, 0L);
        for (var round = 0; round < 40; round++)
        {
            Connect();
            for (var i = 0; i < 400; i++)
            {
                var bytes = AnyMessage.Bytes(random, NextSeq(random), _agent.NowMicros, _agent.Pen.View?.Number ?? 1);
                late.Add(_client.SealBytes(bytes));
                // In the wrong order, some twice and some never.
                if (random.Next(3) != 0)
                {
                    var next = Math.Max(0, late.Count - 1 - (random.Next(4) == 0 ? random.Next(80) : 0));
                    Receive(late[next]);
                    if (random.Next(4) != 0)
                        late.RemoveAt(next);
                }

                if (_agent.Server.Status.ConnectedKeyId is null)
                {
                    // It said goodbye.
                    Assert.False(_agent.Paper.Touches);
                    late.Clear();
                    Connect();
                }

                if (random.Next(4) == 0)
                    _agent.Pass(random.Next(1, 20) * Ms);
                AnswerPings();
            }

            late.Clear();
            views.Add(_agent.Pen.View?.Shown);
            leftDown += _agent.Paper.Touches ? 1 : 0;
            injected += _agent.Delay.Summarise().Injected;
            AssertThePenComesUp();
        }

        Assert.True(_agent.Paper.Contacts > 500, $"Only {_agent.Paper.Contacts} touches, so little was tested");
        Assert.True(leftDown > 0, "The pen was never down when the packets stopped");
        Assert.True(views.Count > 10, $"Only {views.Count} views, so none was moved");
        Assert.True(_agent.Server.UnreadableMessages > 0);
        Assert.True(_agent.Keyboard.Sent > 0);
        Assert.True(injected > 0);
        AssertTheNextStrokeDraws();
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void However_often_fingers_and_buttons_press_40_count_in_10_seconds(int seed)
    {
        var random = new Random(seed);
        Connect();
        var counted = new List<long>();
        for (var i = 0; i < 1_000; i++)
        {
            _agent.Pass(random.Next(5, 16) * 10 * Ms);
            AnswerPings();
            var (nowUs, sent) = (_agent.NowMicros, _agent.Keyboard.Sent);
            _client.Send(_agent.Server, seq => random.Next(2) == 0
                ? new Message.ButtonEvent(
                    seq, (ulong)nowUs, (ButtonKind)random.Next(1, 3), ButtonPhase.Ended)
                : new Message.ToolEvent(seq, (ulong)nowUs, (ToolId)random.Next(1, 3), ButtonPhase.Ended));
            if (_agent.Keyboard.Sent > sent)
                counted.Add(nowUs);
        }

        // Spec-v0 §4 rule 7. About 55 of them would count without the limit, so it is reached and never passed.
        Assert.True(counted.Count > 200, $"Only {counted.Count} counted");
        Assert.All(counted.Zip(counted.Skip(1)), two => Assert.True(two.Second - two.First >= 100 * Ms));
        var fastestUs = counted.Zip(counted.Skip(40)).Min(two => two.Second - two.First);
        Assert.InRange(fastestUs, 10 * RoughAgent.Second, 10_500 * Ms);
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Whatever_a_device_sends_while_it_pairs_it_never_draws_and_its_name_is_safe_to_show(int seed)
    {
        var random = new Random(seed);
        var (asked, saved, cleaned) = (0, 0, 0);
        for (var round = 0; round < 150; round++)
        {
            var secret = _agent.Server.ShowPairingCode();
            using var guest = new TestClient(secret.KeyId, secret.Secret);
            guest.Shake(_agent.Server);
            byte[]? ownId = null;
            for (var i = 0; i < 60; i++)
            {
                var added = _agent.Added;
                var acks = false;
                string? sentName = null;
                byte[] packet;
                switch (random.Next(10))
                {
                    case 0:
                        sentName = _agent.Question is null ? Name(random) : "again";
                        packet = guest.Seal(seq => new Message.DeviceName(seq, sentName));
                        break;
                    case 1 when ownId is not null && random.Next(4) == 0:
                        packet = guest.Seal(seq => new Message.PairingKeyAck(seq, ownId));
                        acks = true;
                        break;
                    default:
                        packet = guest.SealBytes(AnyMessage.Bytes(random, (uint)i, _agent.NowMicros, 1));
                        break;
                }

                _agent.Server.Receive(packet, guest);
                Assert.True(acks || _agent.Added == added, "Saved without the device's answer");
                saved += _agent.Added - added;
                if (_agent.Question is { } question)
                {
                    asked++;
                    cleaned += sentName is not null && !IsHarmless(sentName) ? 1 : 0;
                    AssertSafeToShow(question.DeviceName);
                    if (random.Next(20) == 0)
                        _agent.Server.AnswerPairing(question, random.Next(4) != 0);
                }

                foreach (var message in guest.Messages())
                {
                    Assert.True(message is Message.Pong or Message.Ping or Message.Bye or Message.PairingKey, $"{message}");
                    if (message is Message.PairingKey own)
                        ownId = own.KeyId.ToArray();
                }

                _agent.Pass(random.Next(30) * Ms);
            }
        }

        Assert.Equal(0, _agent.Paper.Contacts);
        Assert.True(asked > 0 && saved > 0, $"Asked {asked} times and saved {saved}, so little was tested");
        Assert.True(cleaned > 10, $"Only {cleaned} names had something to clean");
    }

    [Fact]
    public void A_damaged_handshake_gets_no_answer_and_leaves_no_place_taken()
    {
        var init = _client.Init;
        for (var bit = 0; bit < init.Length * 8; bit++)
        {
            var bad = init.ToArray();
            bad[bit / 8] ^= (byte)(1 << (bit % 8));
            _agent.Server.Receive(bad, _client);
            if (bit / 8 == 1)
            {
                // Another suite of a known key: it is told to update, as spec-v0 §5 has it.
                Assert.Equal(Datagram.Refused(Id, RefusalReason.UpdateRequired), Assert.Single(_client.Received));
                _client.Received.Clear();
            }

            Assert.Empty(_client.Received);
        }

        for (var length = 0; length < 1_300; length++)
        {
            if (length == init.Length)
                continue;
            var bad = init.ToArray();
            Array.Resize(ref bad, length);
            _agent.Server.Receive(bad, _client);
            Assert.Empty(_client.Received);
        }

        // The right one still counts, at once: none of those used up what a device may ask for.
        Shake();
        AssertTheNextStrokeDraws();
    }

    private static void AssertSafeToShow(string name)
    {
        Assert.InRange(name.Length, 1, 64);
        Assert.True(IsHarmless(name), name);
    }

    // Nothing that is invisible, turns the direction or begins a new line. Not asked of the code under test.
    private static bool IsHarmless(string name) => name.EnumerateRunes().All(rune =>
        Rune.GetUnicodeCategory(rune) is not (UnicodeCategory.Control or UnicodeCategory.Format
            or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse
            or UnicodeCategory.OtherNotAssigned));

    private static string Name(Random random)
    {
        var name = "";
        for (var i = random.Next(1, 13); i > 0; i--)
        {
            // Surrogates alone aren't text.
            var rune = random.Next(3) switch
            {
                0 => random.Next(0x20, 0x7F),
                1 => random.Next(0x2000, 0x2100),
                _ => random.Next(0xE000, 0x11_0000),
            };
            name += char.ConvertFromUtf32(rune);
        }

        return name;
    }

    // Now and then one that is far off, as after a wrap or from a program that counts wrongly.
    private uint NextSeq(Random random) => random.Next(200) == 0 ? (uint)random.NextInt64(1L << 32) : _seq++;

    private void Connect()
    {
        // As many key exchanges are allowed again as at the beginning.
        _agent.Pass(3 * RoughAgent.Second);
        _client.Dispose();
        _client = new TestClient(Id, Key);
        Shake();
    }

    private void Shake()
    {
        _seq = 1_000;
        _client.Shake(_agent.Server);
        _client.Send(_agent.Server, seq => new Message.Hello(seq, 0, 0, ClientKind.Web, 0, 1024, 768));
        AnswerPings();
        Assert.NotNull(_agent.Server.Status.ConnectedKeyId);
    }

    private void Receive(byte[] packet)
    {
        var before = GC.GetAllocatedBytesForCurrentThread();
        _agent.Server.Receive(packet, _client);
        Assert.InRange(GC.GetAllocatedBytesForCurrentThread() - before, 0, MostBytesPerPacket);
        Assert.Null(_agent.Paper.Mistake);
    }

    private void AnswerPings()
    {
        if (_client.Received.Count == 0)
            return;
        // Reading them here also checks that they are right.
        foreach (var message in _client.Messages())
        {
            Assert.True(
                message is Message.Ping or Message.Pong or Message.HelloAck or Message.ShownView or Message.Bye,
                $"{message}");
            if (message is Message.Ping ping)
            {
                var now = (ulong)_agent.NowMicros;
                _client.Send(_agent.Server, seq => new Message.Pong(seq, ping.SentUs, now, now));
            }
        }
    }

    private Message.PenFrame Frame(uint seq, PenPhase phase, ushort stroke)
    {
        var now = (ulong)_agent.NowMicros;
        var sample = new PenSample(now, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
        return new Message.PenFrame(seq, stroke, now, new[] { sample }, default, _agent.Pen.View!.Number);
    }

    private void AssertThePenComesUp()
    {
        _agent.Pass(110 * Ms);
        Assert.False(_agent.Paper.Touches);
        _agent.Pass(150 * Ms);
        Assert.Equal(PenContact.OutOfRange, _agent.Paper.Last.Contact);
    }

    private void AssertTheNextStrokeDraws()
    {
        Connect();
        Receive(_client.Seal(seq => Frame(seq, PenPhase.Down, 60_000)));
        // It may hover for 16 ms first (ADR 0014, "The hover before a touch").
        _agent.Pass(20 * Ms);
        Assert.True(_agent.Paper.Touches);
        Receive(_client.Seal(seq => Frame(seq, PenPhase.Up, 60_000)));
        // And then its lift waits, so that the touch lasts at least 16 ms.
        _agent.Pass(20 * Ms);
        Assert.False(_agent.Paper.Touches);
    }
}
