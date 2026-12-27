#if DEBUG
using Umbrapen.Core.Delay;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>One mirroring's connection, counters and limits (spec-v0 §5, "Mirroring"; ADR 0016).</summary>
public sealed class MirroringTests : IDisposable
{
    private const long Ms = World.Ms;

    private readonly World _world = new();
    private readonly MirrorAgreement _agreement;
    private readonly Mirroring _mirroring;
    private readonly PictureChannel _client;
    private readonly object _connection = new();
    private readonly byte[] _packet = new byte[2_000];
    private readonly MirrorTimings _timings = new();
    private uint _seq;

    public MirroringTests()
    {
        _agreement = new MirrorAgreement(new byte[16], _world.Reach!.Value, stops: 0, _world.NowMicros);
        _mirroring = Mirroring.Create(_world, _timings, _agreement, out var agentKey, out var clientKey);
        _client = PictureChannel.ForClient(_mirroring.Number, agentKey, clientKey);
    }

    public void Dispose() => _client.Dispose();

    [Fact]
    public void The_interval_counts_from_when_a_picture_was_begun_not_from_its_sealing()
    {
        Bind();
        var fromUs = _world.NowMicros;
        _mirroring.Drawing(fromUs);
        _world.NowMicros += 12 * Ms; // Making and compressing.
        Assert.True(SendPicture(fromUs));

        Assert.False(_mirroring.MayMakePicture(fromUs + 16_665));
        Assert.True(_mirroring.MayMakePicture(fromUs + 16_666));
    }

