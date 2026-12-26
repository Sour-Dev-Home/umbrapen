public enum BarButton: Sendable, Hashable, CaseIterable {
    case eraser, undo, redo
    /// These two change only what the iPad shows, so the app does them.
    case clearLines, fold
    /// Goes back to the part of the monitor that the session began with. The app hides it while it isn't available.
    case recenter
    /// One step closer and one further away, for hands that can't pinch.
    case zoomIn, zoomOut
    /// A tool that stays on, as the eraser does: the Pencil or one finger moves the view, and the PC gets nothing of the pen.
    case move

    /// The eraser and the app's own work without a connection. The others need a view, which only a session has.
    var needsConnection: Bool { self == .undo || self == .redo }
}

/// The presses that are under way, one to a button. Who may press is up to `BarRules`. It follows `listenForBar` in
/// web/src/input/listen.ts.
struct BarPresses {
    private struct Press {
        var id: Int
        var kind: TouchKind
        var isOnButton = true
    }

    private var presses: [BarButton: Press] = [:]

    /// Those that light up: a press is on them now.
    var held: Set<BarButton> { Set(presses.filter { $0.value.isOnButton }.keys) }

    mutating func began(_ button: BarButton, id: Int, kind: TouchKind) {
        presses[button] = Press(id: id, kind: kind)
    }

    /// `button` is what lies under the touch now.
    mutating func moved(id: Int, on button: BarButton?) {
        for (pressed, press) in presses where press.id == id { presses[pressed]?.isOnButton = pressed == button }
    }

    /// The button that this lift presses: the one it went down on.
    mutating func ended(id: Int, on button: BarButton?) -> BarButton? {
        let pressed = button.flatMap { presses[$0]?.id == id ? $0 : nil }
        drop { _, press in press.id == id }
        return pressed
    }

    mutating func cancelled(id: Int) {
        drop { _, press in press.id == id }
    }

    /// The Pencil touches: a finger that is down now is a resting hand.
    mutating func dropFingers() {
        drop { _, press in press.kind == .finger }
    }

    /// Undo and redo can or can't be pressed from now on: a press begun before that is none.
    mutating func connectionChanged() {
        drop { button, _ in button.needsConnection }
    }

    /// A button that is gone or grey now takes the press under way on it along.
    mutating func keep(where isAvailable: (BarButton) -> Bool) {
        drop { button, _ in !isAvailable(button) }
    }

    mutating func dropAll() {
        presses = [:]
    }

    private mutating func drop(where isGone: (BarButton, Press) -> Bool) {
        presses = presses.filter { !isGone($0.key, $0.value) }
    }
}
