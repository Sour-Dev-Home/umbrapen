using Umbrapen.Core.Protocol;
using Umbrapen.Session.Tests.Sessions;

namespace Umbrapen.Day.Tests;

/// <summary>One try of an iPad to reach the PC, and the session that may come of it.</summary>
internal sealed class Visit(Line line, byte[] keyId, byte[] key, bool isPairing, long nowUs) : IDisposable
{
    public Line Line { get; } = line;

    /// <summary>The iPad's side of the encryption.</summary>
    public TestClient Client { get; } = new(keyId, key);

    public string Id { get; } = Convert.ToHexString(keyId);

    /// <summary>Whose it is, or null for a stranger's.</summary>
    public Ipad? Owner { get; init; }

    /// <summary>With a code, for a key of its own, and not with a key for the pen.</summary>
    public bool IsPairing => isPairing;

    /// <summary>Whether the PC must be silent although it knows the key id: the secret is wrong.</summary>
    public bool IsForged { get; init; }

    /// <summary>The PC answered the handshake.</summary>
    public bool IsShaken { get; set; }

    /// <summary>The PC answered the first message, so the pen can be used.</summary>
    public bool IsWorking { get; set; }

    /// <summary>What the PC last said about the part of the monitor.</summary>
    public byte View { get; set; }

    /// <summary>On the PC the session is over, so nothing of it may count any more.</summary>
    public bool IsOver { get; set; }

    /// <summary>
    /// When it began, no wait, no code and no iPad that was just here had the port open: the next look must end it.
    /// </summary>
    public bool IsTooLate { get; set; }

    /// <summary>Whether the PC may take it for one like that, until its next look.</summary>
    public bool MayBeSentAway { get; set; }

    /// <summary>When the PC last took a packet.</summary>
    public long HeardUs { get; set; } = nowUs;

    /// <summary>When the PC last took an answer to a ping that came in time.</summary>
    public long AnsweredUs { get; set; } = nowUs;

    /// <summary>The newest stroke with a frame that the PC took since the pen was last off, or null.</summary>
    public ushort? TakenStroke { get; set; }

    /// <summary>When the iPad last got a valid packet.</summary>
    public long GotUs { get; set; } = nowUs;

    /// <summary>The last packet with pen input, as somebody on the way could keep it.</summary>
    public byte[]? Kept { get; private set; }

    public void Send(Func<uint, Message> create, long nowUs)
    {
        Message? what = null;
        var bytes = Client.Seal(seq => what = create(seq));
        if (what is Message.PenFrame)
            Kept = bytes;
        Line.Send(new Packet(this, bytes, what, nowUs));
    }

    public void Shake(long nowUs) => Line.Send(new Packet(this, Client.Init, null, nowUs));

    public void Dispose() => Client.Dispose();
}
