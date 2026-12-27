using System.Text;
using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Protocol;

/// <summary>Writes messages. Unlike decoding, a message that breaks the format here is a bug in our own code.</summary>
internal static class MessageEncoder
{
    public static int Encode(Message message, Span<byte> destination)
    {
        var (type, bodyBytes) = Measure(message);
        var length = WireFormat.HeaderBytes + bodyBytes;
        if (destination.Length < length)
            throw new ArgumentException($"The message needs {length} bytes.", nameof(destination));

        var writer = new BodyWriter(destination[..length]);
        writer.U8(WireFormat.Version);
        writer.U8(type);
        writer.U16((ushort)length);
        writer.U32(message.Seq);
        Body(message, ref writer);
        return length;
    }

    /// <summary>The type byte and body size, after checking the parts whose size can vary.</summary>
    private static (byte Type, int BodyBytes) Measure(Message message)
    {
        switch (message)
        {
            case Message.Hello:
                return (WireFormat.Hello, 13);
            case Message.HelloAck m:
                if (m.Curve is not { } curve)
                    return (WireFormat.HelloAck, 7);
                var points = curve.Points?.Count ?? 0;
                Require(points <= PressureCurve.MaxPoints, "A curve has 0 to 6 points.");
                return (WireFormat.HelloAck, 7 + WireFormat.CurveFixedBytes + (points * WireFormat.CurvePointBytes));
            case Message.PairingKey m:
                Require(m.KeyId.Length == WireFormat.KeyIdBytes && m.Key.Length == WireFormat.KeyBytes, "Wrong key size.");
                return (WireFormat.PairingKey, WireFormat.KeyIdBytes + WireFormat.KeyBytes);
            case Message.PairingKeyAck m:
                Require(m.KeyId.Length == WireFormat.KeyIdBytes, "Wrong key id size.");
                return (WireFormat.PairingKeyAck, WireFormat.KeyIdBytes);
            case Message.DeviceName m:
                var nameBytes = Encoding.UTF8.GetByteCount(m.Name);
                Require(nameBytes is > 0 and <= WireFormat.MaxNameBytes, "A device name is 1 to 64 bytes.");
                return (WireFormat.DeviceName, 1 + nameBytes);
            case Message.PenFrame m:
                var samples = m.Real.Length + m.Predicted.Length;
                Require(m.Real.Length > 0 && samples <= Codec.MaxSamples, "A frame has 1 to 32 samples, one of them real.");
                var viewBytes = m.View == 0 ? 0 : 1;
                return (
                    WireFormat.PenFrame,
                    WireFormat.PenFrameFixedBytes + (samples * WireFormat.SampleBytes) + viewBytes);
            case Message.EstimateUpdate:
                return (WireFormat.EstimateUpdate, 16);
            case Message.ButtonEvent:
                return (WireFormat.ButtonEvent, 10);
            case Message.ToolEvent:
                return (WireFormat.ToolEvent, 10);
            case Message.WantedView:
                return (WireFormat.WantedView, 20);
            case Message.ShownView:
                return (WireFormat.ShownView, 26);
            case Message.OwnAddress m:
                Require(m.Address.Length == WireFormat.IPv4Bytes, "An IPv4 address is 4 bytes.");
                return (WireFormat.OwnAddress, WireFormat.IPv4Bytes);
            case Message.Diagnostics m:
                foreach (var stage in (ReadOnlySpan<StageCounts>)[m.Event, m.Build, m.Encrypt, m.Wait])
                    Require(stage.Counts.Length == StageCounts.BucketCount, "A stage has 24 counts.");
                return (WireFormat.Diagnostics, WireFormat.DiagnosticsBodyBytes);
            case Message.Ping:
                return (WireFormat.Ping, 8);
            case Message.Pong:
                return (WireFormat.Pong, 24);
            case Message.Bye:
                return (WireFormat.Bye, 1);
            case Message.MirrorOffer m:
                Require(
                    m.AgentKey.Length == WireFormat.KeyBytes && m.ClientKey.Length == WireFormat.KeyBytes,
                    "Wrong key size.");
                return (WireFormat.MirrorOffer, WireFormat.MirrorOfferBodyBytes);
            case Message.PictureShown:
                return (WireFormat.PictureShown, 8);
            case Message.MirrorSignal:
                return (WireFormat.MirrorSignal, 9);
            case Message.ScreenFrames:
                return (WireFormat.ScreenFrames, 12);
            default:
                throw new ArgumentException($"{message.GetType().Name} has no wire format.", nameof(message));
        }
    }

    private static void Curve(in PressureCurve curve, ref BodyWriter writer)
    {
        writer.F32(curve.Start);
        writer.F32(curve.End);
        writer.F32(curve.Power);
        ReadOnlySpan<CurvePoint> points = curve.Points is null ? [] : curve.Points.AsSpan();
        writer.U8((byte)points.Length);
        foreach (var point in points)
        {
            writer.F32(point.Along);
            writer.F32(point.Up);
        }
    }

