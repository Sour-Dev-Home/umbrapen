/// What the connection and the PC do, and every end of a try and of a session.
extension ClientSession {
    func handle(_ event: PCConnection.Event) {
        guard connection.isCurrent(event) else { return }
        switch event.what {
        case .opened:
            connection.opened()
            guard case .handshake(var attempt) = state else { return }
            attempt.opened(clock.continuous)
            state = .handshake(attempt)
            tickNow()
        case .received(let datagram):
            received(datagram)
        case .closed:
            connection.closed()
            // A handshake opens another connection when its next packet is due.
            if link != nil { lost() }
        }
    }

    private func received(_ datagram: [UInt8]) {
        switch state {
        case .off, .waiting:
            break
        case .handshake(let attempt):
            receivedReply(datagram, attempt)
        case .pairing(var phase):
            guard let message = phase.link.receive(datagram) else { return leaveIfOver(phase.link) }
            switch message {
            case .bye(let bye):
                pairingEnded(phase, bye.reason)
            case .ping:
                if case .none = phase.key { show(.waitingForApproval) }
            case .pairingKey(let key):
                phase.receive(key, keeper: &keeper)
                state = .pairing(phase)
                if case .stored = phase.key { show(.connecting) } else { show(.keyNotStored) }
            default:
                break
            }
        case .pen(var session):
            guard let message = session.link.receive(datagram) else { return leaveIfOver(session.link) }
            switch message {
            case .bye(let bye):
                penSessionEnded(bye.reason)
            case .shownView(let view):
                session.view = view
                state = .pen(session)
            // Only the version that was offered: another one's rules aren't known.
            case .helloAck(let ack) where ack.version == WireFormat.version:
                let isNew = !session.isReady
                session.acknowledged(ack)
                state = .pen(session)
                plan = RetryPlan()
                settle()
                if isNew { sendOwedStop() }
                show(.connected)
            case .mirrorOffer(let offer) where session.isReady:
                if let pc = devices.current {
                    mirroring.offered(offer, by: pc.address, to: pc.keys.keyId, clock.continuous)
                }
            default:
                break
            }
        }
    }

    private func leaveIfOver(_ link: SessionLink) {
        if link.isOver { lost() }
    }

    // MARK: The handshake

    func shake(pairing: Bool) {
        let now = clock.continuous
        guard !pairing || now < codeUntil else { return finish(.noAnswer) }
        guard let (address, keys) = target(pairing: pairing) else { return }
        drop()
        do {
            state = .handshake(
                try HandshakeAttempt(keys: keys, isPairing: pairing, ephemeral: ephemeralKeys.next(), now: now))
        } catch {
            // The crypto library failed.
            return pairing ? finish(.noAnswer) : retry()
        }
        open(address)
    }

    private func target(pairing: Bool) -> (address: PCAddress, keys: PairingKeys)? {
        pairing ? code.map { ($0.address, $0.keys) } : devices.current.map { ($0.address, $0.keys) }
    }

    func tickHandshake(_ running: HandshakeAttempt, _ now: Duration) {
        guard !running.isOver(now) else { return unanswered(running) }
        var attempt = running
        guard let packet = attempt.due(now) else { return }
        if connection.isOpen { attempt.sent() }
        state = .handshake(attempt)
        if let transport = connection.transport {
            if connection.isOpen { transport.send(packet) }
        } else if let (address, _) = target(pairing: attempt.isPairing) {
            open(address)
        }
    }

    private func receivedReply(_ datagram: [UInt8], _ running: HandshakeAttempt) {
        guard !running.isOver(clock.continuous) else { return unanswered(running) }
        var attempt = running
        guard let channel = attempt.receive(datagram), let transport = connection.transport else {
            state = .handshake(attempt)
            if let hint = attempt.hint { show(hint.status) }
            return
        }
        let now = clock.continuous
        let link = SessionLink(channel: channel, transport: transport, clock: clock)
        if attempt.isPairing, let code {
            state = .pairing(PairingPhase(link: link, address: code.address, deviceName: deviceName, now: now))
        } else {
            state = .pen(PenSession(link: link, capabilities: capabilities, now: now))
            devices.answered()
            rememberTrial()
        }
        // At once: the PC makes a session active only after its first message.
        tickNow()
        // The hint of an earlier packet was wrong.
        if attempt.isPairing { show(.connecting) }
    }

