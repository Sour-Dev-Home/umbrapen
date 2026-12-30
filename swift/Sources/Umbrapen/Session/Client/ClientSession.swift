/// The client's side of spec-v0 §5: it pairs with a code, comes back with the stored key and keeps the pen session going.
/// The page's twin is web/src/session/client.ts. What it does otherwise is in the spec, "The native app".
///
/// It starts nothing by itself: the app calls `tick` every few milliseconds while it is in front. Not `Sendable`, so the
/// compiler keeps it on one actor, such as the main one. What the PC sends is handled in ClientSession+Events.swift.
public final class ClientSession {
    enum State {
        case off
        case handshake(HandshakeAttempt)
        case pairing(PairingPhase)
        case pen(PenSession)
        case waiting(until: Duration)
        /// `search` knocks, and no device is being spoken to.
        case searching
    }

    /// How long a code works (spec-v0 §5, "Pairing"), counted from its scan because its age isn't known.
    private static let codeLifetime = Duration.seconds(120)
    /// A wake this soon after one that made a try is put off.
    private static let wakeGap = Duration.seconds(1)

    let clock: any SessionClock
    let ephemeralKeys: any EphemeralKeySource
    let deviceName: String
    let capabilities: Capabilities
    let surface: () -> SurfaceSize
    private let onStatus: (SessionStatus) -> Void
    private let onView: (ShownView?) -> Void
    let onMirroring: (MirrorNotice) -> Void
    private let onCurve: (PCCurve) -> Void
    let allowed: AllowedAddresses

    var state = State.off
    var connection: PCConnection
    var keeper: PairingKeeper
    var code: PairingCode?
    private(set) var codeUntil = Duration.zero
    var codeRetried = false
    /// While the stored keys are tried at the address of a scanned code, or where a search was told goodbye.
    var scan: ScanCourse?
    /// From the tap until it is over, also while one of its devices is spoken to.
    var search: SearchCourse?
    var searches = SearchLimit()
    /// The `key_id` of the last search.
    var searchedWith: [UInt8]?
    /// The oldest first.
    var failedDoors: [PCAddress] = []
    /// Never the same number again, so that a late answer is nobody's.
    var knocksMade: UInt64 = 0
    /// `asksToPairAgain` is on show, and `code` waits for the yes.
    var isAsking = false
    /// Where the PC said that it listens, when that wasn't where the last try went: the next one goes there, once.
    var detour: PCAddress?
    var devices = DeviceKeys()
    var plan = RetryPlan()
    var mirroring = MirrorCourse()
    /// What to say once a deletion that failed has worked.
    private var afterDeletion = SessionStatus.notPaired
    /// The PC removed one key, and the user still wants a connection: another key that is left then is used.
    private var goesOnAfterDeletion = false
    private var wokenAt: Duration?
    /// The Wi-Fi may only be back now, so a wake that was put off is made up for.
    private var wakeOwed = false
    private var status: SessionStatus?
    private(set) var toldView: ShownView?
    /// `DrawingInput` hears of a view before the app does, so the app has nothing to pass on.
    var inputHearsView: (ShownView?) -> Void = { _ in }
    private var isRunning = false
    private var events: [() -> Void] = []

    /// `deviceName` is what the PC's user is asked to allow. It is cut to 64 bytes. `surface` is asked at every `tick`, and
    /// `onStatus` told of every change. `onView` gets the part of the PC's monitor to show, and nil once its session is over.
    /// An app without `onMirroring` never shows a picture.
    ///
    /// `onCurve` gets an older PC's curve, at most once in each session and right after `.connected`. Only an app with
    /// `Capabilities.ownPenFeel` is told one. A PC since 2026-12-28 sends none, and one too old to know the bit sends none
    /// either, but puts its curve on top.
    public convenience init(
        opener: any TransportOpener, clock: any SessionClock, storage: any PairingStorage, deviceName: String,
        capabilities: Capabilities, surface: @escaping () -> SurfaceSize, onStatus: @escaping (SessionStatus) -> Void,
        onView: @escaping (ShownView?) -> Void, onMirroring: @escaping (MirrorNotice) -> Void = { _ in },
        onCurve: @escaping (PCCurve) -> Void = { _ in }
    ) {
        self.init(
            opener: opener, clock: clock, storage: storage, ephemeralKeys: SystemEphemeralKeys(),
            deviceName: deviceName, capabilities: capabilities, surface: surface, onStatus: onStatus, onView: onView,
            onMirroring: onMirroring, onCurve: onCurve, allowed: .home)
    }

    /// For `CoreClient`, whose PC isn't in a home network. No app can call it.
    package convenience init(
        opener: any TransportOpener, clock: any SessionClock, storage: any PairingStorage, deviceName: String,
        capabilities: Capabilities, surface: @escaping () -> SurfaceSize, onStatus: @escaping (SessionStatus) -> Void,
        onView: @escaping (ShownView?) -> Void, onMirroring: @escaping (MirrorNotice) -> Void,
        onCurve: @escaping (PCCurve) -> Void, allowed: AllowedAddresses
    ) {
        self.init(
            opener: opener, clock: clock, storage: storage, ephemeralKeys: SystemEphemeralKeys(),
            deviceName: deviceName, capabilities: capabilities, surface: surface, onStatus: onStatus, onView: onView,
            onMirroring: onMirroring, onCurve: onCurve, allowed: allowed)
    }

