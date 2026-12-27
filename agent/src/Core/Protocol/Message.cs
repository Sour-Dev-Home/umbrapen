using Umbrapen.Core.Pen;

namespace Umbrapen.Core.Protocol;

/// <summary>One protocol message (spec-v0 §3). <c>Seq</c> is the sender's counter; see <see cref="SequenceNumber"/>.</summary>
public abstract record Message(uint Seq)
{
    /// <summary>The client's versions, capabilities (bits in spec-v0 §3) and surface size in points.</summary>
    public sealed record Hello(
        uint Seq, byte MinVersion, byte MaxVersion, ClientKind ClientKind, ushort Capabilities, float SurfaceWidthPt,
        float SurfaceHeightPt) : Message(Seq)
    {
        /// <summary>The bit of <c>Capabilities</c> that says so: the client changes the pressure itself (ADR 0017).</summary>
        public const ushort OwnPenFeel = 1 << 7;

        /// <summary>The bit of <c>Capabilities</c> that says so: the client takes pictures in tiles (ADR 0023).</summary>
        public const ushort TakesTiles = 1 << 8;

        public bool HasOwnPenFeel => (Capabilities & OwnPenFeel) != 0;

        /// <summary>No client sets it yet. One without it must never get tiles: it would answer them and show nothing.</summary>
        public bool CanTakeTiles => (Capabilities & TakesTiles) != 0;
    }

    /// <summary>
    /// The limits, and the user's curve for a client with its own pen feel. <c>Curve</c> is null when none was told or
    /// when it wasn't a valid one.
    /// </summary>
    public sealed record HelloAck(
        uint Seq, byte Version, ushort MaxRateHz, ushort ContactTimeoutMs, ushort RangeTimeoutMs,
        PressureCurve? Curve = null) : Message(Seq);

    /// <summary>The new device key. <c>ToString</c> doesn't show the bytes, so it is safe in a log by mistake.</summary>
    public sealed record PairingKey(uint Seq, ReadOnlyMemory<byte> KeyId, ReadOnlyMemory<byte> Key) : Message(Seq);

    public sealed record PairingKeyAck(uint Seq, ReadOnlyMemory<byte> KeyId) : Message(Seq);

    /// <summary>The device's own name: untrusted text, to be cleaned before it is shown (spec-v0 §5).</summary>
    public sealed record DeviceName(uint Seq, string Name) : Message(Seq);

    /// <summary>
    /// 1 to 32 samples in all: the real ones, oldest first, then the predicted ones. <c>View</c> is the number of the
    /// view the pen was drawn on, 0 for none. The agent drops a frame that names another than its own.
    /// </summary>
    public sealed record PenFrame(
        uint Seq, ushort Stroke, ulong SentUs, ReadOnlyMemory<PenSample> Real, ReadOnlyMemory<PenSample> Predicted,
        byte View = 0) : Message(Seq);

    /// <summary>Better values for an earlier sample. NaN = unchanged.</summary>
    public sealed record EstimateUpdate(
        uint Seq, uint UpdateIndex, float Pressure01, float AltitudeRad, float AzimuthRad) : Message(Seq);

    public sealed record ButtonEvent(uint Seq, ulong TimeUs, ButtonKind Kind, ButtonPhase Phase) : Message(Seq);

    /// <summary>A press of a button on the iPad's bar (spec-v0 §3).</summary>
    public sealed record ToolEvent(uint Seq, ulong TimeUs, ToolId Tool, ButtonPhase Phase) : Message(Seq);

    /// <summary>
    /// The part of the monitor that the iPad wants to cover (ADR 0014, "The view"): its corner in fractions of the
    /// monitor, and its size as spec-v0 §3 has it. Finite, but anywhere and of any size. The agent moves it inside.
    /// </summary>
    public sealed record WantedView(uint Seq, ulong TimeUs, float Left, float Top, float Size) : Message(Seq);

    /// <summary>
    /// The view that counts now, in pixels (spec-v0 §5, "The view"). <c>Number</c> is never 0; <c>Answers</c> is the
    /// <c>Seq</c> of the newest <see cref="WantedView"/> that was looked at, 0 for none. <c>Area</c> is where a view may
    /// lie: the whole monitor.
    /// </summary>
    public sealed record ShownView(
        uint Seq, byte Number, uint Answers, ushort MonitorWidth, ushort MonitorHeight, PixelEdges Area,
        PixelEdges View, ViewFingers Fingers) : Message(Seq);

    /// <summary>
    /// The IPv4 address that the PC listens on, 4 bytes, the first number first (spec-v0 §5, "The PC's address"). Any 4
    /// bytes are valid here. <c>ToString</c> doesn't show them, so it is safe in a log by mistake.
    /// </summary>
    public sealed record OwnAddress(uint Seq, ReadOnlyMemory<byte> Address) : Message(Seq);

    /// <summary>
    /// What the page measured about its own delay since its last report: counts and durations only (spec-v0 §3,
    /// "Diagnostics"). It never moves the pen.
    /// </summary>
    public sealed record Diagnostics(
        uint Seq, ushort WaitedFrames, uint MaxQueuedBytes, ushort UntimedWaits, ushort BelowZero, ushort LateTimers,
        uint MaxLateUs, StageCounts Event, StageCounts Build, StageCounts Encrypt, StageCounts Wait) : Message(Seq)
    {
        public const uint MaxQueuedBytesLimit = 16_777_216;
    }

    public sealed record Ping(uint Seq, ulong SentUs) : Message(Seq);

    public sealed record Pong(uint Seq, ulong PingUs, ulong ReceivedUs, ulong SentUs) : Message(Seq);

    /// <summary>The end of the session. Reasons are in spec-v0 §3; an unknown one means the same as 1.</summary>
    public sealed record Bye(uint Seq, byte Reason) : Message(Seq);

    /// <summary>
    /// The keys of one mirroring, one per direction (spec-v0 §5, "Mirroring"). <c>ToString</c> doesn't show the bytes,
    /// so it is safe in a log by mistake. Only a development build sends it (ADR 0016, step 2).
    /// </summary>
    public sealed record MirrorOffer(uint Seq, uint Mirroring, ReadOnlyMemory<byte> AgentKey, ReadOnlyMemory<byte> ClientKey)
        : Message(Seq);

    /// <summary>The iPad's answer on the picture connection: how many of the agent's packets it has dealt with.</summary>
    public sealed record PictureShown(uint Seq, ulong Shown) : Message(Seq);

    /// <summary>
    /// In the pen session: a touch on the iPad while a mirroring runs or is paused, or its end by the iPad. It starts
    /// nothing. Only a development build acts on it.
    /// </summary>
    public sealed record MirrorSignal(uint Seq, ulong TimeUs, MirrorSignalKind Kind) : Message(Seq);

    /// <summary>
    /// In the pen session: one moment at which the iPad's display changes, on the iPad's clock, and the time from one
    /// change to the next. Nothing reads it yet (ADR 0023, step 7).
    /// </summary>
    public sealed record ScreenFrames(uint Seq, ulong FrameUs, uint EveryUs) : Message(Seq);
}
