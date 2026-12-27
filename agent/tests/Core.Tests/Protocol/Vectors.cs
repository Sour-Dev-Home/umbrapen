using System.Globalization;
using System.Text.Json.Nodes;
using Umbrapen.Core.Pen;
using Umbrapen.Core.Protocol;

namespace Umbrapen.Core.Tests.Protocol;

/// <summary>The shared vectors from docs/protocol/vectors, and messages written the way those files write them.</summary>
internal static class Vectors
{
    public static readonly IReadOnlyDictionary<string, JsonObject> Valid = Load("valid.json");
    public static readonly IReadOnlyDictionary<string, JsonObject> Invalid = Load("invalid.json");

    public static byte[] Bytes(JsonObject vector) => Convert.FromHexString((string)vector["hex"]!);

    public static JsonObject ToJson(Message message)
    {
        var json = new JsonObject { ["seq"] = message.Seq, ["type"] = message.GetType().Name };
        foreach (var (name, value) in Fields(message))
            json[name] = value;
        // Written only when there is one, as on the wire.
        if (message is Message.PenFrame { View: not 0 } frame)
            json["view"] = frame.View;
        if (message is Message.HelloAck { Curve: { } curve })
            json["curve"] = Curve(curve);
        return json;
    }

    private static JsonObject Curve(in PressureCurve curve) => new()
    {
        ["start"] = Number(curve.Start),
        ["end"] = Number(curve.End),
        ["power"] = Number(curve.Power),
        ["points"] = new JsonArray(
            [.. (curve.Points?.AsSpan().ToArray() ?? []).Select(
                p => (JsonNode)new JsonObject { ["along"] = Number(p.Along), ["up"] = Number(p.Up) })]),
    };

    private static (string Name, JsonNode? Value)[] Fields(Message message) => message switch
    {
        Message.Hello m =>
        [
            ("min_ver", m.MinVersion), ("max_ver", m.MaxVersion), ("client_kind", (int)m.ClientKind),
            ("caps", m.Capabilities), ("surface_w_pt", Number(m.SurfaceWidthPt)),
            ("surface_h_pt", Number(m.SurfaceHeightPt)),
        ],
        Message.HelloAck m =>
        [
            ("version", m.Version), ("max_rate_hz", m.MaxRateHz), ("contact_timeout_ms", m.ContactTimeoutMs),
            ("range_timeout_ms", m.RangeTimeoutMs),
        ],
        Message.PairingKey m => [("key_id", Hex(m.KeyId)), ("key", Hex(m.Key))],
        Message.PairingKeyAck m => [("key_id", Hex(m.KeyId))],
        Message.DeviceName m => [("name", m.Name)],
        Message.PenFrame m =>
        [
            ("stroke", m.Stroke), ("sent_us", U64(m.SentUs)), ("real", Samples(m.Real, m.SentUs)),
            ("predicted", Samples(m.Predicted, m.SentUs)),
        ],
        Message.EstimateUpdate m =>
        [
            ("update_index", m.UpdateIndex), ("pressure", Number(m.Pressure01)), ("altitude", Number(m.AltitudeRad)),
            ("azimuth", Number(m.AzimuthRad)),
        ],
        Message.ButtonEvent m => [("t_us", U64(m.TimeUs)), ("kind", (int)m.Kind), ("phase", (int)m.Phase)],
        Message.ToolEvent m => [("t_us", U64(m.TimeUs)), ("tool", (int)m.Tool), ("phase", (int)m.Phase)],
        Message.WantedView m =>
        [
            ("t_us", U64(m.TimeUs)), ("left", Number(m.Left)), ("top", Number(m.Top)), ("size", Number(m.Size)),
        ],
        Message.ShownView m =>
        [
            ("number", m.Number), ("answers", m.Answers), ("monitor_w", m.MonitorWidth),
            ("monitor_h", m.MonitorHeight), ("area", Edges(m.Area)), ("view", Edges(m.View)),
            ("fingers", (byte)m.Fingers),
        ],
        Message.OwnAddress m => [("address", Hex(m.Address))],
        Message.Diagnostics m =>
        [
            ("waited_frames", m.WaitedFrames), ("max_queued_bytes", m.MaxQueuedBytes),
            ("untimed_waits", m.UntimedWaits), ("below_zero", m.BelowZero), ("late_timers", m.LateTimers),
            ("max_late_us", m.MaxLateUs), ("event", Stage(m.Event)), ("build", Stage(m.Build)),
            ("encrypt", Stage(m.Encrypt)), ("wait", Stage(m.Wait)),
        ],
        Message.Ping m => [("t_send_us", U64(m.SentUs))],
        Message.Pong m =>
        [
            ("t_ping_us", U64(m.PingUs)), ("t_recv_us", U64(m.ReceivedUs)), ("t_send_us", U64(m.SentUs)),
        ],
        Message.Bye m => [("reason", m.Reason)],
        Message.MirrorOffer m =>
        [
            ("mirroring", m.Mirroring), ("agent_key", Hex(m.AgentKey)), ("client_key", Hex(m.ClientKey)),
        ],
        Message.PictureShown m => [("shown", U64(m.Shown))],
        Message.MirrorSignal m => [("t_us", U64(m.TimeUs)), ("kind", (int)m.Kind)],
        Message.ScreenFrames m => [("frame_us", U64(m.FrameUs)), ("every_us", m.EveryUs)],
        _ => throw new ArgumentException($"No vector format for {message.GetType().Name}", nameof(message)),
    };

    private static JsonArray Edges(in PixelEdges edges) =>
        [(int)edges.Left, (int)edges.Top, (int)edges.Right, (int)edges.Bottom];

    private static JsonObject Stage(in StageCounts stage) => new()
    {
        ["max_us"] = stage.MaxUs,
        ["counts"] = new JsonArray([.. stage.Counts.ToArray().Select(c => (JsonNode)c)]),
    };

    private static JsonArray Samples(ReadOnlyMemory<PenSample> samples, ulong sentUs) =>
        new([.. samples.ToArray().Select(s => (JsonNode)new JsonObject
        {
            ["dt_us"] = unchecked((long)(s.TimeUs - sentUs)),
            ["x"] = Number(s.X),
            ["y"] = Number(s.Y),
            ["pressure"] = Number(s.Pressure01),
            ["altitude"] = Number(s.AltitudeRad),
            ["azimuth"] = Number(s.AzimuthRad),
            ["hover_z"] = Number(s.HoverZ01),
            ["phase"] = (int)s.Phase,
            ["flags"] = (int)s.Traits,
            ["update_index"] = s.UpdateIndex,
        })]);

    private static JsonNode? Number(float value) => float.IsNaN(value) ? null : (double)value;

    private static string U64(ulong value) => value.ToString(CultureInfo.InvariantCulture);

    private static string Hex(ReadOnlyMemory<byte> bytes) => Convert.ToHexStringLower(bytes.Span);

    private static Dictionary<string, JsonObject> Load(string file)
    {
        var text = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "vectors", file));
        return JsonNode.Parse(text)!.AsArray().ToDictionary(v => (string)v!["name"]!, v => v!.AsObject());
    }
}
