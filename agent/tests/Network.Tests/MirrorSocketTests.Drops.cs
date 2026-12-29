using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.WebSockets;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Network.Tests;

/// <summary>
/// Two lost connections within 10 seconds (docs/release-listener-plan.md, step 18), with the limits that people get. The
/// yes, the pen and the minute go by the made-up clock. How long a dead connection keeps its place is real time.
/// </summary>
public sealed partial class MirrorSocketTests
{
    private const long TenSecondsUs = 10_000 * Ms;

    // Every refusal reads like this, for whatever reason.
    private const string NoPlace = "HTTP/1.1 404";

    /// <summary>
    /// Silent is the worst case: the iPad is gone, and Windows hears nothing of it. The old connections of the pen then keep
    /// their places, and the third one of the pen and its pictures need the last two.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task An_iPad_that_is_lost_twice_within_ten_seconds_gets_its_picture_back_each_time(bool isSilent)
    {
        using var desk = new Desk();
        await desk.ConnectAsync();
        desk.SayYes();
        await desk.TakeOfferAsync();
        await desk.SeePictureAsync();
        var agreement = desk.Mirroring.Agreement;
        var fromUs = desk.NowUs;
        var sinceSilent = Stopwatch.StartNew();
        var numbers = new List<uint> { desk.Mirroring.Number };

        for (var drop = 1; drop <= 2; drop++)
        {
            await desk.LoseAllAsync(isSilent);
            await desk.ConnectAsync();
            await desk.TakeOfferAsync();
            // The user can't see yet where the pen would land.
            Assert.True(agreement.HoldsInput(desk.NowUs));
            Assert.False(await desk.DrawsAsync());

            await desk.SeePictureAsync();

            Assert.True(await desk.DrawsAsync());
            Assert.Same(agreement, desk.Mirroring.Agreement);
            Assert.Equal(MirrorState.Running, desk.Server.MirrorState);
            numbers.Add(desk.Mirroring.Number);
        }

        Assert.InRange(desk.NowUs - fromUs, 0, TenSecondsUs - 1);
        Assert.Equal(3, numbers.Distinct().Count());
        // One question, and nothing that ended it.
        Assert.Equal([LogEvent.ScreenStarted], desk.ScreenEvents);
        if (isSilent)
        {
            Assert.True(sinceSilent.Elapsed < new ListenerLimits().IdleTimeout, "This PC is too slow to try this.");
            Assert.StartsWith(NoPlace, await desk.AskForPlaceAsync());
        }

        // Nothing but the present two keeps a place for longer than 10 s, so two more fit then, and no third.
        await desk.UntilTwoMoreFitAsync();
        Assert.StartsWith(NoPlace, await desk.AskForPlaceAsync());
        Assert.False(agreement.IsEnded);
    }

    /// <summary>The pen's session never notices. A silent connection for pictures counts as lost after 3 s.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Pictures_that_are_lost_twice_within_ten_seconds_come_back_and_the_pen_goes_on(bool isSilent)
    {
        using var desk = new Desk();
        await desk.ConnectAsync();
        desk.SayYes();
        await desk.TakeOfferAsync();
        await desk.SeePictureAsync();
        var agreement = desk.Mirroring.Agreement;
        var sessions = desk.Server.Status.Sessions;
        var fromUs = desk.NowUs;

        for (var drop = 1; drop <= 2; drop++)
        {
            await desk.LosePicturesAsync(isSilent);
            Assert.False(await desk.DrawsAsync());

            await desk.TakeOfferAsync();
            await desk.SeePictureAsync();

            Assert.True(await desk.DrawsAsync());
            Assert.Same(agreement, desk.Mirroring.Agreement);
        }

        Assert.InRange(desk.NowUs - fromUs, 0, TenSecondsUs - 1);
        // The very same session of the pen, and no new one.
        Assert.Equal(sessions, desk.Server.Status.Sessions);
        Assert.NotNull(desk.Server.Status.ConnectedKeyId);
        Assert.Equal([LogEvent.ScreenStarted], desk.ScreenEvents);
        // The two lost ones gave their places back at once: the pen's and the pictures' are all that is taken.
        await desk.UntilTwoMoreFitAsync();
        Assert.StartsWith(NoPlace, await desk.AskForPlaceAsync());
    }

