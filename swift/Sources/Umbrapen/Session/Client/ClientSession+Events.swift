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
            // A handshake opens another connection when its next packet is due. In a search each device gets only one.
            if link != nil { lost() } else if search?.place != nil { deviceFailed() }
        }
    }

    private func received(_ datagram: [UInt8]) {
        switch state {
        case .off, .waiting, .searching:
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
            case .ownAddress(let address):
                session.listens(at: address)
                state = .pen(session)
            // Only the version that was offered: another one's rules aren't known.
            case .helloAck(let ack) where ack.version == WireFormat.version:
                acknowledged(ack, session)
            case .mirrorOffer(let offer) where session.isReady:
                if let pc = devices.current {
                    mirroring.offered(offer, by: session.address, to: pc.keys.keyId, clock.continuous)
                }
            default:
                break
            }
        }
    }

    /// Everything that the app may do with a PC begins here, so the address rule is asked first, and each time.
    private func acknowledged(_ ack: HelloAck, _ running: PenSession) {
        let now = clock.continuous
        var session = running
        let isNew = !session.isReady
        guard !session.isOverdue(now), session.acknowledged(ack) else { return unconfirmed(running) }
        state = .pen(session)
        if isNew { plan.worked(now) }
        confirmed(session.address)
        settle()
        if isNew { sendOwedStop() }
        show(.connected)
    }

    private func leaveIfOver(_ link: SessionLink) {
        if link.isOver { lost() }
    }

    // MARK: The handshake

    func shake(pairing: Bool) {
        let now = clock.continuous
        guard !pairing || now < codeUntil else { return finish(.noAnswer) }
        if !pairing, let scan, scan.heard != .goodbye, isCodeOver, !isBackFromScan() { return }
        guard let (address, keys) = target(pairing: pairing) else { return }
        // Whoever gave the address has been asked already. Here no way leads past it.
        guard allowed.contains(address) else { return finish(pairing ? .codeNotFromHome : .scanNeeded) }
        drop()
        do {
            state = .handshake(
                try HandshakeAttempt(
                    keys: keys, address: address, isPairing: pairing, ephemeral: ephemeralKeys.next(), now: now))
        } catch {
            // The crypto library failed.
            return pairing ? finish(.noAnswer) : retry()
        }
        open(address)
    }

    private func target(pairing: Bool) -> (address: PCAddress, keys: PairingKeys)? {
        if pairing { return code.map { ($0.address, $0.keys) } }
        return devices.current.map { (search?.place ?? detour ?? scan?.address ?? $0.address, $0.keys) }
    }

    func tickHandshake(_ running: HandshakeAttempt, _ now: Duration) {
        guard !running.isOver(now) else { return unanswered(running) }
        var attempt = running
        guard let packet = attempt.due(now) else { return }
        if connection.isOpen { attempt.sent() }
        state = .handshake(attempt)
        if let transport = connection.transport {
            if connection.isOpen { transport.send(packet) }
        } else {
            open(attempt.address)
        }
    }

    private func receivedReply(_ datagram: [UInt8], _ running: HandshakeAttempt) {
        guard !running.isOver(clock.continuous) else { return unanswered(running) }
        var attempt = running
        guard let channel = attempt.receive(datagram), let transport = connection.transport else {
            state = .handshake(attempt)
            // In a search it could be any device's.
            if let hint = attempt.hint, search == nil { show(hint.status) }
            return
        }
        let now = clock.continuous
        let link = SessionLink(channel: channel, transport: transport, clock: clock)
        if attempt.isPairing, let code {
            state = .pairing(PairingPhase(link: link, address: code.address, deviceName: deviceName, now: now))
        } else {
            state = .pen(PenSession(link: link, address: attempt.address, capabilities: capabilities, now: now))
            // An earlier goodbye doesn't count on: this session has to end with one of its own.
            scan?.heard = .reply
            devices.answered()
            rememberTrial()
        }
        // At once: the PC makes a session active only after its first message.
        tickNow()
        // The hint of an earlier packet was wrong.
        if attempt.isPairing { show(.connecting) }
    }

    private func unanswered(_ attempt: HandshakeAttempt) {
        guard attempt.isPairing else { return storedKeyUnanswered(attempt) }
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
            showConnecting()
        case .stored(let keys):
            keeper.delete(keys.keyId, clock.continuous)
            finish(.refused)
        }
    }

    private func penSessionEnded(_ reason: ByeReason) {
        if let keyId = devices.current?.keys.keyId { mirroring.ended(by: keyId, clock.continuous) }
        heldByGoodbye()
        // A PC that removed the iPad leaves only a new pairing, unless it knows the other of two keys.
        scan?.heard = reason == .deviceRemoved ? .nothing : .goodbye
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
        if devices.current == nil, let stored = try? storedKeys() { devices = stored }
        if devices.current == nil { finish(devices.hasLeftOut ? .scanNeeded : .removed) } else { goOn() }
    }

    /// After a wait. `next` is where the PC said that it listens: only the next try goes there.
    func retry(
        because reason: RetryPlan.Reason? = nil, hint: RefusalReason? = nil, next: PCAddress? = nil,
        says status: SessionStatus? = nil
    ) {
        // A session with one of its devices broke off.
        guard search == nil else { return deviceFailed() }
        let now = clock.continuous
        drop()
        detour = next
        state = .waiting(until: now + plan.wait(because: reason, now: now))
        show(hint?.status ?? status ?? plan.status)
    }

    func finish(_ status: SessionStatus) {
        leave()
        showEnd(status)
    }

    // MARK: The keys

    /// The code is done with, and the new device key takes its place, with the earlier one behind it.
    private func use(_ keys: PairingKeys) {
        guard let address = code?.address else { return }
        do {
            devices = try storedKeys()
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