    private func unanswered(_ attempt: HandshakeAttempt) {
        guard attempt.isPairing else {
            devices.unanswered(attempt)
            return retry(hint: attempt.hint)
        }
        if let hint = attempt.hint { return finish(hint.status) }
        guard !attempt.hasReachedPC else { return finish(.refused) }
        // `shake` ends it when the code is too old.
        shake(pairing: true)
        if case .handshake = state { show(.unreachable) }
    }

    // MARK: Every end of a session

    /// The connection is gone, without a `Bye`.
    func lost() {
        // Still "paused" or "busy" when the session never worked: then the PC hasn't taken the iPad back.
        guard case .pairing(let phase) = state else { return retry() }
        switch phase.key {
        case .stored(let keys):
            // Nobody knows whether the PC saved it.
            use(keys)
            retry()
        case .notStored:
            finish(.keyNotStored)
        case .none:
            // Another device may have spent the code first: a new handshake gets told (spec-v0 §5). Once, and only when the
            // PC never answered.
            guard !phase.link.hasHeard, !codeRetried else { return finish(.noAnswer) }
            codeRetried = true
            shake(pairing: true)
        }
    }

    private func pairingEnded(_ phase: PairingPhase, _ reason: ByeReason) {
        let isSaved =
            switch reason {
            case .busy, .pairingDenied, .paused, .deviceRemoved: false
            // Every other value counts as "finished", in a pairing "back soon" too (spec-v0 §3).
            default: true
            }
        switch phase.key {
        case .none:
            finish(.refused)
        case .notStored:
            finish(.keyNotStored)
        case .stored(let keys) where isSaved:
            use(keys)
            settle()
            shake(pairing: false)
            show(.connecting)
        case .stored(let keys):
            keeper.delete(keys.keyId, clock.continuous)
            finish(.refused)
        }
    }

    private func penSessionEnded(_ reason: ByeReason) {
        if let keyId = devices.current?.keys.keyId { mirroring.ended(by: keyId, clock.continuous) }
        switch reason {
        case .deviceRemoved: removedByPC()
        case .busy: retry(because: .busy)
        case .paused: retry(because: .paused)
        case .backSoon: retry(because: .backSoon)
        // The PC says "finished" whenever its port closes, and every other value counts as that.
        default: retry(because: .ended)
        }
    }

    /// The PC removes one key id, so the other one may still work.
    private func removedByPC() {
        if let removed = devices.current { keeper.delete(removed.keys.keyId, clock.continuous) }
        devices.removeCurrent()
        // Another one may only be missing because the storage couldn't be read before. `load` leaves out the removed one.
        if devices.current == nil, let stored = try? keeper.load() { devices = DeviceKeys(stored) }
        if devices.current == nil { finish(.removed) } else { goOn() }
    }

    private func retry(because reason: RetryPlan.Reason? = nil, hint: RefusalReason? = nil) {
        let now = clock.continuous
        drop()
        state = .waiting(until: now + plan.wait(because: reason, now: now))
        show(hint?.status ?? plan.status)
    }

    private func finish(_ status: SessionStatus) {
        leave()
        showEnd(status)
    }

    // MARK: The keys

    /// The code is done with, and the new device key takes its place, with the earlier one behind it.
    private func use(_ keys: PairingKeys) {
        guard let address = code?.address else { return }
        do {
            devices = DeviceKeys(try keeper.load())
        } catch {
            // The next `connect` reads the earlier one.
            devices = DeviceKeys(new: address, keys)
        }
        code = nil
        plan = RetryPlan()
    }

    /// The PC has proven that it knows the key in use. When storing fails, everything stays, and the next `HelloAck` tries
    /// again.
    private func settle() {
        guard let keyId = devices.settledKeyId else {
            devices.confirmSilence()
            return rememberTrial()
        }
        if keeper.keepOnly(keyId) { devices.settle() }
    }

    /// Stored only when the PC has just proven that it knows one of the two keys, so that silence alone writes nothing.
    private func rememberTrial() {
        guard let new = devices.onTrial else { return }
        keeper.remember(wasAnswered: new.wasAnswered, silentTries: new.silentTries, of: new.keys.keyId)
    }
}

extension RefusalReason {
    fileprivate var status: SessionStatus {
        switch self {
        case .updateRequired: .updateRequired
        case .codeAlreadyUsed: .codeAlreadyUsed
        }
    }
}