    private static void Body(Message message, ref BodyWriter writer)
    {
        switch (message)
        {
            case Message.Hello m:
                writer.U8(m.MinVersion);
                writer.U8(m.MaxVersion);
                writer.U8((byte)m.ClientKind);
                writer.U16(m.Capabilities);
                writer.F32(m.SurfaceWidthPt);
                writer.F32(m.SurfaceHeightPt);
                break;
            case Message.HelloAck m:
                writer.U8(m.Version);
                writer.U16(m.MaxRateHz);
                writer.U16(m.ContactTimeoutMs);
                writer.U16(m.RangeTimeoutMs);
                if (m.Curve is { } curve)
                    Curve(curve, ref writer);
                break;
            case Message.PairingKey m:
                writer.Bytes(m.KeyId.Span);
                writer.Bytes(m.Key.Span);
                break;
            case Message.PairingKeyAck m:
                writer.Bytes(m.KeyId.Span);
                break;
            case Message.DeviceName m:
                var name = Encoding.UTF8.GetBytes(m.Name);
                writer.U8((byte)name.Length);
                writer.Bytes(name);
                break;
            case Message.PenFrame m:
                PenFrame(m, ref writer);
                break;
            case Message.EstimateUpdate m:
                writer.U32(m.UpdateIndex);
                writer.F32(m.Pressure01);
                writer.F32(m.AltitudeRad);
                writer.F32(m.AzimuthRad);
                break;
            case Message.ButtonEvent m:
                writer.U64(m.TimeUs);
                writer.U8((byte)m.Kind);
                writer.U8((byte)m.Phase);
                break;
            case Message.ToolEvent m:
                writer.U64(m.TimeUs);
                writer.U8((byte)m.Tool);
                writer.U8((byte)m.Phase);
                break;
            case Message.WantedView m:
                writer.U64(m.TimeUs);
                writer.F32(m.Left);
                writer.F32(m.Top);
                writer.F32(m.Size);
                break;
            case Message.ShownView m:
                writer.U8(m.Number);
                writer.U32(m.Answers);
                writer.U16(m.MonitorWidth);
                writer.U16(m.MonitorHeight);
                Edges(m.Area, ref writer);
                Edges(m.View, ref writer);
                writer.U8((byte)m.Fingers);
                break;
            case Message.OwnAddress m:
                writer.Bytes(m.Address.Span);
                break;
            case Message.Diagnostics m:
                Diagnostics(m, ref writer);
                break;
            case Message.Ping m:
                writer.U64(m.SentUs);
                break;
            case Message.Pong m:
                writer.U64(m.PingUs);
                writer.U64(m.ReceivedUs);
                writer.U64(m.SentUs);
                break;
            case Message.Bye m:
                writer.U8(m.Reason);
                break;
            case Message.MirrorOffer m:
                writer.U32(m.Mirroring);
                writer.Bytes(m.AgentKey.Span);
                writer.Bytes(m.ClientKey.Span);
                break;
            case Message.PictureShown m:
                writer.U64(m.Shown);
                break;
            case Message.MirrorSignal m:
                writer.U64(m.TimeUs);
                writer.U8((byte)m.Kind);
                break;
            case Message.ScreenFrames m:
                writer.U64(m.FrameUs);
                writer.U32(m.EveryUs);
                break;
        }
    }

    private static void Edges(in PixelEdges edges, ref BodyWriter writer)
    {
        writer.U16(edges.Left);
        writer.U16(edges.Top);
        writer.U16(edges.Right);
        writer.U16(edges.Bottom);
    }

    private static void Diagnostics(Message.Diagnostics m, ref BodyWriter writer)
    {
        writer.U16(m.WaitedFrames);
        writer.U32(m.MaxQueuedBytes);
        writer.U16(m.UntimedWaits);
        writer.U16(m.BelowZero);
        writer.U16(m.LateTimers);
        writer.U32(m.MaxLateUs);
        foreach (var stage in (ReadOnlySpan<StageCounts>)[m.Event, m.Build, m.Encrypt, m.Wait])
        {
            writer.U32(stage.MaxUs);
            foreach (var count in stage.Counts.Span)
                writer.U16(count);
        }
    }

    private static void PenFrame(Message.PenFrame frame, ref BodyWriter writer)
    {
        writer.U16(frame.Stroke);
        writer.U64(frame.SentUs);
        writer.U8((byte)frame.Real.Length);
        writer.U8((byte)frame.Predicted.Length);
        foreach (ref readonly var sample in frame.Real.Span)
            Sample(sample, frame.SentUs, ref writer);
        foreach (ref readonly var sample in frame.Predicted.Span)
            Sample(sample, frame.SentUs, ref writer);
        if (frame.View != 0)
            writer.U8(frame.View);
    }

    private static void Sample(in PenSample sample, ulong sentUs, ref BodyWriter writer)
    {
        writer.I32(OffsetUs(sample.TimeUs, sentUs));
        writer.F32(sample.X);
        writer.F32(sample.Y);
        writer.F32(sample.Pressure01);
        writer.F32(sample.AltitudeRad);
        writer.F32(sample.AzimuthRad);
        writer.F32(sample.HoverZ01);
        writer.U8((byte)sample.Phase);
        writer.U8((byte)sample.Traits);
        writer.U32(sample.UpdateIndex);
    }

    private static int OffsetUs(ulong timeUs, ulong sentUs)
    {
        var after = timeUs >= sentUs;
        var distance = after ? timeUs - sentUs : sentUs - timeUs;
        Require(distance <= (after ? int.MaxValue : 1ul + int.MaxValue), "A sample is too far in time from its frame.");
        return (int)(after ? (long)distance : -(long)distance);
    }

    private static void Require(bool valid, string problem)
    {
        if (!valid)
            throw new ArgumentException(problem);
    }
}
