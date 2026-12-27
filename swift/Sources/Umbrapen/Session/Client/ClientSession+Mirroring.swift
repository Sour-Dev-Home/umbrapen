/// The pen session's part in mirroring (ADR 0016). The pictures have a connection of their own, which is the app's to open.
extension ClientSession {
    /// For an app that is hidden or locked. While mirroring it drops the connection without a `Bye`, which would end the
    /// mirroring, so that `connect` within a minute brings the picture back without a question on the PC. Otherwise, also once
    /// that minute is over, it is `stop`. Like that, it drops the keys from memory and keeps what is stored.
    public func suspend() {
        run { end(saysBye: !mirroring.goesOn(clock.continuous)) }
    }

    /// Tells the PC of a touch, or that the user stopped the mirroring. False when it wasn't sent now. A touch is dropped
    /// while too much is waiting, because the next one says the same. A stop never is, and the session sends it again by
    /// itself in each new session with the same PC until that makes a new offer: the PC goes on by itself after a lost
    /// connection. For 2 s after each sending no offer of that PC is passed on. A stop with nothing to stop is refused, such as
    /// the second of a double press or one over 65 s after `lost`: it isn't sent later either.
    @discardableResult
    public func sendMirrorSignal(_ kind: MirrorSignalKind, timeUs: UInt64) -> Bool {
        run {
            switch kind {
            case .touch:
                guard case .pen(let session) = state else { return false }
                return session.send(.mirrorSignal(MirrorSignal(timeUs: timeUs, kind: .touch)))
            case .stop:
                return mirroring.stopped(timeUs: timeUs, clock.continuous) && sendOwedStop()
            }
        }
    }

    /// Tells the PC when the display changes: once a second at most, and only while a picture shows and new ones come. `frameUs` is one
    /// such moment on the session's clock, `everyUs` the time from one to the next, 4,000 to 50,000. False when it wasn't sent: it
    /// is dropped while too much is waiting, because the pen comes first, and never sent later.
    @discardableResult
    public func sendScreenFrames(frameUs: UInt64, everyUs: UInt32) -> Bool {
        run {
            let frames = ScreenFrames(frameUs: frameUs, everyUs: everyUs)
            guard frames.isAllowed, case .pen(let session) = state else { return false }
            return session.send(.screenFrames(frames))
        }
    }

    /// Whether the last stop reached the PC isn't known, so it goes out in every session with it that begins.
    @discardableResult
    func sendOwedStop() -> Bool {
        guard case .pen(let session) = state, let keyId = devices.current?.keys.keyId,
            let timeUs = mirroring.owedStopUs(to: keyId),
            // As the end of a stroke, it never waits for room.
            session.send(.mirrorSignal(MirrorSignal(timeUs: timeUs, kind: .stop)), endsStroke: true)
        else { return false }
        mirroring.stopSent(clock.continuous)
        return true
    }

    /// False when there was nothing to tell.
    func tellMirroring() -> Bool {
        guard let notice = mirroring.nextNotice() else { return false }
        onMirroring(notice)
        return true
    }
}
