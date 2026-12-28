/// One search, from the tap to its end.
struct SearchCourse {
    static let mostAtOnce = 32
    static let knockLasts = Duration.seconds(1)
    /// So many get the `key_id`, and one more if a PC names its address.
    static let mostDevices = 3
    /// 8 s for the knocks and 7 s for each of three silent devices, which go on side by side.
    static let lasts = Duration.seconds(30)

    struct Waiting {
        let address: PCAddress
        let until: Duration
        /// Nil while `knock(at:)` runs.
        var knock: (any Knock)?
    }

    let places: [PCAddress]
    let until: Duration
    let knocker: any Knocker
    let onEnd: (SearchEnd) -> Void
    /// Not knocked at yet.
    var rest: ArraySlice<PCAddress>
    var knocks: [UInt64: Waiting] = [:]
    /// Something listens there, and nobody has spoken to it yet.
    var doors: [PCAddress] = []
    var devicesTried = 0
    /// A PC named another address in this search, and it was tried.
    var hasFollowed = false
    /// Where the stored key is tried now.
    var place: PCAddress?

    init(_ range: SearchRange, until: Duration, knocker: any Knocker, onEnd: @escaping (SearchEnd) -> Void) {
        places = range.places
        rest = places[...]
        self.until = until
        self.knocker = knocker
        self.onEnd = onEnd
    }

    // Nobody hears of the knocks that these return, and the caller closes them once it is done with the course: the app's code
    // runs in there, and could end the search.

    mutating func take(where isOver: (Waiting) -> Bool = { _ in true }) -> [any Knock] {
        let over = knocks.filter { isOver($0.value) }
        for number in over.keys { knocks[number] = nil }
        return over.values.compactMap(\.knock)
    }

    /// No knock and no further try goes there.
    mutating func leaveOut(_ address: PCAddress) -> [any Knock] {
        rest = rest.filter { $0 != address }[...]
        doors.removeAll { $0 == address }
        return take { $0.address == address }
    }

    mutating func stopKnocking() -> [any Knock] {
        rest = []
        return take()
    }
}

/// How often the user may search. Only in memory: each search needs a tap anyway.
struct SearchLimit {
    private static let most = 3
    private static let within = Duration.seconds(600)

    private var begun: [Duration] = []

    /// False when it is too soon.
    mutating func begin(_ now: Duration) -> Bool {
        begun.removeAll { now - $0 >= Self.within }
        guard begun.count < Self.most else { return false }
        begun.append(now)
        return true
    }

    /// The last one doesn't count.
    mutating func giveBack() {
        _ = begun.popLast()
    }
}
