using System.Diagnostics.CodeAnalysis;
using System.Text;
using System.Text.Unicode;
using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Protocol;

/// <summary>Applies the decoding rules of spec-v0 §3, in their order. The input is untrusted.</summary>
internal static class MessageDecoder
{
    public static bool TryDecode(
        ReadOnlySpan<byte> source, [NotNullWhen(true)] out Message? message, out DecodeError error)
    {
        message = null;
        if (source.Length < WireFormat.HeaderBytes)
        {
            error = DecodeError.TooShort;
            return false;
        }

        var reader = new BodyReader(source);
        var version = reader.U8();
        var type = reader.U8();
        var length = reader.U16();
        var seq = reader.U32();

        if (version != WireFormat.Version)
            error = DecodeError.BadVersion;
        else if (length != source.Length)
            error = DecodeError.LengthMismatch;
        else
            (message, error) = Body(type, seq, ref reader);

        if (error == DecodeError.None && message is not null)
            return true;
        message = null;
        return false;
    }

    private static (Message? Message, DecodeError Error) Body(byte type, uint seq, ref BodyReader reader)
    {
        if (type == WireFormat.PenFrame)
            return PenFrame(seq, ref reader);
        if (type == WireFormat.DeviceName)
            return DeviceName(seq, ref reader);
        if (type == WireFormat.Diagnostics)
            return Diagnostics(seq, ref reader);

        Message? message = type switch
        {
            WireFormat.Hello => new Message.Hello(
                seq, reader.U8(), reader.U8(), (ClientKind)reader.U8(), reader.U16(), reader.F32(), reader.F32()),
            WireFormat.HelloAck => new Message.HelloAck(
                seq, reader.U8(), reader.U16(), reader.U16(), reader.U16(), Curve(ref reader)),
            WireFormat.PairingKey => new Message.PairingKey(
                seq, reader.Take(WireFormat.KeyIdBytes).ToArray(), reader.Take(WireFormat.KeyBytes).ToArray()),
            WireFormat.PairingKeyAck => new Message.PairingKeyAck(seq, reader.Take(WireFormat.KeyIdBytes).ToArray()),
            WireFormat.EstimateUpdate => new Message.EstimateUpdate(
                seq, reader.U32(), reader.F32(), reader.F32(), reader.F32()),
            WireFormat.ButtonEvent => new Message.ButtonEvent(
                seq, reader.U64(), (ButtonKind)reader.U8(), (ButtonPhase)reader.U8()),
            WireFormat.ToolEvent => new Message.ToolEvent(
                seq, reader.U64(), (ToolId)reader.U8(), (ButtonPhase)reader.U8()),
            WireFormat.WantedView => new Message.WantedView(
                seq, reader.U64(), reader.F32(), reader.F32(), reader.F32()),
            WireFormat.ShownView => new Message.ShownView(
                seq, reader.U8(), reader.U32(), reader.U16(), reader.U16(), Edges(ref reader), Edges(ref reader),
                (ViewFingers)reader.U8()),
            WireFormat.OwnAddress => new Message.OwnAddress(seq, reader.Take(WireFormat.IPv4Bytes).ToArray()),
            WireFormat.Ping => new Message.Ping(seq, reader.U64()),
            WireFormat.Pong => new Message.Pong(seq, reader.U64(), reader.U64(), reader.U64()),
            WireFormat.Bye => new Message.Bye(seq, reader.U8()),
            WireFormat.MirrorOffer => new Message.MirrorOffer(
                seq, reader.U32(), reader.Take(WireFormat.KeyBytes).ToArray(),
                reader.Take(WireFormat.KeyBytes).ToArray()),
            WireFormat.PictureShown => new Message.PictureShown(seq, reader.U64()),
            WireFormat.MirrorSignal => new Message.MirrorSignal(seq, reader.U64(), (MirrorSignalKind)reader.U8()),
            WireFormat.ScreenFrames => new Message.ScreenFrames(seq, reader.U64(), reader.U32()),
            _ => null,
        };

        if (message is null)
            return (null, DecodeError.UnknownType);
        return (message, reader.Truncated ? DecodeError.Truncated : Check(message));
    }