    /// <summary>
    /// Then the pictures alone are lost, while dead pens hold the other places and the old pictures' thread takes its time.
    /// An offer before that has ended would be refused, and the iPad doesn't ask twice.
    /// </summary>
    [Fact]
    public async Task A_third_drop_of_the_pictures_alone_is_offered_only_when_the_lost_ones_have_given_their_place_back()
    {
        using var desk = new Desk();
        using var mayEnd = new ManualResetEventSlim();
        await desk.ConnectAsync();
        desk.SayYes();
        await desk.TakeOfferAsync();
        await desk.SeePictureAsync();
        var agreement = desk.Mirroring.Agreement;
        var sinceSilent = Stopwatch.StartNew();
        for (var drop = 1; drop <= 2; drop++)
        {
            await desk.LoseAllAsync(isSilent: true);
            await desk.ConnectAsync();
            await desk.TakeOfferAsync();
            await desk.SeePictureAsync();
        }

        desk.AtThreadsEnd = () => mayEnd.Wait(TimeSpan.FromSeconds(30));
        await desk.LosePicturesAsync(isSilent: false);
        // With the 1.2 s that taking an offer may pass, still under the 3 s after which the PC no longer waits.
        await desk.StayAsync(1_500);
        // The mirroring is over, and its connection still counts.
        var answer = await desk.AskForPlaceAsync();
        Assert.True(sinceSilent.Elapsed < new ListenerLimits().IdleTimeout, "This PC is too slow to try this.");
        Assert.StartsWith(NoPlace, answer);
        Assert.Null(desk.Server.CurrentMirroring);
        Assert.False(await desk.DrawsAsync());

        mayEnd.Set();
        await desk.TakeOfferAsync();
        await desk.SeePictureAsync();

        Assert.True(await desk.DrawsAsync());
        Assert.Same(agreement, desk.Mirroring.Agreement);
        Assert.Equal([LogEvent.ScreenStarted], desk.ScreenEvents);
    }

    /// <summary>A thread that hangs keeps its place for good. The PC waits 3 s for it, and then offers all the same.</summary>
    [Fact]
    public async Task Lost_pictures_that_hang_keep_the_next_ones_away_for_three_seconds()
    {
        using var desk = new Desk();
        using var mayEnd = new ManualResetEventSlim();
        await desk.ConnectAsync();
        desk.SayYes();
        await desk.TakeOfferAsync();
        await desk.SeePictureAsync();
        await desk.StayAsync(2_000);
        desk.AtThreadsEnd = () => mayEnd.Wait(TimeSpan.FromSeconds(30));
        await desk.LosePicturesAsync(isSilent: false);
        desk.Server.Tick();

        await desk.StayAsync(2_900);
        Assert.Null(desk.Server.CurrentMirroring);
        await desk.StayAsync(100);
        Assert.NotNull(desk.Server.CurrentMirroring);

        await desk.TakeOfferAsync();
        await desk.SeePictureAsync();
        Assert.True(await desk.DrawsAsync());
        Assert.False(mayEnd.IsSet);
        mayEnd.Set();
    }

    /// <summary>
    /// The minute begins with the first drop, and only a picture that the iPad has shown ends it. Taking an offer doesn't.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_second_drop_has_a_minute_of_its_own_only_if_a_picture_was_shown_in_between(bool isShown)
    {
        using var desk = new Desk();
        await desk.ConnectAsync();
        desk.SayYes();
        await desk.TakeOfferAsync();
        await desk.SeePictureAsync();
        var agreement = desk.Mirroring.Agreement;

        await desk.LoseAllAsync(isSilent: false);
        var firstUs = desk.NowUs;
        await desk.ConnectAsync();
        await desk.TakeOfferAsync();
        if (isShown)
            await desk.SeePictureAsync();
        await desk.LoseAllAsync(isSilent: false);
        var secondUs = desk.NowUs;
        Assert.InRange(secondUs - firstUs, 1, TenSecondsUs - 1);

        // Each drop was noticed at the time that was noted, and not a tick later.
        var endUs = (isShown ? secondUs : firstUs) + MirrorAgreement.MaxAwayUs;
        desk.Later((endUs - desk.NowUs - 1) / Ms);
        Assert.False(agreement.IsEnded);
        Assert.Equal(MirrorState.Away, desk.Server.MirrorState);
        desk.Later(100);

        Assert.True(agreement.IsEnded);
        Assert.Equal([LogEvent.ScreenStarted, LogEvent.ScreenNotBack], desk.ScreenEvents);
        // The same iPad gets nothing more without a question.
        await desk.ConnectAsync();
        desk.Later(2_000);
        Assert.Null(desk.Server.CurrentMirroring);
    }

