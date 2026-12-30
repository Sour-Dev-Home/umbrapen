using System.Diagnostics.CodeAnalysis;
using Umbrapen.Core;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;
using Umbrapen.Session.Pairing;
using Umbrapen.Session.Sessions;

namespace Umbrapen.Session.Tests.Sessions;

/// <summary>Everything around the server: the clock, the paired devices, the pen and the user's screen.</summary>
internal sealed class World : IClock, IDeviceKeys, IPenInput, IPairingPrompt, IDesktop
{
    public const long Ms = 1_000;

    /// <summary>The number of a new pen's first view.</summary>
    public const byte FirstView = 1;

    private volatile bool _inPen;

    public long NowMicros { get; set; } = 1_000_000 * Ms;

    /// <summary>Whether the PC is unlocked and shows the user's desktop.</summary>
    public bool IsOpen
    {
        get
        {
            OnLook?.Invoke();
            return field;
        }
        set;
    } = true;

    /// <summary>Runs when somebody asks whether the desktop is open.</summary>
    public Action? OnLook { get; set; }

    /// <summary>What the pen can reach, for mirroring: all of one monitor.</summary>
    public MirrorScope? Reach
    {
        get => ReachFails ? throw new InvalidOperationException("The monitor can't be read.") : field;
        set;
    } = new MirrorScope(new MonitorPlace("one", new PenRegion(0, 0, 1920, 1080), 0), new PenRegion(0, 0, 1920, 1080));

    public bool ReachFails { get; set; }

    public bool StorageFails { get; set; }

    public bool PenFails { get; set; }

    /// <summary>Runs while the pen takes a message, under the server's lock.</summary>
    public Action<Message>? OnHandle { get; set; }

    /// <summary>Runs while the pen is lifted at the end of a session, under the server's lock.</summary>
    public Action? OnLift { get; set; }

    /// <summary>Runs while the pen is taken away without the end of its session, under the server's lock.</summary>
    public Action? OnInterrupt { get; set; }

    /// <summary>Runs when the question closes, as a window's own closing event would.</summary>
    public Action<PairingRequest>? OnClose { get; set; }

    public List<(byte[] KeyId, byte[] Key, string Name)> Devices { get; } = [];

    /// <summary>The kinds of the messages that reached the pen.</summary>
    public List<string> Input { get; } = [];

    /// <summary>How often the pen was lifted at the end of a session.</summary>
    public int Ends { get; private set; }

    /// <summary>How often the pen was taken away without the end of its session.</summary>
    public int Interruptions { get; private set; }

    /// <summary>Null by default, so the server tells nothing of a view. <c>PenInputTests</c> has the real pen's.</summary>
    public PenView? View { get; set; }

    public PenRegion Monitor { get; private set; } = new(0, 0, 1920, 1080);

    public void Follow(PenRegion monitor)
    {
        Interrupt();
        Monitor = monitor;
    }

    public long? LastInputUs { get; set; }

    public float? Pressing01 { get; set; }

    /// <summary>What a packet with a picture of the whole monitor holds. View 0 is a backdrop's.</summary>
    public static byte[] Picture(byte view = FirstView)
    {
        var picture = new byte[PictureCodec.HeaderBytes + 1];
        _ = PictureCodec.Encode(new PictureHeader(view, 1, 1, 0, 0, 1, 1), [1], picture);
        return picture;
    }

    public bool IsStrokeOpen { get; set; }

    /// <summary>Every touch counts here. Which ones the real pen follows: <c>PenInputTests</c>.</summary>
    public long? LastContactUs { get; private set; }

    /// <summary>Runs when the question appears.</summary>
    public Action? OnAsk { get; set; }

    /// <summary>The question on the screen.</summary>
    public PairingRequest? Question { get; private set; }

    public bool TryGetKey(ReadOnlySpan<byte> keyId, [NotNullWhen(true)] out byte[]? key)
    {
        key = null;
        foreach (var device in Devices)
        {
            if (keyId.SequenceEqual(device.KeyId))
                key = [.. device.Key];
        }

        return key is not null;
    }

    public bool TryAdd(byte[] keyId, byte[] key, string deviceName)
    {
        if (StorageFails)
            return false;
        Devices.Add((keyId, [.. key], deviceName));
        return true;
    }

    /// <summary>The age of each frame that reached the pen.</summary>
    public List<long?> Ages { get; } = [];

    /// <summary>The samples of the frames that were too old for the pen.</summary>
    public int Skipped { get; private set; }

    public void Skip(Message.PenFrame frame) => Skipped += frame.Real.Length;

    /// <summary>How each frame that reached the pen came in.</summary>
    public List<Arrival> Arrivals { get; } = [];

    public void Handle(Message message, long nowUs, long? ageUs = null, Arrival arrival = default)
    {
        if (message is Message.PenFrame frame)
        {
            foreach (var sample in frame.Real.Span)
            {
                if (sample.Phase is PenPhase.Down or PenPhase.Move)
                    LastContactUs = nowUs;
            }

            Ages.Add(ageUs);
            Arrivals.Add(arrival);
        }

        Assert.False(_inPen, "Two calls to the pen at once");
        _inPen = true;
        Thread.SpinWait(500);
        OnHandle?.Invoke(message);
        Input.Add(message.GetType().Name);
        _inPen = false;
    }

    public void End()
    {
        Assert.False(_inPen, "The session ended while a message was being handled");
        Ends++;
        OnLift?.Invoke();
        if (PenFails)
            throw new InvalidOperationException("The pen broke");
    }

    public void Interrupt()
    {
        Assert.False(_inPen, "The pen was taken away while a message was being handled");
        Interruptions++;
        OnInterrupt?.Invoke();
        if (PenFails)
            throw new InvalidOperationException("The pen broke");
    }

    public void Ask(PairingRequest request)
    {
        Assert.Null(Question);
        Question = request;
        OnAsk?.Invoke();
    }

    public void Close(PairingRequest request)
    {
        Assert.Same(Question, request);
        Question = null;
        OnClose?.Invoke(request);
    }

    public Message PenFrame(uint seq) => PenFrame(seq, PenPhase.Move);

    public Message PenFrame(uint seq, PenPhase phase)
    {
        var now = (ulong)NowMicros;
        var sample = new PenSample(now, 0.5f, 0.5f, 0.5f, float.NaN, float.NaN, float.NaN, phase, default, 0);
        return new Message.PenFrame(
            seq, 1, now, new[] { sample }, ReadOnlyMemory<PenSample>.Empty, FirstView);
    }

    /// <summary>Opens a session and lets the server learn the client's clock.</summary>
    public void Activate(SessionServer server, TestClient client)
    {
        client.Shake(server);
        client.Send(server, seq => new Message.Ping(seq, 1));
        Answer(server, client, client.Messages().OfType<Message.Ping>().Single());
        Assert.Empty(client.Received);
    }

    public void Answer(SessionServer server, TestClient client, Message.Ping ping) =>
        client.Send(server, seq => new Message.Pong(seq, ping.SentUs, (ulong)NowMicros, (ulong)NowMicros));
}