    /// <summary>The field rules of the message types that have any.</summary>
    private static DecodeError Check(Message message) => message switch
    {
        Message.Hello m => First(
            Require(m.MinVersion <= m.MaxVersion),
            Require(m.ClientKind is ClientKind.Web or ClientKind.Native),
            Size(m.SurfaceWidthPt),
            Size(m.SurfaceHeightPt)),
        Message.EstimateUpdate m => First(
            Require(m.UpdateIndex != 0),
            OptionalInRange(m.Pressure01, 1),
            OptionalInRange(m.AltitudeRad, MathF.PI / 2),
            OptionalInRange(m.AzimuthRad, MathF.Tau)),
        Message.ButtonEvent m => First(
            Require(m.Kind is ButtonKind.DoubleTap or ButtonKind.Squeeze or ButtonKind.TwoFingerTap
                or ButtonKind.ThreeFingerTap),
            Require(m.Phase == ButtonPhase.Ended || (m.Phase == ButtonPhase.Began && m.Kind == ButtonKind.Squeeze))),
        // Undo and redo are pressed once: neither is held, so they have no beginning.
        Message.ToolEvent m => First(
            Require(m.Tool is ToolId.Undo or ToolId.Redo),
            Require(m.Phase == ButtonPhase.Ended)),
        Message.WantedView m => First(Finite(m.Left), Finite(m.Top), Finite(m.Size)),
        Message.ShownView m => Require(
            m.Number != 0 && m.Area.IsWithin(new PixelEdges(0, 0, m.MonitorWidth, m.MonitorHeight))
            && m.View.IsWithin(m.Area)),
        // With one key for both directions, the two sides would use the same nonces.
        Message.MirrorOffer m => Require(!m.AgentKey.Span.SequenceEqual(m.ClientKey.Span)),
        Message.MirrorSignal m => Require(m.Kind is MirrorSignalKind.Touch or MirrorSignalKind.Stop),
        Message.ScreenFrames m => Require(m.EveryUs is >= 4_000 and <= 50_000),
        _ => DecodeError.None,
    };

    private static (Message? Message, DecodeError Error) DeviceName(uint seq, ref BodyReader reader)
    {
        var length = reader.U8();
        var text = reader.Take(length);
        if (reader.Truncated)
            return (null, DecodeError.Truncated);
        if (length is 0 or > WireFormat.MaxNameBytes)
            return (null, DecodeError.OutOfRange);
        if (!Utf8.IsValid(text))
            return (null, DecodeError.InvalidText);
        return (new Message.DeviceName(seq, Encoding.UTF8.GetString(text)), DecodeError.None);
    }

    private static (Message? Message, DecodeError Error) Diagnostics(uint seq, ref BodyReader reader)
    {
        // Before the fields, so that a short message reserves nothing.
        if (reader.Remaining < WireFormat.DiagnosticsBodyBytes)
            return (null, DecodeError.Truncated);
        var message = new Message.Diagnostics(
            seq, reader.U16(), reader.U32(), reader.U16(), reader.U16(), reader.U16(), reader.U32(),
            Stage(ref reader), Stage(ref reader), Stage(ref reader), Stage(ref reader));
        var valid = message.WaitedFrames <= StageCounts.MaxCount && message.UntimedWaits <= StageCounts.MaxCount
            && message.BelowZero <= StageCounts.MaxCount && message.LateTimers <= StageCounts.MaxCount
            && message.MaxQueuedBytes <= Message.Diagnostics.MaxQueuedBytesLimit
            && message.MaxLateUs <= StageCounts.MaxTimeUs && IsInRange(message.Event) && IsInRange(message.Build)
            && IsInRange(message.Encrypt) && IsInRange(message.Wait);
        return (message, Require(valid));
    }