    /// Only tests pass their own ephemeral keys.
    init(
        opener: any TransportOpener, clock: any SessionClock, storage: any PairingStorage,
        ephemeralKeys: any EphemeralKeySource, deviceName: String, capabilities: Capabilities,
        surface: @escaping () -> SurfaceSize, onStatus: @escaping (SessionStatus) -> Void,
        onView: @escaping (ShownView?) -> Void, onMirroring: @escaping (MirrorNotice) -> Void,
        onCurve: @escaping (PCCurve) -> Void, allowed: AllowedAddresses
    ) {
        connection = PCConnection(opener)
        self.clock = clock
        keeper = PairingKeeper(storage)
        self.ephemeralKeys = ephemeralKeys
        self.deviceName = PairingPhase.fitting(deviceName)
        self.capabilities = capabilities
        self.surface = surface
        self.onStatus = onStatus
        self.onView = onView
        self.onMirroring = onMirroring
        self.onCurve = onCurve
        self.allowed = allowed
    }

    // MARK: What the app asks for

    /// Makes a new pairing with a code, in place of whatever is going on. An earlier pairing stays stored until the PC has
    /// saved this one. **For a code that the user scans, call `scan`:** it keeps an earlier pairing.
    public func pair(with code: PairingCode) {
        run {
            end()
            guard allowed.contains(code.address) else { return showEnd(.codeNotFromHome) }
            begin(code)
        }
    }

    func begin(_ code: PairingCode) {
        take(code)
        shake(pairing: true)
        showConnecting()
    }

    func take(_ code: PairingCode) {
        self.code = code
        codeUntil = clock.continuous + Self.codeLifetime
        codeRetried = false
    }

    /// Its 2 minutes count as over.
    func forgetCode() {
        code = nil
        codeUntil = clock.continuous
    }

    /// Unless there was nothing to try, and it has stopped already.
    func showConnecting() {
        if case .handshake = state { show(.connecting) }
    }

    /// Connects with the stored pairing, and goes on trying until `stop` or `suspend`. Does nothing when something is
    /// going on already. It is also the no to `asksToPairAgain`.
    public func connect() {
        run {
            guard case .off = state else { return }
            (code, isAsking) = (nil, false)
            keeper.pay(clock.continuous)
            do {
                devices = try storedKeys()
            } catch {
                goesOnAfterDeletion = keeper.owesDeletion && afterDeletion == .removed
                return show(keeper.owesDeletion ? .keyNotDeleted : .keyNotReadable)
            }
            guard devices.current != nil else {
                return show(keeper.owesDeletion ? .keyNotDeleted : devices.hasLeftOut ? .scanNeeded : .notPaired)
            }
            plan = RetryPlan()
            shake(pairing: false)
            showConnecting()
        }
    }

    /// The app is in front again, or the network is back: a try that waits or is under way is made now. It costs none of the
    /// waits.
    public func wake() {
        run { wakeNow() }
    }

    /// Sends what is due and applies the limits.
    public func tick() {
        run { tickNow() }
    }

    /// Ends whatever is going on and drops the keys from memory. What is stored stays. It says `Bye`,
    /// which also ends mirroring. When the mirroring PC can't hear that now, it gets a stop in its next session, if there is
    /// one with the same key (docs/reference/connection-states.md). An app that leaves the front calls `suspend` instead.
    public func stop() {
        run { end() }
    }

    /// The user removes the PC: ends everything and deletes what is stored. This iPad stays in the PC's own list. When
    /// deleting fails, the status says so.
    public func removePC() {
        run {
            end()
            keeper.deleteEverything(clock.continuous)
            showEnd(.notPaired)
        }
    }

    // MARK: Turns

    /// Every way in goes through here. What a transport reports meanwhile, from inside a call to it, waits until the call is
    /// done: it could change the state under the code that is using it.
    @discardableResult
    func run<T>(_ work: () -> T) -> T {
        // From inside `onStatus`, `onCurve`, `onView` or `onMirroring`.
        guard !isRunning else { return work() }
        isRunning = true
        defer { isRunning = false }
        let result = work()
        tell()
        while !events.isEmpty {
            events.removeFirst()()
            tell()
        }
        return result
    }

    /// In the turn that runs, or in the next one, once what goes on now is done.
    func later(_ work: @escaping () -> Void) { events.append(work) }

    /// Again after each, because the app may have ended the session from inside it.
    private func tell() {
        while tellCurve() || tellView() || tellMirroring() {}
    }

    /// False when there was nothing new.
    private func tellCurve() -> Bool {
        guard case .pen(var session) = state, let curve = session.takeCurve() else { return false }
        state = .pen(session)
        onCurve(curve)
        return true
    }

