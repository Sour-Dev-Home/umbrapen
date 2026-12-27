/// "Scan again, stay paired" (docs/find-the-pc-again.md, "Way 1"): the stored keys are tried at the address of a scanned code.
struct ScanCourse {
    /// What a device there has shown in a sealed way. A device in between can pass all of it on.
    enum Heard {
        case nothing
        /// It knows a stored key, so pairing again isn't the answer.
        case reply
        /// The last try ended with one, such as "busy": then it is worth going on there after the code's 2 minutes too.
        case goodbye
    }

    let address: PCAddress
    var heard = Heard.nothing
    /// Something there said "update required". Not authenticated, so it only goes to the app with the question.
    var needsUpdate = false
    /// The keys that got no answer there on an open connection.
    var silent: Set<[UInt8]> = []
}

extension ClientSession {
    /// The user scanned a code. Without a stored pairing it pairs. With one, it tries the stored key at the code's address:
    /// the code's secret isn't used and the iPad's name isn't sent. Once the PC has confirmed that address, it is stored in
    /// place of the old one, and the secret is dropped.
    ///
    /// When a device there leaves the stored key without an answer, it stops with `asksToPairAgain`. Then the app calls
    /// `pairWithScannedCode` for a yes, and `connect` to go on with the stored pairing as it was.
    public func scan(_ code: PairingCode) {
        run {
            end()
            guard allowed.contains(code.address) else { return showEnd(.codeNotFromHome) }
            keeper.pay(clock.continuous)
            scan = ScanCourse(address: code.address)
            do {
                devices = try storedKeys()
            } catch {
                scan = nil
                return showEnd(.keyNotReadable)
            }
            guard devices.current != nil else {
                scan = nil
                return begin(code)
            }
            take(code)
            plan = RetryPlan()
            shake(pairing: false)
            showConnecting()
        }
    }

    /// The user's yes to `asksToPairAgain`: a new pairing with the code that was scanned. The stored one stays until the PC has
    /// saved the new one. Without the question it does nothing.
    public func pairWithScannedCode() {
        run {
            guard isAsking else { return }
            isAsking = false
            guard code != nil, clock.continuous < codeUntil else {
                leave()
                return showEnd(.codeExpired)
            }
            shake(pairing: true)
            showConnecting()
        }
    }

    // MARK: The keys

    /// A key whose address is refused stays stored but isn't tried, unless a scan gives it another address.
    func storedKeys() throws -> DeviceKeys {
        let isScanning = scan != nil
        return DeviceKeys(try keeper.load()) { [allowed] in isScanning || allowed.contains($0) }
    }

    /// The PC has said, sealed, that it listens where the session runs. Only that replaces a stored address. When storing
    /// fails, the pen works, and the next `HelloAck` tries again.
    func confirmed(_ address: PCAddress) {
        endSearch(.found)
        failedDoors.removeAll { $0 == address }
        scan = nil
        code = nil
        detour = nil
        guard let keyId = devices.current?.keys.keyId else { return }
        keeper.move(keyId, to: address)
        devices.moved(to: address)
    }

    // MARK: A try that failed

    /// The PC didn't confirm that it listens at this address, so something may be in between. Nothing more is sent here, not
    /// even a goodbye. An older PC program looks the same, so for everything else it counts as no answer.
    func unconfirmed(_ session: PenSession) {
        if search != nil {
            if !isFollowing(session.stated) { deviceFailed() }
            return
        }
        scan?.heard = .reply
        // Once: what is said on the detour leads to no other.
        let isDetour = detour != nil
        if !isDetour, let stated = session.stated, stated != session.address, allowed.contains(stated) {
            return retry(because: .unconfirmed, next: stated)
        }
        devices.next()
        retry(because: .unconfirmed)
    }

    /// The stored key in use got no valid reply.
    func storedKeyUnanswered(_ attempt: HandshakeAttempt) {
        guard search == nil else { return deviceFailed() }
        // Not where the key was stored for, so its silence says nothing about it.
        if detour != nil {
            devices.next()
            return retry(hint: attempt.hint)
        }
        guard let course = scan else {
            devices.unanswered(attempt)
            return retry(hint: attempt.hint)
        }
        if attempt.hint == .updateRequired { scan?.needsUpdate = true }
        guard course.heard == .nothing else {
            // One goodbye, passed on by a device in between, must not hold the app here for ever.
            scan?.heard = .reply
            devices.next()
            return retry(hint: attempt.hint)
        }
        guard attempt.hasReachedPC else { return retry(says: .unreachable) }
        if let keyId = devices.current?.keys.keyId { scan?.silent.insert(keyId) }
        guard let silent = scan?.silent, devices.next(notIn: silent) else { return ask() }
        // At once: the user is waiting for the question.
        shake(pairing: false)
        showConnecting()
    }

    private func ask() {
        let scanned = code
        let needsUpdate = scan?.needsUpdate ?? false
        leave()
        code = scanned
        isAsking = true
        showEnd(.asksToPairAgain(needsUpdate: needsUpdate))
    }

    // MARK: The code's 2 minutes

    var isCodeOver: Bool { clock.continuous >= codeUntil }

    /// While a pairing runs, the code is needed until its end.
    func dropOldCode() {
        if isCodeOver, scan != nil || isAsking { code = nil }
    }

    /// Nothing at the scanned address was worth staying for: back to what is stored. False when that can't be tried, and then
    /// it has stopped.
    func isBackFromScan() -> Bool {
        scan = nil
        code = nil
        do {
            devices = try storedKeys()
        } catch {
            finish(.keyNotReadable)
            return false
        }
        guard devices.current == nil else { return true }
        finish(devices.hasLeftOut ? .scanNeeded : .notPaired)
        return false
    }
}
