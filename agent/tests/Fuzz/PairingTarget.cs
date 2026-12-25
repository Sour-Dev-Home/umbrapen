using System.Globalization;
using System.Text;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Envelope;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Tests.Rough;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Fuzz;

/// <summary>
/// Up to two devices that saw the same QR code, against the whole server (spec-v0 §5, "Pairing"). Whatever they send,
/// they never move the pen, their names are safe to show, and only one is saved, after the user's yes and its own
/// acknowledgement.
/// </summary>
internal sealed class PairingTarget : IDisposable
{
    public const byte Name = 0;
    public const byte Any = 1;
    public const byte Acknowledge = 2;
    public const byte Answer = 3;
    public const byte Wait = 4;
    public const byte Stranger = 5;
    public const byte OtherDevice = 6;
    private const int Steps = 7;

    // Enough for a pairing with detours; more would only make each run slower.
    private const int MostSteps = 40;

    private readonly RoughAgent _agent = new(new PenRegion(0, 0, 1920, 1080));
    private readonly List<TestClient> _devices = [];
    private readonly byte[] _keyId;
    private readonly byte[] _secret;
    private int _turn;
    private byte[]? _ownKeyId;
    private bool _isAllowed;
    private PairingRequest? _onlyQuestion;

    private PairingTarget()
    {
        _agent.Paper.Drawn = (state, _) =>
            Assert.Equal(PenContact.OutOfRange, state.Contact, "A device without a key moved the pen");
        var shown = _agent.Server.ShowPairingCode();
        (_keyId, _secret) = (shown.KeyId, shown.Secret);
        TakeTurns();
    }

    private TestClient Device => _devices[_turn];

    public static void Run(ReadOnlySpan<byte> input)
    {
        using var target = new PairingTarget();
        var script = new Script(input);
        for (var i = 0; i < MostSteps && !script.IsOver; i++)
        {
            target.Step(ref script);
            target.Check();
        }
    }

    public void Dispose()
    {
        foreach (var device in _devices)
            device.Dispose();
        _agent.Dispose();
    }

    private void Step(ref Script script)
    {
        switch (script.U8() % Steps)
        {
            case Name:
                var name = script.Bytes();
                Receive(Wire.Mended([0, 0x05, 0, 0, 0, 0, 0, 0, (byte)name.Length, .. name]));
                break;
            case Any:
                // With a right time, so that only the pairing itself can keep it from the pen.
                Receive(Wire.Fresh(
                    Wire.Mended(script.Bytes()), (ulong)_agent.NowMicros, _agent.Pen.View?.Number ?? 1));
                break;
            case Acknowledge:
                AcknowledgeKey(script.U8() == 0);
                break;
            case Answer when _agent.Question is { } question:
                var allow = script.U8() % 2 == 0;
                _isAllowed |= allow;
                _agent.Server.AnswerPairing(question, allow);
                break;
            case Wait:
                _agent.Pass(script.U8() * 10 * RoughAgent.Ms);
                break;
            case Stranger:
                SendAsStranger(script.Bytes());
                break;
            case OtherDevice:
                TakeTurns();
                break;
        }
    }

    private void Receive(byte[] message)
    {
        var added = _agent.Added;
        _agent.Server.Receive(Device.SealBytes(message), Device);
        // Its key id is random, so only its own answer can name it.
        Assert.Equal(added, _agent.Added, "Saved without the device's answer");
    }

    private void AcknowledgeKey(bool isRight)
    {
        var id = isRight && _ownKeyId is not null ? _ownKeyId : new byte[16];
        var added = _agent.Added;
        _agent.Server.Receive(Device.Seal(seq => new Message.PairingKeyAck(seq, id)), Device);
        Assert.True(_agent.Added == added || (_isAllowed && id == _ownKeyId), "Saved without a yes and an answer");
        Assert.True(_agent.Added <= 1, "One code saved two devices");
    }