    func open(_ address: PCAddress) {
        connection.open(address) { [weak self] event in
            guard let self else { return }
            later { self.handle(event) }
            run {}
        }
    }

    /// False when there was nothing new.
    private func tellView() -> Bool {
        let view: ShownView? = if case .pen(let session) = state { session.view } else { nil }
        guard view != toldView else { return false }
        toldView = view
        inputHearsView(view)
        onView(view)
        return true
    }

    func show(_ new: SessionStatus) {
        guard new != status else { return }
        status = new
        onStatus(new)
    }

    // MARK: Time

    func tickNow() {
        let now = clock.continuous
        if keeper.owesDeletion {
            keeper.tick(now)
            if !keeper.owesDeletion, status == .keyNotDeleted { deletionWorked() }
        }
        dropOldCode()
        if wakeOwed, let wokenAt, now - wokenAt >= Self.wakeGap {
            wakeOwed = false
            // A try that has reached the PC goes on.
            if case .handshake(let attempt) = state, attempt.hasReachedPC {} else { wakeNow() }
        }
        goOnSearching()
        switch state {
        case .off, .searching:
            break
        case .waiting(let until):
            if now >= until { shake(pairing: false) }
        case .handshake(let attempt):
            tickHandshake(attempt, now)
        case .pairing(var phase):
            guard !phase.link.isOver else { return lost() }
            phase.tick(now)
            state = .pairing(phase)
        case .pen(var session):
            guard !session.link.isOver else { return lost() }
            guard !session.isOverdue(now) else { return unconfirmed(session) }
            session.tick(now, surface: surface())
            state = .pen(session)
        }
    }

    /// Nothing is owed any more, so whatever is still stored may be used.
    private func deletionWorked() {
        guard case .off = state, afterDeletion == .removed else { return show(afterDeletion) }
        do {
            let left = try storedKeys()
            guard left.current != nil else { return show(left.hasLeftOut ? .scanNeeded : .removed) }
            // The user has left. The next `connect` finds the key.
            guard goesOnAfterDeletion else { return }
            devices = left
            goOn()
        } catch {
            show(.keyNotReadable)
        }
    }

    /// With the other key, after the PC removed one. The removed one may still be owed to go, and the user may leave and come
    /// back before it has: then too the other one is used.
    func goOn() {
        afterDeletion = .removed
        goesOnAfterDeletion = false
        detour = nil
        plan = RetryPlan()
        shake(pairing: false)
        showConnecting()
    }

    private func wakeNow() {
        let now = clock.continuous
        // Both can come at once, and a try that has only begun must not be thrown away.
        if let wokenAt, now - wokenAt < Self.wakeGap {
            wakeOwed = true
            return
        }
        wakeOwed = false
        // A search tries the stored address too, and one that begins anew at each wake would never end.
        guard search == nil else { return }
        if let link, link.isOver {
            lost()
            // Leaving it may have tried again already.
            if case .handshake = state {
                wokenAt = now
                return
            }
        }
        switch state {
        case .handshake(let attempt):
            // A new try would lose the warning to choose Deny.
            guard attempt.hint != .codeAlreadyUsed else { return }
            shake(pairing: attempt.isPairing)
        case .waiting:
            plan.giveBack()
            shake(pairing: false)
        case .off, .searching, .pairing, .pen:
            return
        }
        wokenAt = now
    }

    // MARK: Leaving

    var link: SessionLink? {
        switch state {
        case .pairing(let phase): phase.link
        case .pen(let session): session.link
        case .off, .handshake, .waiting, .searching: nil
        }
    }

    func end(saysBye: Bool = true) {
        if saysBye {
            if let link, !link.isOver { link.send(.bye(Bye(reason: .finished))) }
            mirroring.left(hearing: hearingKeyId, timeUs: clock.touchUs, clock.continuous)
        }
        leave()
        goesOnAfterDeletion = false
    }

    /// The key whose PC certainly takes a `Bye` now. In a pairing it ends no mirroring. Before the `HelloAck` it does, but
    /// nothing has shown yet that the PC took the session, so a stop is owed as well: one too many is ignored.
    private var hearingKeyId: [UInt8]? {
        guard let inputLink, !inputLink.isOver else { return nil }
        return devices.current?.keys.keyId
    }

    /// Drops the connection and every key in memory.
    func leave() {
        endSearch(.stopped)
        drop()
        state = .off
        code = nil
        scan = nil
        isAsking = false
        detour = nil
        devices = DeviceKeys()
        wakeOwed = false
    }

    /// Drops the session's keys and the connection. The caller sets the next state.
    func drop() {
        link?.close()
        connection.leave()
        mirroring.lost(clock.continuous)
    }

    /// Why it has stopped. While a key that must go is still stored, that is said first, but for the warning to choose Deny.
    func showEnd(_ status: SessionStatus) {
        afterDeletion = status
        goesOnAfterDeletion = keeper.owesDeletion && status == .removed
        show(keeper.owesDeletion && status != .codeAlreadyUsed ? .keyNotDeleted : status)
    }
}