    /// <summary>One iPad that connects again and again, and the PC that it draws on.</summary>
    private sealed class Desk : IDisposable
    {
        private readonly Listening _listening = new();
        private readonly ConcurrentQueue<LogEvent> _happened = new();
        private readonly byte[] _buffer = new byte[PictureChannel.MaxFromAgentBytes];
        private readonly List<PictureChannel> _channels = [];
        private ClientWebSocket _pen = null!;
        private TestClient _client = null!;
        private ClientWebSocket _pictures = null!;
        private PictureChannel _channel = null!;
        private uint _answers;

        // The newest one that nobody has taken yet.
        private Message.MirrorOffer? _offer;

        public Desk()
        {
            Server.Happened = _happened.Enqueue;
            Server.EnableMirroring(
                _ =>
                {
                    var pictures = new FakePictures { AtThreadsEnd = () => AtThreadsEnd?.Invoke() };
                    pictures.OpenHere();
                    return pictures;
                },
                () => _listening.World.Reach,
                signSaysSeen: null);
            // Past the first second, during which nothing is offered.
            Later(2_000);
        }

        /// <summary>The last call of every pictures' thread, while its connection still has its place.</summary>
        public Action? AtThreadsEnd { get; set; }

        public SessionServer Server => _listening.Server;

        public Mirroring Mirroring => Server.CurrentMirroring!;

        public long NowUs => _listening.World.NowMicros;

        /// <summary>What the event log would say about the PC's screen.</summary>
        public IEnumerable<LogEvent> ScreenEvents => _happened.Where(
            what => what is LogEvent.ScreenStarted or (>= LogEvent.ScreenPaused and <= LogEvent.ScreenClosed));

        public void Later(long ms)
        {
            for (var left = ms; left > 0; left -= 100)
            {
                _listening.World.NowMicros += Math.Min(left, 100) * Ms;
                Server.Tick();
                Server.SignSeen();
            }
        }

        /// <summary>As <see cref="Later"/>, with a pen that is still there.</summary>
        public async Task StayAsync(long ms)
        {
            for (var left = ms; left > 0; left -= 100)
            {
                Later(Math.Min(left, 100));
                await SayAliveAsync();
            }
        }

        public async Task ConnectAsync()
        {
            _offer = null;
            (_pen, _client) = await _listening.ActivateAsync();
            await Listening.SendAsync(_pen, _client.Seal(seq => new Message.Hello(
                seq, 0, 0, ClientKind.Web, default, 1024, 768)));
            _ = await PenSaysAsync<Message.HelloAck>();
        }

        public void SayYes() => Assert.True(Server.AnswerMirroring(Server.AskToMirror()!, show: true));

        /// <summary>Waits by the made-up clock for the next offer, and opens the connection for its pictures.</summary>
        public async Task TakeOfferAsync()
        {
            // An offer comes at most once a second, and a second after a session that may still be there.
            for (var i = 0; i < 12 && Server.CurrentMirroring is not { CanBind: true }; i++)
                Later(100);
            // Nor before the lost pictures have given their place back, on other threads and in real time. The made-up clock
            // waits for that.
            await Listening.Eventually(() =>
            {
                Server.Tick();
                return Server.CurrentMirroring is { CanBind: true };
            });
            var offer = _offer ?? await PenSaysAsync<Message.MirrorOffer>();
            _offer = null;
            _channel = PictureChannel.ForClient(offer.Mirroring, offer.AgentKey.Span, offer.ClientKey.Span);
            _channels.Add(_channel);
            _answers = 0;
            _pictures = await _listening.OpenAsync(path: "/mirror");
            await AnswerAsync();
            await Listening.Eventually(() => Mirroring.IsConnected);
        }

        /// <summary>The iPad shows a picture, and the PC has heard so.</summary>
        public async Task SeePictureAsync()
        {
            var length = await ReceivePictureAsync();
            var inside = new byte[PictureCodec.MaxBytes];
            Assert.True(_channel.TryOpen(_buffer.AsSpan(0, length), inside, out var insideLength));
            Assert.True(PictureCodec.TryDecode(inside.AsSpan(0, insideLength), out var picture, out _, out _));
            Assert.NotNull(picture);
            await AnswerAsync();
            // The first time nothing was held, so only HasShown tells that the answer was read. A connection that is lost
            // before that ends the yes (spec-v0 §5, "Going on").
            await Listening.Eventually(
                () => Mirroring.Agreement.HasShown && !Mirroring.Agreement.HoldsInput(NowUs));
        }