    [Fact]
    public void Only_pictures_are_timed_as_answered()
    {
        Bind();
        Assert.True(Send());
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));
        Assert.Equal(0, _timings.CountOf(MirrorStage.Answered));

        // A keep-alive behind a picture, and a picture behind a keep-alive.
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(Send());
        Assert.True(_mirroring.TryReceive(Shown(2), _connection));
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(_mirroring.TryReceive(Shown(3), _connection));
        Assert.True(_mirroring.TryReceive(Shown(4), _connection));

        Assert.Equal(2, _timings.CountOf(MirrorStage.Answered));
    }

    [Fact]
    public void Only_a_keep_alive_that_went_alone_is_timed_and_apart_from_the_pictures()
    {
        Bind();
        // Alone.
        Assert.True(Send());
        Later(8);
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));
        // Behind a picture, whose way it shares.
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(Send());
        Later(30);
        Assert.True(_mirroring.TryReceive(Shown(2), _connection));
        Assert.True(_mirroring.TryReceive(Shown(3), _connection));
        // A backdrop is as large as a picture.
        Assert.True(_mirroring.TrySeal(World.Picture(), new byte[64], pictureFromUs: null, out _));
        Later(30);
        Assert.True(_mirroring.TryReceive(Shown(4), _connection));

        var text = _timings.Text();

        Assert.Contains("\nKeep-alive answered: p50 8.0, p95 8.0 ms, 1", text, StringComparison.Ordinal);
        Assert.Equal(1, _timings.CountOf(MirrorStage.Answered));
    }

    [Fact]
    public void It_says_whether_a_picture_is_not_due_or_has_no_room()
    {
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros, out var why));
        Assert.Null(why);
        Bind();
        Assert.True(_mirroring.MayMakePicture(_world.NowMicros, out why));
        Assert.Null(why);

        _mirroring.Drawing(_world.NowMicros);
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(SendPicture(_world.NowMicros));

        // There is no room either, but that holds nothing up yet.
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros + 16_665, out why));
        Assert.Equal(MirrorSkip.NotDue, why);
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros + 16_666, out why));
        Assert.Equal(MirrorSkip.NoRoom, why);
        _mirroring.End();
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros + 16_666, out why));
        Assert.Null(why);
    }

    [Fact]
    public void Pictures_a_second_are_shown_without_the_still_times()
    {
        Bind();
        ulong shown = 0;
        // 50 a second, five seconds of stillness, and 50 a second again.
        foreach (var gapMs in new[] { 20, 20, 20, 5_000, 20, 20 })
        {
            Later(gapMs);
            Assert.True(SendPicture(_world.NowMicros));
            Assert.True(_mirroring.TryReceive(Shown(++shown), _connection));
        }

        Assert.Contains("\nPictures a second while moving: 50.0", _timings.Text(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_packet_that_opens_binds_the_connection()
    {
        Assert.True(_mirroring.CanBind);

        Assert.True(_mirroring.TryReceive(Shown(0), _connection));

        Assert.False(_mirroring.CanBind);
        Assert.False(_mirroring.IsEnded);
    }

    [Fact]
    public void Another_connection_never_reaches_the_channel()
    {
        Bind();
        Send();
        var answer = Shown(1);

        Assert.False(_mirroring.TryReceive(answer, new object()));
        Assert.False(_mirroring.TryReceive(new byte[40], new object()));

        // The counter wasn't used up and nothing ended: the bound connection still delivers the same bytes.
        Assert.False(_mirroring.IsEnded);
        Assert.True(_mirroring.TryReceive(answer, _connection));
    }

    [Fact]
    public void A_stranger_cannot_spend_the_offer()
    {
        var right = Shown(0);
        var altered = (byte[])right.Clone();
        altered[^1] ^= 1;

        Assert.False(_mirroring.TryReceive(altered, new object()));
        Assert.False(_mirroring.TryReceive(new byte[40], new object()));

        Assert.True(_mirroring.TryReceive(right, _connection));
    }

    [Theory]
    [InlineData(3UL)] // Above what was sent.
    [InlineData(1UL)] // Not further.
    [InlineData(0UL)] // Back.
    public void A_wrong_count_ends_it(ulong shown)
    {
        Bind();
        Send();
        Send();
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));

        Assert.False(_mirroring.TryReceive(Shown(shown), _connection));

        Assert.True(_mirroring.IsEnded);
    }

    [Fact]
    public void A_count_above_what_was_sent_ends_it()
    {
        Bind();

        Assert.False(_mirroring.TryReceive(Shown(1), _connection));

        Assert.True(_mirroring.IsEnded);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_replayed_or_altered_packet_ends_it(bool replayed)
    {
        Bind();
        Send();
        var answer = Shown(1);
        if (replayed)
            Assert.True(_mirroring.TryReceive(answer, _connection));
        else
            answer[^1] ^= 1;

        Assert.False(_mirroring.TryReceive(answer, _connection));

        Assert.True(_mirroring.IsEnded);
    }

    [Fact]
    public void A_packet_that_opens_but_cannot_be_decoded_ends_it()
    {
        Bind();

        Assert.False(_mirroring.TryReceive(Seal([1, 2, 3]), _connection));

        Assert.True(_mirroring.IsEnded);
    }

    [Fact]
    public void No_more_than_two_are_on_their_way()
    {
        Bind();
        Assert.True(Send());
        Assert.True(Send());

        Later(2_000);

        Assert.False(Send());
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros));
        Assert.False(_mirroring.KeepAliveDue(_world.NowMicros));
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));
        Assert.True(Send());
        Assert.False(Send());
    }

    [Fact]
    public void A_newer_backdrop_waits_for_half_a_second_and_for_every_answer()
    {
        Bind();
        Assert.False(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.None));
        Assert.True(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.Stale));
        var madeUs = _world.NowMicros;
        _mirroring.DrawingBackdrop(madeUs);
        // It took a picture's turn.
        Assert.False(_mirroring.MayMakePicture(madeUs + 16_665));
        Assert.True(_mirroring.MayMakePicture(madeUs + 16_666));
        Assert.True(Send());

        Later(500);
        Assert.False(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.Stale));
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));

        Assert.False(_mirroring.BackdropDue(madeUs + (500 * Ms) - 1, BackdropNeed.Stale));
        Assert.True(_mirroring.BackdropDue(madeUs + (500 * Ms), BackdropNeed.Stale));
    }

    [Fact]
    public void A_missing_backdrop_goes_beside_one_that_is_unanswered_and_not_beside_two()
    {
        Assert.False(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.Missing));
        Bind();
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.Missing));
        Assert.False(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.Stale));
        Assert.True(Send());

        Assert.False(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.Missing));

        _mirroring.End();
        Assert.False(_mirroring.BackdropDue(_world.NowMicros, BackdropNeed.Missing));
    }

    [Fact]
    public void A_backdrop_that_the_iPad_shows_does_not_give_the_pen_back()
    {
        Bind();
        Later(600_000);
        _agreement.WentDark(_world.NowMicros);
        _agreement.Touched(_world.NowMicros, _world.NowMicros);
        Assert.True(_agreement.HoldsInput(_world.NowMicros));
        // Even when it is handed over as a picture of the view: its own header counts.
        Assert.True(_mirroring.TrySeal(World.Picture(view: 0), _packet, _world.NowMicros, out _));

        Assert.True(_mirroring.TryReceive(Shown(1), _connection));

        Assert.True(_agreement.HoldsInput(_world.NowMicros));
        Assert.False(_agreement.HasShown);
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(_mirroring.TryReceive(Shown(2), _connection));
        Assert.False(_agreement.HoldsInput(_world.NowMicros));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)] // It says nothing, but it is answered all the same.
    public void Tiles_that_the_iPad_shows_do_not_give_the_pen_back(bool hasPieces)
    {
        Bind();
        Later(600_000);
        _agreement.WentDark(_world.NowMicros);
        _agreement.Touched(_world.NowMicros, _world.NowMicros);
        Assert.True(_agreement.HoldsInput(_world.NowMicros));
        Assert.True(SendTiles(hasPieces));

        Assert.True(_mirroring.TryReceive(Shown(1), _connection));

        Assert.True(_agreement.HoldsInput(_world.NowMicros));
        Assert.False(_agreement.HasShown);
        Assert.True(SendPicture(_world.NowMicros));
        Assert.True(_mirroring.TryReceive(Shown(2), _connection));
        Assert.False(_agreement.HoldsInput(_world.NowMicros));
    }

    [Fact]
    public void Tiles_are_timed_apart_from_whole_pictures()
    {
        Bind();
        for (var i = 0ul; i < 20; i++)
        {
            Assert.True(SendPicture(_world.NowMicros));
            Later(30);
            Assert.True(_mirroring.TryReceive(Shown((2 * i) + 1), _connection));
            Assert.True(SendTiles());
            Later(10);
            Assert.True(_mirroring.TryReceive(Shown((2 * i) + 2), _connection));
        }

        var text = _timings.Text();
        Assert.Contains("\nAnswered: p50 30.0, p95 30.0 ms, 20", text, StringComparison.Ordinal);
        Assert.Contains("\nTiles answered: p50 10.0, p95 10.0 ms, 20", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Nothing_is_sent_before_the_iPad_has_opened_the_connection()
    {
        Assert.False(_mirroring.MayMakePicture(_world.NowMicros));
        Assert.False(Send());
    }

    [Fact]
    public void Three_seconds_without_an_answer_end_it()
    {
        Bind();
        Send();

        Assert.False(_mirroring.IsOver(_world.NowMicros + (3_000 * Ms)));
        Assert.True(_mirroring.IsOver(_world.NowMicros + (3_001 * Ms)));

        // A late answer doesn't revive it.
        Later(3_001);
        Assert.False(_mirroring.TryReceive(Shown(1), _connection));
        Assert.True(_mirroring.IsEnded);
    }

    [Fact]
    public void An_answer_to_the_first_of_two_leaves_the_second_its_own_three_seconds()
    {
        Bind();
        Send();
        Later(1_000);
        Send();
        Later(1_000);
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));

        Later(2_000);
        Assert.False(_mirroring.IsOver(_world.NowMicros));
        Later(1);

        Assert.True(_mirroring.IsOver(_world.NowMicros));
    }

    [Fact]
    public void A_still_screen_stays_on_with_a_keep_alive_every_second()
    {
        Bind();
        for (ulong shown = 1; shown <= 30; shown++)
        {
            Later(1_000);
            Assert.True(_mirroring.KeepAliveDue(_world.NowMicros));
            Assert.True(Send());
            Assert.False(_mirroring.KeepAliveDue(_world.NowMicros));
            Assert.True(_mirroring.TryReceive(Shown(shown), _connection));
        }

        Later(60_000);
        Assert.False(_mirroring.IsOver(_world.NowMicros));
    }

    [Fact]
    public void An_offer_nobody_takes_is_over_after_ten_seconds()
    {
        Later(10_000);
        Assert.False(_mirroring.IsOver(_world.NowMicros));

        Later(1);
        Assert.True(_mirroring.IsOver(_world.NowMicros));
        Assert.False(_mirroring.TryReceive(Shown(0), _connection));
    }

    [Fact]
    public void Without_ticks_nothing_is_sealed_or_taken_after_a_second()
    {
        Bind();
        _world.NowMicros += 1_000 * Ms;
        Assert.False(_mirroring.MustStop(_world.NowMicros));
        Assert.True(Send());
        _world.NowMicros += 1 * Ms;

        Assert.True(_mirroring.MustStop(_world.NowMicros));
        Assert.False(Send());
        Assert.False(_mirroring.TryReceive(Shown(1), _connection));

        Assert.True(_mirroring.IsEnded);
    }

    // The sender's own look, so that a window that hangs can't leave pictures without a sign.
    [Fact]
    public void Nothing_is_sealed_after_three_seconds_without_a_look_at_the_sign_and_a_late_look_changes_nothing()
    {
        Bind();
        Assert.True(Send());
        _world.NowMicros += 3_000 * Ms;
        _agreement.Ticked(_world.NowMicros);
        Assert.False(_mirroring.MustStop(_world.NowMicros));
        Assert.True(_mirroring.TryReceive(Shown(1), _connection));
        _world.NowMicros += 1;

        _agreement.SignSeen(_world.NowMicros);

        Assert.True(_mirroring.MustStop(_world.NowMicros));
        Assert.False(Send());
    }

    [Fact]
    public void A_limit_that_passed_is_not_revived_by_a_touch()
    {
        Bind();
        Later((70 * 60_000) - 1);
        Assert.False(_mirroring.IsOver(_world.NowMicros));
        Later(1);
        Assert.True(_mirroring.IsOver(_world.NowMicros));

        _agreement.Touched(_world.NowMicros, _world.NowMicros);

        Assert.True(_mirroring.IsOver(_world.NowMicros));
        Assert.False(Send());
    }

    [Fact]
    public void Paused_is_told_at_once_and_then_every_second_and_no_picture_may_be_made()
    {
        Bind();
        Later(600_000 - 1);
        Assert.True(_mirroring.MayMakePicture(_world.NowMicros));

        Later(1);

        Assert.False(_mirroring.MayMakePicture(_world.NowMicros));
        Assert.True(_mirroring.PausedDue(_world.NowMicros));
        Assert.True(SendPaused());
        Assert.False(_mirroring.PausedDue(_world.NowMicros + 999_999));
        Assert.True(_mirroring.PausedDue(_world.NowMicros + 1_000_000));
    }

    [Fact]
    public async Task Ending_takes_nothing_more_and_wipes_the_keys()
    {
        Bind();
        var answer = Shown(0);

        _mirroring.End();

        Assert.True(_mirroring.IsEnded);
        Assert.False(_mirroring.CanBind);
        Assert.False(Send());
        Assert.False(_mirroring.TryReceive(answer, _connection));
        await Eventually(() => _mirroring.IsWiped && _mirroring.Ended.IsCancellationRequested);
    }

    [Fact]
    public async Task A_mark_without_an_abort_still_aborts_soon()
    {
        // The lift may hang between the two (ADR 0016, "Ending").
        _mirroring.Mark();

        await Eventually(() => _mirroring.Ended.IsCancellationRequested);
    }

    private static async Task Eventually(Func<bool> condition)
    {
        using var patience = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        while (!condition())
            await Task.Delay(10, patience.Token);
    }

    /// <summary>Time passes, the server's ticks go on, and the sign is seen.</summary>
    private void Later(long ms)
    {
        for (var left = ms; left > 0; left -= 1_000)
        {
            _world.NowMicros += Math.Min(left, 1_000) * Ms;
            _agreement.Ticked(_world.NowMicros);
            _agreement.SignSeen(_world.NowMicros);
        }
    }

    private void Bind() => Assert.True(_mirroring.TryReceive(Shown(0), _connection));

    private bool Send() => _mirroring.TrySeal([2], new byte[64], pictureFromUs: null, out _);

    private bool SendPaused() => _mirroring.TrySeal([3], new byte[64], pictureFromUs: null, out _);

    private bool SendPicture(long fromUs) => _mirroring.TrySeal(World.Picture(), new byte[64], fromUs, out _);

    private bool SendTiles(bool hasPieces = true)
    {
        var tiles = new byte[TilesCodec.HeaderBytes + TilesCodec.EntryBytes + 1];
        TilePiece[] pieces = hasPieces ? [new TilePiece(0, 0, 1, 1, 1)] : [];
        var length = TilesCodec.HeaderBytes + (pieces.Length * (TilesCodec.EntryBytes + 1));
        TilesCodec.Encode(new TilesHeader(1, 1), pieces, new byte[pieces.Length], length, tiles);
        return _mirroring.TrySeal(tiles.AsSpan(0, length), _packet, _world.NowMicros, out _);
    }

    private byte[] Shown(ulong shown)
    {
        Span<byte> bytes = stackalloc byte[Codec.MaxMessageBytes];
        return Seal(bytes[..Codec.Encode(new Message.PictureShown(_seq++, shown), bytes)].ToArray());
    }

    private byte[] Seal(byte[] plaintext)
    {
        Assert.True(_client.TrySeal(plaintext, _packet, out var length));
        return _packet[..length];
    }
}
#endif
