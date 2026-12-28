/// "The iPad searches" (docs/find-the-pc-again.md, "Way 2"), after a tap alone. A search takes the place of the usual tries at the
/// stored address: they rest until it is over, and `wake` does nothing meanwhile.
extension ClientSession {
    /// The user tapped "Search for my PC". It knocks once at each address of the iPad's network, and where a door opens it tries the
    /// stored key. `onEnd` hears once how it ended.
    ///
    /// **The app calls `stopSearch` at every change of the network,** also to another one with the same addresses, and when the
    /// scanner opens.
    ///
    /// False when it did nothing, and `onEnd` never hears: while a search runs, and unless the session is trying to reach the
    /// stored PC. Also while a PC's goodbye, such as "busy", holds it where a search found it.
    ///
    /// **`onEnd` can run before this returns true,** such as for a VPN. So the app notes that it searches before the call, and takes
    /// that back when this returns false.
    public func search(on network: SearchNetwork, knocker: any Knocker, onEnd: @escaping (SearchEnd) -> Void) -> Bool {
        run {
            // Not the key of the last search, if there is another. The usual tries take turns too.
            var turned = devices
            if let searchedWith { _ = turned.next(notIn: [searchedWith]) }
            guard search == nil, scan == nil, isLookingForPC, let device = turned.current else { return false }
            let (now, old) = (clock.continuous, device.address)
            guard case .clear(let address, let mask, let router) = network else {
                later { onEnd(network == .vpn ? .vpn : .networkUnknown) }
                return true
            }
            guard let own = PCAddress(ipv4: address, port: old.port), allowed.contains(own),
                let range = SearchRange(address: address, mask: mask, router: router, near: old, last: failedDoors)
            else {
                later { onEnd(.networkUnsuited) }
                return true
            }
            guard searches.begin(now) else {
                later { onEnd(.tooOften) }
                return true
            }
            drop()
            detour = nil
            devices = turned
            searchedWith = device.keys.keyId
            search = SearchCourse(range, until: now + SearchCourse.lasts, knocker: knocker, onEnd: onEnd)
            state = .searching
            show(.connecting)
            goOnSearching()
            return true
        }
    }

    /// Ends a search, and the usual tries go on.
    public func stopSearch() {
        run {
            guard search != nil else { return }
            endSearch(.stopped)
            retry()
        }
    }

    private var isLookingForPC: Bool {
        switch state {
        case .waiting: true
        case .handshake(let attempt): !attempt.isPairing
        case .off, .searching, .pairing, .pen: false
        }
    }

    // MARK: The knocks

    /// Whatever is due: the end, knocks that took too long, new ones, and the next device to speak to.
    ///
    /// `knock` and `cancel` are the app's code, which may end the search from inside them. So after each everything is read anew.
    func goOnSearching() {
        let now = clock.continuous
        guard let until = search?.until else { return }
        guard now < until else { return nothingFound() }
        for knock in search?.take(where: { now >= $0.until }) ?? [] { knock.cancel() }
        while let running = search, running.knocks.count < SearchCourse.mostAtOnce, let place = running.rest.first {
            search?.rest.removeFirst()
            // Here too, right before a connection, although the range is made of home addresses.
            guard allowed.contains(place) else { continue }
            knocksMade += 1
            let number = knocksMade
            search?.knocks[number] = .init(address: place, until: now + SearchCourse.knockLasts)
            let knock = running.knocker.knock(at: place) { [weak self] answer in
                guard let self else { return }
                later { self.answered(number, answer) }
                run {}
            }
            // Its search was ended meanwhile.
            guard search?.knocks[number] != nil else { return knock.cancel() }
            search?.knocks[number]?.knock = knock
        }
        guard case .searching = state, let course = search else { return }
        if course.devicesTried < SearchCourse.mostDevices, let door = course.doors.first {
            return speak(at: door)
        }
        if course.knocks.isEmpty || course.devicesTried == SearchCourse.mostDevices { nothingFound() }
    }

    private func answered(_ number: UInt64, _ answer: KnockAnswer) {
        // Its time was over, or that of its search.
        guard let course = search, let waiting = course.knocks[number] else { return }
        switch answer {
        case .opened:
            search?.doors.append(waiting.address)
        case .closed:
            break
        case .localNetworkRefused:
            // A device that was spoken to may have the `key_id`.
            if course.devicesTried == 0 { searches.giveBack() }
            endSearch(.localNetworkRefused)
            return retry()
        }
        search?.knocks[number] = nil
        waiting.knock?.cancel()
        goOnSearching()
    }

    /// Once what goes on now is done.
    private func close(_ knocks: [any Knock]?) {
        for knock in knocks ?? [] { later { knock.cancel() } }
    }

    // MARK: Where a door opened

    /// Tries the stored key there: one key at each device. With two stored, the next search takes the other one.
    private func speak(at place: PCAddress) {
        search?.devicesTried += 1
        close(search?.leaveOut(place))
        search?.place = place
        if search?.devicesTried == SearchCourse.mostDevices { close(search?.stopKnocking()) }
        shake(pairing: false)
    }

    /// It isn't the PC, or it didn't confirm its address. Nothing is noted about the key.
    func deviceFailed() {
        drop()
        state = .searching
        noteFailure()
        goOnSearching()
    }

    /// The PC said, sealed, that it listens elsewhere. That is tried at once, one time in a search, and only where the search could
    /// have knocked. False when it isn't.
    func isFollowing(_ stated: PCAddress?) -> Bool {
        guard let course = search, !course.hasFollowed, let stated, stated != course.place,
            course.places.contains(stated)
        else { return false }
        noteFailure()
        search?.hasFollowed = true
        close(search?.leaveOut(stated))
        search?.place = stated
        shake(pairing: false)
        return true
    }

    private func noteFailure() {
        guard let place = search?.place else { return }
        search?.place = nil
        // The oldest are forgotten: they only lose their place at the end of the row.
        failedDoors = (failedDoors.filter { $0 != place } + [place]).suffix(Self.mostFailedDoors)
    }

    private static let mostFailedDoors = 16

    // MARK: Every end

    /// A goodbye, sealed with the stored key's session. The knocking is over, and the next tries go there for as long as each ends
    /// with one: a device in between can pass on a single one. The stored address stays until the PC has confirmed this one.
    func heldByGoodbye() {
        guard let place = search?.place else { return }
        // Until it has confirmed its address it comes last, like the others.
        noteFailure()
        forgetCode()
        scan = ScanCourse(address: place)
        endSearch(.found)
    }

    private func nothingFound() {
        endSearch(.notFound)
        retry()
    }

    /// The caller sets the next state.
    func endSearch(_ end: SearchEnd) {
        guard var course = search else { return }
        search = nil
        close(course.stopKnocking())
        later { course.onEnd(end) }
    }
}
