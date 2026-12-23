/// What the pen, the fingers and the bar send. All of it is dropped unless the PC takes input now, and never kept for later.
extension ClientSession {
    /// The pen session while the PC takes input, for telling one session from the next.
    var inputLink: SessionLink? {
        if case .pen(let session) = state, session.isReady { session.link } else { nil }
    }

    /// How much the transport holds back.
    public var bufferedBytes: Int { connection.transport?.bufferedBytes ?? 0 }

    /// False when the frame was dropped: the PC doesn't take input now, too much is waiting, or the frame breaks a limit of
    /// the codec. A frame that ends a stroke never counts as too much. Its `view` is set here, to the PC's last one.
    public func send(_ frame: PenFrame, endsStroke: Bool) -> Bool {
        inPenSession { session in
            var frame = frame
            frame.view = session.view?.number ?? 0
            return session.send(.penFrame(frame), endsStroke: endsStroke)
        } ?? false
    }

    /// One finger tap (spec-v0 §4 rule 7).
    public func sendTap(_ kind: ButtonKind, timeUs: UInt64) {
        inPenSession { _ = $0.send(.buttonEvent(ButtonEvent(timeUs: timeUs, kind: kind, phase: .ended))) }
    }

    /// One press of a button on the bar.
    public func sendTool(_ tool: ToolId, timeUs: UInt64) {
        inPenSession { _ = $0.send(.toolEvent(ToolEvent(timeUs: timeUs, tool: tool, phase: .ended))) }
    }

    /// Asks for another view. Gives the number that the PC's answer names in `answers`, or nil when nothing was sent, as
    /// while anything at all is waiting. `DrawingInput` calls it, at most 30 times a second and with one unanswered at a time
    /// (spec-v0 §5, "The view"). An app that has one doesn't.
    public func sendView(_ wanted: WantedView) -> UInt32? {
        inPenSession { $0.sendIfNothingWaits(.wantedView(wanted)) } ?? nil
    }

    /// The app's own delay figures. Dropped while anything at all is waiting.
    public func sendDiagnostics(_ figures: Diagnostics) {
        inPenSession { _ = $0.sendIfNothingWaits(.diagnostics(figures)) }
    }

    @discardableResult
    private func inPenSession<T>(_ send: (PenSession) -> T) -> T? {
        run {
            guard case .pen(let session) = state else { return nil }
            return send(session)
        }
    }
}