    /// <summary>The appended curve, or null: a curve that is cut short or out of range is none, never an error.</summary>
    private static PressureCurve? Curve(ref BodyReader reader)
    {
        if (reader.Remaining < WireFormat.CurveFixedBytes)
            return null;
        var curve = new PressureCurve(reader.F32(), reader.F32(), reader.F32());
        // Before the points, so that a claimed count never decides how much memory is reserved.
        int count = reader.U8();
        if (count > PressureCurve.MaxPoints || reader.Remaining < count * WireFormat.CurvePointBytes)
            return null;
        Span<CurvePoint> points = stackalloc CurvePoint[PressureCurve.MaxPoints];
        for (var i = 0; i < count; i++)
            points[i] = new CurvePoint(reader.F32(), reader.F32());
        curve = curve.WithPoints(points[..count]);
        return curve.IsValid ? curve : null;
    }

    private static PixelEdges Edges(ref BodyReader reader) =>
        new(reader.U16(), reader.U16(), reader.U16(), reader.U16());

    private static StageCounts Stage(ref BodyReader reader)
    {
        var maxUs = reader.U32();
        var counts = new ushort[StageCounts.BucketCount];
        for (var i = 0; i < counts.Length; i++)
            counts[i] = reader.U16();
        return new StageCounts(maxUs, counts);
    }

    private static bool IsInRange(in StageCounts stage) =>
        stage.MaxUs <= StageCounts.MaxTimeUs && !stage.Counts.Span.ContainsAnyExceptInRange((ushort)0, StageCounts.MaxCount);

    private static (Message? Message, DecodeError Error) PenFrame(uint seq, ref BodyReader reader)
    {
        var stroke = reader.U16();
        var sentUs = reader.U64();
        int real = reader.U8();
        int count = real + reader.U8();
        if (reader.Truncated)
            return (null, DecodeError.Truncated);
        // Before the samples, so that a claimed count never decides how much memory is reserved.
        if (real == 0 || count > Codec.MaxSamples)
            return (null, DecodeError.OutOfRange);
        if (reader.Remaining < count * WireFormat.SampleBytes)
            return (null, DecodeError.Truncated);

        var samples = new PenSample[count];
        for (var i = 0; i < count; i++)
        {
            var error = Sample(sentUs, ref reader, out samples[i]);
            if (error != DecodeError.None)
                return (null, error);
        }

        var view = reader.Remaining > 0 ? reader.U8() : (byte)0;
        var all = samples.AsMemory();
        return (new Message.PenFrame(seq, stroke, sentUs, all[..real], all[real..], view), DecodeError.None);
    }

    private static DecodeError Sample(ulong sentUs, ref BodyReader reader, out PenSample sample)
    {
        long offsetUs = reader.I32();
        var inRange = offsetUs < 0 ? sentUs >= (ulong)-offsetUs : sentUs <= ulong.MaxValue - (ulong)offsetUs;
        sample = new PenSample(
            unchecked(sentUs + (ulong)offsetUs), reader.F32(), reader.F32(), reader.F32(), reader.F32(), reader.F32(),
            reader.F32(), (PenPhase)reader.U8(), (SampleTraits)reader.U8(), reader.U32());
        return First(
            Require(inRange),
            InRange(sample.X, 1),
            InRange(sample.Y, 1),
            InRange(sample.Pressure01, 1),
            OptionalInRange(sample.AltitudeRad, MathF.PI / 2),
            OptionalInRange(sample.AzimuthRad, MathF.Tau),
            OptionalInRange(sample.HoverZ01, 1),
            Require(sample.Phase <= PenPhase.Leave));
    }

    private static DecodeError First(params ReadOnlySpan<DecodeError> results)
    {
        foreach (var result in results)
        {
            if (result != DecodeError.None)
                return result;
        }

        return DecodeError.None;
    }

    private static DecodeError Require(bool valid) => valid ? DecodeError.None : DecodeError.OutOfRange;

    private static DecodeError InRange(float value, float max) =>
        float.IsNaN(value) ? DecodeError.NotANumber : Require(value >= 0 && value <= max);

    private static DecodeError OptionalInRange(float value, float max) =>
        float.IsNaN(value) ? DecodeError.None : InRange(value, max);

    private static DecodeError Finite(float value) =>
        float.IsNaN(value) ? DecodeError.NotANumber : Require(float.IsFinite(value));

    private static DecodeError Size(float value) =>
        float.IsNaN(value) ? DecodeError.NotANumber : Require(value > 0 && float.IsFinite(value));
}
