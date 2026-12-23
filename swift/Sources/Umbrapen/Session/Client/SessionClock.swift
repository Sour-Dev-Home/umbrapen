/// Two clocks that never go back. Every time limit uses the first, and the PC sees only the second.
public protocol SessionClock {
    /// Goes on while the iPad sleeps, so that a session or a wait isn't stretched by a sleep.
    var continuous: Duration { get }
    /// The clock of the pen's samples, in microseconds: the PC takes their age from it (spec-v0 §5, "Age limit").
    var touchUs: UInt64 { get }
}