        /// <summary>The next packet of the pictures' connection, in the buffer. Its length.</summary>
        private async Task<int> ReceivePictureAsync()
        {
            var length = 0;
            while (true)
            {
                var part = await _pictures.ReceiveAsync(_buffer.AsMemory(length), Listening.Patience());
                Assert.Equal(WebSocketMessageType.Binary, part.MessageType);
                length += part.Count;
                if (part.EndOfMessage)
                    return length;
            }
        }

        /// <summary>
        /// Both connections are gone. Returns when half a second has passed, or the PC has noticed. The pen's session isn't
        /// over then: only 3 s of silence end it, or a new one.
        /// </summary>
        /// <param name="isSilent">Nothing closes them: they stay open, and nothing comes any more.</param>
        public async Task LoseAllAsync(bool isSilent)
        {
            if (isSilent)
            {
                Later(500);
                return;
            }

            var mirroring = Mirroring;
            _pen.Abort();
            _pictures.Abort();
            await Listening.Eventually(() => mirroring.IsEnded);
            Server.Tick();
        }

        /// <summary>Only the pictures' connection is gone, and the PC has noticed.</summary>
        public async Task LosePicturesAsync(bool isSilent)
        {
            var mirroring = Mirroring;
            if (!isSilent)
            {
                _pictures.Abort();
                await Listening.Eventually(() => mirroring.IsEnded);
                return;
            }

            // The next picture gets no answer. The 3 s begin when it is sealed, in real time, so the clock waits until it is
            // here: one that is only made may still be sealed much later.
            Later(100);
            _ = await ReceivePictureAsync();
            for (var i = 0; i < 40 && !mirroring.IsEnded; i++)
            {
                Later(100);
                await SayAliveAsync();
            }

            Assert.True(mirroring.IsEnded);
        }

        /// <summary>Whether a frame of the pen reaches Windows.</summary>
        public async Task<bool> DrawsAsync()
        {
            var before = _listening.World.Input.Count;
            await Listening.SendAsync(_pen, _client.Seal(_listening.World.PenFrame));
            await SayAliveAsync();
            return _listening.World.Input.Count > before;
        }

        /// <summary>What the port answers to one more connection of the iPad's. It stays open if it was let in.</summary>
        public async Task<string> AskForPlaceAsync() => (await _listening.UpgradeAsync()).Head;

        /// <summary>
        /// Waits in real time until two more fit at the same time, while the iPad's present session goes on. They stay open.
        /// </summary>
        public async Task UntilTwoMoreFitAsync()
        {
            var patience = Listening.Patience();
            while (true)
            {
                var (first, firstHead) = await _listening.UpgradeAsync();
                var (second, secondHead) = await _listening.UpgradeAsync();
                if (IsIn(firstHead) && IsIn(secondHead))
                    return;
                // One alone would keep its place until its own 10 s are over, and hide that the other never fits.
                first.Dispose();
                second.Dispose();
                await SayAliveAsync();
                await Task.Delay(200, patience);
            }

            static bool IsIn(string head) => head.StartsWith("HTTP/1.1 101", StringComparison.Ordinal);
        }

        public void Dispose()
        {
            _listening.Dispose();
            _channels.ForEach(channel => channel.Dispose());
        }

        /// <summary>Returns once the PC has handled all that the pen's connection sent.</summary>
        private async Task SayAliveAsync()
        {
            var now = (ulong)NowUs;
            await Listening.SendAsync(_pen, _client.Seal(seq => new Message.Pong(seq, now, now, now)));
            await Listening.SendAsync(_pen, _client.Seal(seq => new Message.Ping(seq, now)));
            while ((await PenSaysAsync<Message.Pong>()).PingUs != now)
            {
            }
        }

        private async Task<T> PenSaysAsync<T>()
            where T : Message
        {
            while (true)
            {
                var packet = await Listening.ReceiveAsync(_pen);
                Assert.NotNull(packet);
                var said = _client.Open(packet);
                // An offer can come while the test waits for something else.
                _offer = said as Message.MirrorOffer ?? _offer;
                if (said is T message)
                    return message;
            }
        }

        private async Task AnswerAsync()
        {
            var message = new byte[Codec.MaxMessageBytes];
            var shown = _answers++;
            var length = Codec.Encode(new Message.PictureShown(shown, shown), message);
            var packet = new byte[Datagram.MaxBytes];
            Assert.True(_channel.TrySeal(message.AsSpan(0, length), packet, out var sealedLength));
            await Listening.SendAsync(_pictures, packet[..sealedLength]);
        }
    }
}
