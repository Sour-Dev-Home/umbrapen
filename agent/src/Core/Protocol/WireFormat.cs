namespace Umbrapen.Core.Protocol;

/// <summary>The numbers of the wire format (spec-v0 §3).</summary>
internal static class WireFormat
{
    public const byte Version = 0;
    public const int HeaderBytes = 8;
    public const int KeyIdBytes = 16;
    public const int KeyBytes = 32;
    public const int MaxNameBytes = 64;
    public const int PenFrameFixedBytes = 12;
    public const int SampleBytes = 34;
    public const int CurveFixedBytes = 13;
    public const int CurvePointBytes = 8;

    public const byte Hello = 0x01;
    public const byte HelloAck = 0x02;
    public const byte PairingKey = 0x03;
    public const byte PairingKeyAck = 0x04;
    public const byte DeviceName = 0x05;
    public const byte PenFrame = 0x10;
    public const byte EstimateUpdate = 0x11;
    public const byte ButtonEvent = 0x12;
    public const byte Diagnostics = 0x13;
    public const int DiagnosticsBodyBytes = 16 + (4 * (4 + (StageCounts.BucketCount * 2)));
    public const byte ToolEvent = 0x14;
    public const byte WantedView = 0x15;
    public const byte ShownView = 0x16;
    public const byte OwnAddress = 0x17;
    public const int IPv4Bytes = 4;
    public const byte Ping = 0x20;
    public const byte Pong = 0x21;
    public const byte Bye = 0x30;
    public const byte MirrorOffer = 0x40;
    public const byte PictureShown = 0x41;
    public const byte MirrorSignal = 0x42;
    public const byte ScreenFrames = 0x43;
    public const int MirrorOfferBodyBytes = sizeof(uint) + (2 * KeyBytes);
}