    private void SendAsStranger(byte[] packet)
    {
        var dropped = _agent.Server.DroppedPackets;
        var stranger = new Mailbox();
        _agent.Server.Receive(packet, stranger);
        Assert.Equal(dropped + 1, _agent.Server.DroppedPackets, "Used a packet that nobody sealed");
        Assert.Equal(0, stranger.Packets.Count, "Answered a stranger");
    }

    /// <summary>The other device's turn. It shakes hands when that comes for the first time.</summary>
    private void TakeTurns()
    {
        if (_devices.Count == 2)
        {
            _turn = 1 - _turn;
            return;
        }

        var next = new TestClient(_keyId, _secret);
        _agent.Server.Receive(next.Init, next);
        // None: the code expired. Refused: it was used.
        if (next.Received.Count == 0 || next.Received[0][0] == (byte)PacketKind.Refused)
        {
            next.Dispose();
            return;
        }

        next.Finish(next.Received[0]);
        next.Received.Clear();
        _devices.Add(next);
        _turn = _devices.Count - 1;
    }

    private void Check()
    {
        Assert.Equal(0, _agent.Keyboard.Sent, "Pressed keys while pairing");
        if (_agent.Question is { } question)
        {
            _onlyQuestion ??= question;
            Assert.True(ReferenceEquals(question, _onlyQuestion), "One code asked twice");
            CheckName(question.DeviceName);
        }

        foreach (var device in _devices)
        {
            foreach (var message in device.Messages())
                Read(device, message);
        }
    }

    private void Read(TestClient device, Message message)
    {
        switch (message)
        {
            case Message.Ping ping:
                // The agent then knows the device's clock, without which it would drop input for that alone.
                var now = (ulong)_agent.NowMicros;
                device.Send(_agent.Server, seq => new Message.Pong(seq, ping.SentUs, now, now));
                break;
            case Message.PairingKey own:
                Assert.True(_isAllowed, "Gave a key without a yes");
                Assert.True(_ownKeyId is null || own.KeyId.Span.SequenceEqual(_ownKeyId), "One code gave two keys");
                _ownKeyId ??= own.KeyId.ToArray();
                break;
            default:
                Assert.True(message is Message.Pong or Message.Bye, $"Sent {message.GetType().Name}");
                break;
        }
    }

    // Nothing without a look, nothing that turns the direction or begins a new line, no pile of marks, and no row of
    // spaces that moves the rest out of sight. Written out here too: Clean alone can't tell of a rule that it lost.
    private static void CheckName(string name)
    {
        var marks = 0;
        var showsSomething = false;
        Assert.True(Encoding.UTF8.GetByteCount(name) is > 0 and <= 64, "Name length");
        Assert.True(name.IsNormalized(NormalizationForm.FormC), "Name not in Form C");
        // The window cleans saved names again, and must not show another one than was asked about.
        Assert.True(DeviceNameText.Clean(name) == name, "Name changes when cleaned again");
        Assert.False(name.Contains("  ", StringComparison.Ordinal), "Two spaces in a row in a name");
        foreach (var rune in name.EnumerateRunes())
        {
            var category = Rune.GetUnicodeCategory(rune);
            Assert.False(
                category is UnicodeCategory.Control or UnicodeCategory.Format or UnicodeCategory.LineSeparator
                    or UnicodeCategory.ParagraphSeparator or UnicodeCategory.PrivateUse
                    or UnicodeCategory.OtherNotAssigned,
                $"Shows U+{rune.Value:X}");
            // The Hangul filler, the empty Braille pattern, the grapheme joiner and a variation selector: one of each kind.
            Assert.False(rune.Value is 0x3164 or 0x2800 or 0x034F or 0xFE0F, $"Shows the blank U+{rune.Value:X}");
            var isMark = category is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark
                or UnicodeCategory.EnclosingMark;
            marks = isMark ? marks + 1 : 0;
            Assert.True(marks <= 4, "More than 4 marks in a row in a name");
            showsSomething |= !isMark && rune.Value != ' ';
        }

        Assert.True(showsSomething, "Name shows nothing");
    }
}
