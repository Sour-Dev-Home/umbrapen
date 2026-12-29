"""Writes the shared test vectors, valid.json, invalid.json, pictures.json, tiles.json, views.json and pairing-codes.json,
next to this script.

Usage: python docs/protocol/vectors/make_vectors.py [--check]

--check writes nothing and fails when the files differ from what this script would write; scripts/check.sh runs it.

It packs bytes straight from spec-v0.md section 3 and shares no code with any codec, so a codec can't agree with its
own mistake. Floats are values that f32 holds exactly.
"""

from __future__ import annotations

import base64
import json
import math
import pathlib
import struct
import sys
from fractions import Fraction

NAN = b"\x00\x00\xc0\x7f"
# The f32 values nearest to the limits. Both are slightly above the real numbers, and still allowed.
HALF_PI = struct.unpack("<f", struct.pack("<f", math.pi / 2))[0]
TWO_PI = struct.unpack("<f", struct.pack("<f", math.tau))[0]
OVER_HALF_PI, OVER_TWO_PI = (struct.unpack("<f", struct.pack("<I", struct.unpack("<I", struct.pack("<f", v))[0] + 1))[0]
                             for v in (HALF_PI, TWO_PI))
U64_MAX = 2**64 - 1
SENT = 1_000_000
KEY_ID = bytes(range(16))
KEY = bytes(range(100, 132))
HOME_ADDRESS = bytes((192, 168, 1, 20))
# Made-up test keys for the mirroring offer: never used by any device.
TEST_AGENT_KEY = bytes(range(0x80, 0xA0))
TEST_CLIENT_KEY = bytes(range(0xC0, 0xE0))
# The longest side of a picture (spec-v0 section 5, "Mirroring").
MAX_SIDE = 1920
# The known header of a picture: type, header length, view, width, height and the four edges of its area.
PICTURE_HEADER = 23
SAMPLE_FLOATS =("x", "y", "pressure", "altitude", "azimuth", "hover_z")
DOWN = {"dt_us": -4000, "x": 0.25, "y": 0.75, "pressure": 0.5, "altitude": 1.0, "azimuth": 3.0, "hover_z": None,
        "phase": 1, "flags": 0, "update_index": 7}
HOVER = {"dt_us": 0, "x": 0.0, "y": 1.0, "pressure": 0.0, "altitude": None, "azimuth": None, "hover_z": 0.5,
         "phase": 0, "flags": 2, "update_index": 0}
PREDICTED = DOWN | {"dt_us": 8000, "x": 0.375, "phase": 2, "flags": 1, "update_index": 0}


def f32(value: float | None) -> bytes:
    return NAN if value is None else struct.pack("<f", value)


def message(kind: int, body: bytes, seq: int = 1, version: int = 0, length: int | None = None) -> bytes:
    return struct.pack("<BBHI", version, kind, 8 + len(body) if length is None else length, seq) + body


def sample(s: dict) -> bytes:
    return (struct.pack("<i", s["dt_us"]) + b"".join(f32(s[name]) for name in SAMPLE_FLOATS)
            + struct.pack("<BBI", s["phase"], s["flags"], s["update_index"]))


def pen(real: list[dict], predicted: list[dict] = [], stroke: int = 3, sent: int = SENT) -> bytes:
    counts = struct.pack("<HQBB", stroke, sent, len(real), len(predicted))
    return counts + b"".join(sample(s) for s in real + predicted)


def pen_fields(real: list[dict], predicted: list[dict] = [], stroke: int = 3, sent: int = SENT) -> dict:
    return {"type": "PenFrame", "stroke": stroke, "sent_us": str(sent), "real": real, "predicted": predicted}


def hello(low: int = 0, high: int = 0, kind: int = 1, caps: int = 0b110, width: float = 834.0,
          height: float = 1112.0) -> bytes:
    return struct.pack("<BBBHff", low, high, kind, caps, width, height)


def name(text: bytes, length: int | None = None) -> bytes:
    return bytes([len(text) if length is None else length]) + text


def offer(mirroring: int = 7, agent_key: bytes = TEST_AGENT_KEY, client_key: bytes = TEST_CLIENT_KEY) -> bytes:
    return struct.pack("<I", mirroring) + agent_key + client_key


def picture(kind: int = 1, view: int = 3, width: int = 1920, height: int = 1080,
            area: tuple = (0.25, 0.5, 0.75, 0.75), jpeg: bytes = b"\xff\xd8\xff\xd9", length: int | None = None,
            extra: bytes = b"") -> bytes:
    """`area` is left, top, right, bottom; `extra` is what a newer sender adds to the header."""
    header = PICTURE_HEADER + len(extra) if length is None else length
    return (struct.pack("<BBBHH", kind, header, view, width, height) + b"".join(f32(v) for v in area) + extra
            + jpeg)


def as_f32(value: float) -> float:
    return struct.unpack("<f", struct.pack("<f", value))[0]


# A HelloAck without the curve that an older PC appends for an app with its own pen feel.
ACK = struct.pack("<BHHH", 0, 240, 100, 250)
SIX_POINTS = ((0.125, 0.0625), (0.25, 0.125), (0.375, 0.25), (0.5, 0.5), (0.75, 0.875), (0.875, 0.9375))


def curve(start: float | None = 0.125, end: float | None = 0.875, power: float | None = 2.0, points: tuple = (),
          count: int | None = None) -> bytes:
    return (f32(start) + f32(end) + f32(power) + bytes([len(points) if count is None else count])
            + b"".join(f32(along) + f32(up) for along, up in points))


def curve_fields(start: float = 0.125, end: float = 0.875, power: float = 2.0, points: tuple = ()) -> dict:
    return {"start": start, "end": end, "power": power, "points": [{"along": a, "up": u} for a, u in points]}


def wanted(left: float | None = 0.25, top: float | None = 0.5, size: float | None = 0.375) -> bytes:
    return struct.pack("<Q", SENT) + f32(left) + f32(top) + f32(size)


# On a monitor of 1920 x 1080, an area and a view in it, both as edges in the monitor's pixels. The agent sends the whole
# monitor as the area; the message can hold less.
AREA = (240, 135, 1680, 945)
VIEW = (600, 540, 1140, 844)


def shown(number: int = 3, answers: int = 9, monitor: tuple = (1920, 1080), area: tuple = AREA,
          view: tuple = VIEW, fingers: int = 3) -> bytes:
    return struct.pack("<BI10HB", number, answers, *monitor, *area, *view, fingers)


def shown_fields(number: int = 3, answers: int = 9, monitor: tuple = (1920, 1080), area: tuple = AREA,
                 view: tuple = VIEW, fingers: int = 3) -> dict:
    return {"type": "ShownView", "number": number, "answers": answers, "monitor_w": monitor[0],
            "monitor_h": monitor[1], "area": list(area), "view": list(view), "fingers": fingers}


STAGES = ("event", "build", "encrypt", "wait")
BUCKETS = 24
# The limits of spec-v0 section 3, "Diagnostics".
MAX_COUNT = 15_000
MAX_TIME_US = 60_000_000
MAX_QUEUED = 16_777_216


def stage(max_us: int = 0, counts: dict[int, int] = {}) -> dict:
    return {"max_us": max_us, "counts": [counts.get(i, 0) for i in range(BUCKETS)]}


def diagnostics_fields(**change: object) -> dict:
    return {"type": "Diagnostics", "waited_frames": 0, "max_queued_bytes": 0, "untimed_waits": 0, "below_zero": 0,
            "late_timers": 0, "max_late_us": 0} | {name: stage() for name in STAGES} | change


def diagnostics(**change: object) -> bytes:
    m = diagnostics_fields(**change)
    head = struct.pack("<HIHHHI", m["waited_frames"], m["max_queued_bytes"], m["untimed_waits"], m["below_zero"],
                       m["late_timers"], m["max_late_us"])
    return head + b"".join(struct.pack(f"<I{BUCKETS}H", m[n]["max_us"], *m[n]["counts"]) for n in STAGES)


def valid() -> list[dict]:
    out: list[dict] = []

    def add(title: str, data: bytes, fields: dict, seq: int = 1, reencodes: bool = True) -> None:
        entry = {"name": title, "hex": data.hex(), "message": {"seq": seq} | fields}
        out.append(entry if reencodes else entry | {"reencodes": False})

    hello_fields = {"type": "Hello", "min_ver": 0, "max_ver": 0, "client_kind": 1, "caps": 6, "surface_w_pt": 834.0,
                    "surface_h_pt": 1112.0}
    add("hello from the web page", message(0x01, hello()), hello_fields)
    add("hello from the app with every known and one unknown capability", message(0x01, hello(kind=2, caps=0x81FF)),
        hello_fields | {"client_kind": 2, "caps": 0x81FF})
    add("hello from an app that takes tiles", message(0x01, hello(kind=2, caps=0x103)),
        hello_fields | {"client_kind": 2, "caps": 0x103})
    add("hello with bytes appended by a newer minor version", message(0x01, hello() + b"\x01\x02\x03"), hello_fields,
        reencodes=False)
    add("hello from an app that applies its own pen feel", message(0x01, hello(kind=2, caps=0x83)),
        hello_fields | {"client_kind": 2, "caps": 0x83})
    ack = {"type": "HelloAck", "version": 0, "max_rate_hz": 240, "contact_timeout_ms": 100, "range_timeout_ms": 250}
    add("hello ack", message(0x02, ACK), ack)
    for title, change in (("without points", {}), ("with one point", {"points": SIX_POINTS[:1]}),
                          ("with two points, one close to its start",
                           {"points": ((as_f32(0.06), as_f32(0.41)), (as_f32(0.65), as_f32(0.79)))}),
                          ("with six points", {"points": SIX_POINTS}),
                          # As far as each may go, and the points as near each other.
                          ("at its limits", {"start": 0.25, "end": as_f32(0.35), "power": 0.25,
                                             "points": tuple((as_f32(0.04 * i), as_f32(0.001 * i)) for i in (1, 2))}),
                          ("at its other limits", {"start": 0.0, "end": 1.0, "power": 4.0})):
        add(f"hello ack with a curve {title}", message(0x02, ACK + curve(**change)),
            ack | {"curve": curve_fields(**change)})
    add("hello ack with a curve and bytes appended by a newer minor version", message(0x02, ACK + curve() + b"\x01\x02"),
        ack | {"curve": curve_fields()}, reencodes=False)
    # A curve that isn't right is none, and the message still counts.
    pointed = curve(points=SIX_POINTS)
    for title, tail in (("one byte", curve()[:1]), ("no count", curve()[:-1]), ("half a point", pointed[:-4]),
                        ("a byte short", pointed[:-1]),
                        ("7 points", curve(points=SIX_POINTS + ((0.9375, 0.96875),))),
                        ("255 points", curve(count=255) + bytes(2040)),
                        ("a NaN start", curve(start=None)), ("a NaN end", curve(end=None)),
                        ("a NaN power", curve(power=None)), ("a start below 0", curve(start=-0.125)),
                        ("a start above 0.25", curve(start=0.375)), ("an end below 0.35", curve(end=0.25)),
                        ("an end above 1", curve(end=1.5)), ("a power below 0.25", curve(power=0.125)),
                        ("a power above 4", curve(power=5.0)), ("an infinite power", curve(power=math.inf)),
                        ("a NaN point", curve(points=((None, 0.5),))), ("a NaN height", curve(points=((0.5, None),))),
                        ("an infinite point", curve(points=((math.inf, 0.5),))),
                        ("points that go back", curve(points=((0.75, 0.25), (0.25, 0.75)))),
                        ("points that fall", curve(points=((0.25, 0.75), (0.75, 0.25)))),
                        ("points too close sideways", curve(points=((0.25, 0.25), (0.28125, 0.5)))),
                        ("points too close in height", curve(points=((0.25, 0.25), (0.5, 0.25048828125)))),
                        ("a point too near its start", curve(points=((0.03125, 0.5),))),
                        ("a point at its end", curve(points=((1.0, 1.0),)))):
        add(f"hello ack with a curve that isn't one: {title}", message(0x02, ACK + tail), ack, reencodes=False)
    add("pairing key", message(0x03, KEY_ID + KEY), {"type": "PairingKey", "key_id": KEY_ID.hex(), "key": KEY.hex()})
    add("pairing key ack", message(0x04, KEY_ID), {"type": "PairingKeyAck", "key_id": KEY_ID.hex()})
    add("device name", message(0x05, name(b"iPad")), {"type": "DeviceName", "name": "iPad"})
    accented = "Zoë’s iPad ✏"
    add("device name with characters of 2 and 3 bytes", message(0x05, name(accented.encode())),
        {"type": "DeviceName", "name": accented})
    add("device name of 64 bytes", message(0x05, name(b"n" * 64)), {"type": "DeviceName", "name": "n" * 64})
    add("pen frame with one touching sample", message(0x10, pen([DOWN])), pen_fields([DOWN]))
    add("pen frame hovering with unknown angles", message(0x10, pen([HOVER])), pen_fields([HOVER]))
    add("pen frame with two real samples and one predicted", message(0x10, pen([DOWN, HOVER], [PREDICTED])),
        pen_fields([DOWN, HOVER], [PREDICTED]))
    add("pen frame with 32 samples", message(0x10, pen([DOWN] * 30, [PREDICTED] * 2)),
        pen_fields([DOWN] * 30, [PREDICTED] * 2))
    edges = DOWN | {"x": 1.0, "y": 0.0, "pressure": 1.0, "altitude": 0.0, "azimuth": 0.0, "phase": 5, "flags": 0xFF,
                    "update_index": 0xFFFFFFFF, "dt_us": -SENT}
    add("pen frame at the edges of its ranges", message(0x10, pen([edges], stroke=0xFFFF), seq=0xFFFFFFFF),
        pen_fields([edges], stroke=0xFFFF), seq=0xFFFFFFFF)
    tops = HOVER | {"altitude": HALF_PI, "azimuth": TWO_PI, "hover_z": 1.0}
    add("pen frame with every angle at its top", message(0x10, pen([tops])), pen_fields([tops]))
    add("estimate update at the top of its ranges",
        message(0x11, struct.pack("<I", 7) + f32(1.0) + f32(HALF_PI) + f32(TWO_PI)),
        {"type": "EstimateUpdate", "update_index": 7, "pressure": 1.0, "altitude": HALF_PI, "azimuth": TWO_PI})
    other_nan = message(0x10, pen([HOVER])).replace(NAN, b"\x01\x00\xc0\xff")
    add("pen frame with another NaN", other_nan, pen_fields([HOVER]), reencodes=False)
    add("estimate update that changes only the pressure",
        message(0x11, struct.pack("<I", 7) + f32(0.625) + f32(None) + f32(None)),
        {"type": "EstimateUpdate", "update_index": 7, "pressure": 0.625, "altitude": None, "azimuth": None})
    add("double tap", message(0x12, struct.pack("<QBB", SENT, 1, 2)),
        {"type": "ButtonEvent", "t_us": str(SENT), "kind": 1, "phase": 2})
    add("squeeze began", message(0x12, struct.pack("<QBB", SENT, 2, 1)),
        {"type": "ButtonEvent", "t_us": str(SENT), "kind": 2, "phase": 1})
    add("squeeze ended", message(0x12, struct.pack("<QBB", SENT, 2, 2)),
        {"type": "ButtonEvent", "t_us": str(SENT), "kind": 2, "phase": 2})
    add("two-finger tap", message(0x12, struct.pack("<QBB", SENT, 3, 2)),
        {"type": "ButtonEvent", "t_us": str(SENT), "kind": 3, "phase": 2})
    add("three-finger tap", message(0x12, struct.pack("<QBB", SENT, 4, 2)),
        {"type": "ButtonEvent", "t_us": str(SENT), "kind": 4, "phase": 2})
    for title, tool in (("undo", 1), ("redo", 2)):
        add(f"tool event, {title}", message(0x14, struct.pack("<QBB", SENT, tool, 2)),
            {"type": "ToolEvent", "t_us": str(SENT), "tool": tool, "phase": 2})
    add("tool event with bytes appended by a newer minor version", message(0x14, struct.pack("<QBBB", SENT, 1, 2, 7)),
        {"type": "ToolEvent", "t_us": str(SENT), "tool": 1, "phase": 2}, reencodes=False)
    add("ping", message(0x20, struct.pack("<Q", U64_MAX)), {"type": "Ping", "t_send_us": str(U64_MAX)})
    add("pong", message(0x21, struct.pack("<QQQ", 1, 2, 3)),
        {"type": "Pong", "t_ping_us": "1", "t_recv_us": "2", "t_send_us": "3"})
    add("pen frame with bytes appended by a newer minor version", message(0x10, pen([DOWN]) + b"\x00\x02"),
        pen_fields([DOWN]), reencodes=False)
    add("ping with bytes appended by a newer minor version", message(0x20, struct.pack("<Q", 5) + b"\x01"),
        {"type": "Ping", "t_send_us": "5"}, reencodes=False)
    add("device name that starts with a byte order mark", message(0x05, name(b"\xef\xbb\xbfiPad")),
        {"type": "DeviceName", "name": "\ufeffiPad"})
    add("bye because another device is drawing", message(0x30, b"\x02"), {"type": "Bye", "reason": 2})
    add("bye because the program quits and is back soon", message(0x30, b"\x06"), {"type": "Bye", "reason": 6})
    add("bye with an unknown reason", message(0x30, b"\xc8"), {"type": "Bye", "reason": 200})
    usual = {"waited_frames": 3, "max_queued_bytes": 2490, "untimed_waits": 1, "below_zero": 2, "late_timers": 4,
             "max_late_us": 33_000, "event": stage(9_000, {4: 200, 10: 1}), "build": stage(1_000, {0: 180, 4: 21}),
             "encrypt": stage(2_000, {0: 201}), "wait": stage(12_000, {0: 198, 12: 3})}
    add("diagnostics of one second of drawing", message(0x13, diagnostics(**usual)), diagnostics_fields(**usual))
    add("diagnostics with nothing measured", message(0x13, diagnostics()), diagnostics_fields())
    tops = {"waited_frames": MAX_COUNT, "max_queued_bytes": MAX_QUEUED, "untimed_waits": MAX_COUNT,
            "below_zero": MAX_COUNT, "late_timers": MAX_COUNT, "max_late_us": MAX_TIME_US} | {
                name: stage(MAX_TIME_US, {i: MAX_COUNT for i in range(BUCKETS)}) for name in STAGES}
    add("diagnostics at the top of every range", message(0x13, diagnostics(**tops)), diagnostics_fields(**tops))
    offer_fields = {"type": "MirrorOffer", "mirroring": 7, "agent_key": TEST_AGENT_KEY.hex(),
                    "client_key": TEST_CLIENT_KEY.hex()}
    add("mirror offer with made-up test keys", message(0x40, offer()), offer_fields)
    add("mirror offer with bytes appended by a newer minor version", message(0x40, offer() + b"\x01"), offer_fields,
        reencodes=False)
    add("picture shown, none yet", message(0x41, struct.pack("<Q", 0)), {"type": "PictureShown", "shown": "0"})
    add("picture shown at the largest number", message(0x41, struct.pack("<Q", U64_MAX)),
        {"type": "PictureShown", "shown": str(U64_MAX)})
    for title, kind in (("a touch", 1), ("stop", 2)):
        add(f"mirror signal, {title}", message(0x42, struct.pack("<QB", SENT, kind)),
            {"type": "MirrorSignal", "t_us": str(SENT), "kind": kind})
    add("mirror signal with bytes appended by a newer minor version", message(0x42, struct.pack("<QBB", SENT, 1, 7)),
        {"type": "MirrorSignal", "t_us": str(SENT), "kind": 1}, reencodes=False)
    for title, every in (("60 a second", 16_667), ("the shortest way between two", 4_000), ("the longest", 50_000)):
        add(f"screen frames, {title}", message(0x43, struct.pack("<QI", SENT, every)),
            {"type": "ScreenFrames", "frame_us": str(SENT), "every_us": every})
    add("screen frames with bytes appended by a newer minor version",
        message(0x43, struct.pack("<QIB", SENT, 8_333, 7)),
        {"type": "ScreenFrames", "frame_us": str(SENT), "every_us": 8_333}, reencodes=False)
    add("pen frame drawn on view 5", message(0x10, pen([DOWN]) + b"\x05"), pen_fields([DOWN]) | {"view": 5})
    add("pen frame of 32 samples drawn on view 255", message(0x10, pen([DOWN] * 32) + b"\xff"),
        pen_fields([DOWN] * 32) | {"view": 255})
    add("pen frame that names view 0", message(0x10, pen([DOWN]) + b"\x00"), pen_fields([DOWN]), reencodes=False)
    add("pen frame with a view and bytes of a newer minor version", message(0x10, pen([DOWN]) + b"\x05\x01"),
        pen_fields([DOWN]) | {"view": 5}, reencodes=False)
    wanted_fields = {"type": "WantedView", "t_us": str(SENT), "left": 0.25, "top": 0.5, "size": 0.375}
    add("wanted view", message(0x15, wanted()), wanted_fields)
    add("wanted view far outside the area, which the agent moves inside", message(0x15, wanted(-1e30, 4.0, -2.0)),
        wanted_fields | {"left": as_f32(-1e30), "top": 4.0, "size": -2.0})
    add("wanted view with bytes appended by a newer minor version", message(0x15, wanted() + b"\x01"), wanted_fields,
        reencodes=False)
    add("shown view", message(0x16, shown()), shown_fields())
    tops = {"number": 255, "answers": 0xFFFFFFFF, "monitor": (0xFFFF, 0xFFFF), "area": (0, 0, 0xFFFF, 0xFFFF),
            "view": (0xFFFE, 0xFFFE, 0xFFFF, 0xFFFF), "fingers": 0xFF}
    add("shown view of one pixel at the top of every range", message(0x16, shown(**tops)), shown_fields(**tops))
    for fingers, title in enumerate(("no finger", "one finger only", "two fingers only")):
        add(f"shown view that {title} may move", message(0x16, shown(fingers=fingers)), shown_fields(fingers=fingers))
    add("shown view with bytes appended by a newer minor version", message(0x16, shown() + b"\x01"), shown_fields(),
        reencodes=False)
    for title, address in (("in a home network", HOME_ADDRESS), ("on loopback", bytes((127, 0, 0, 1))),
                           ("of zeros", bytes(4)), ("of the largest numbers", b"\xff" * 4)):
        add(f"own address {title}", message(0x17, address), {"type": "OwnAddress", "address": address.hex()})
    add("own address with bytes appended by a newer minor version", message(0x17, HOME_ADDRESS + b"\x01"),
        {"type": "OwnAddress", "address": HOME_ADDRESS.hex()}, reencodes=False)
    return out


def views() -> list[dict]:
    """What the agent makes of a wanted view, and where a point of the monitor lies on the iPad's surface then
    (spec-v0 section 5, "The view"). Exact fractions, rounded only at the end. `start` is where a session begins,
    `picture` is what an older picture shows, and `points` holds the corners and the middle of the view, then the
    picture's corners."""
    out: list[dict] = []

    def add(title: str, monitor: tuple, wants: tuple, surface: tuple, picture: tuple) -> None:
        # How many times wider than the monitor's shape the surface's is, and what of the monitor a size of 1 spans.
        shape = Fraction(surface[0], surface[1]) / Fraction(*monitor)
        spans = (max(shape, Fraction(1)), max(1 / shape, Fraction(1)))

        def part(size: Fraction, lows: tuple | None) -> tuple:
            """Left, top, right and bottom. Without `lows` in the middle."""
            size = min(max(size, Fraction(1, 10)), Fraction(1))
            sides = []
            for axis, (span, length) in enumerate(zip(spans, monitor)):
                side = min(span * size, Fraction(1))
                low = (1 - side) / 2 if lows is None else lows[axis]
                pixels = max(1, round(length * side))
                at = min(max(round(length * low), 0), length - pixels)
                sides.append((at, at + pixels))
            return sides[0][0], sides[1][0], sides[0][1], sides[1][1]

        left, top, wanted_size = (Fraction(as_f32(v)) for v in wants)
        start = part(min(shape, 1 / shape), None)
        l, t, r, b = part(wanted_size, (left, top))
        # As good as the start is the start: its left, top, width and height are off by a pixel at most.
        if max(abs(l - start[0]), abs(t - start[1]), abs((r - l) - (start[2] - start[0])),
               abs((b - t) - (start[3] - start[1]))) <= 1:
            l, t, r, b = start
        scale = min(Fraction(surface[0], r - l), Fraction(surface[1], b - t))

        def place(x: Fraction, y: Fraction) -> dict:
            at = [float(((p - Fraction(low + high, 2)) * scale / full) + Fraction(1, 2))
                  for p, low, high, full in ((x, l, r, surface[0]), (y, t, b, surface[1]))]
            return {"pixel": [float(x), float(y)], "at": at}

        def corners(edges: tuple) -> list[dict]:
            return [place(Fraction(x), Fraction(y)) for y in (edges[1], edges[3]) for x in (edges[0], edges[2])]

        out.append({"name": title, "monitor": list(monitor), "surface": list(surface), "start": list(start),
                    "wanted": [as_f32(v) for v in wants], "view": [l, t, r, b], "picture": list(picture),
                    "points": [*corners((l, t, r, b)), place(Fraction(l + r, 2), Fraction(t + b, 2)),
                               *corners(picture)]})

    hd, uhd = (1920, 1080), (3840, 2160)
    across, upright = (1112, 834), (834, 1112)
    add("the whole monitor, with strips", hd, (0.0, 0.0, 1.0), across, (0, 0, *hd))
    add("the start, asked for", hd, (0.125, 0.0, 0.75), across, (0, 0, *hd))
    add("a pixel beside the start", hd, (0.1255, 0.0, 0.7497), across, (0, 0, *hd))
    add("the start's size at the left edge", hd, (-1.0, 0.0, 0.75), across, (240, 0, 1680, 1080))
    add("the start's size at the right edge", hd, (1.0, 0.0, 0.75), across, (240, 0, 1680, 1080))
    add("between the start and the whole", hd, (0.06, 0.5, 0.875), across, (240, 0, 1680, 1080))
    add("smaller than the start, under a picture of the whole", hd, (0.25, 0.25, 0.5), across, (0, 0, *hd))
    add("the smallest view, past the bottom right corner", hd, (5.0, 5.0, 0.01), across, (900, 500, 1900, 1062))
    add("past the top left corner", hd, (-3.0, -0.001, 0.4), across, (240, 135, 1000, 562))
    add("larger than the monitor", hd, (0.7, -9.0, 40.0), upright, (300, 200, 600, 369))
    add("odd pixels, upright", (2560, 1440), (0.3137, 0.1129, 0.377), upright, (400, 300, 1101, 750))
    add("a wide surface over a 4K monitor", uhd, (0.2001, 0.6003, 0.3331), (1366, 512), (11, 23, 3001, 1705))
    add("a wide surface at the bottom", uhd, (0.0, 1.0, 0.6663), (1366, 512), (11, 23, 3001, 1705))
    add("a surface as narrow as a ruler", hd, (0.0, 0.0, 0.0), (10, 1000), (0, 0, *hd))
    add("the monitor's own shape", hd, (0.0, 0.0, 1.0), (960, 540), (0, 0, *hd))
    add("the largest numbers", uhd, (3e38, -3e38, 3e38), across, (1, 1, 3839, 2159))
    return out


def pictures() -> list[dict]:
    """What a mirroring packet from the agent holds (spec-v0 section 5, "Mirroring")."""
    out: list[dict] = []
    jpeg = b"\xff\xd8\xff\xd9"

    def add(title: str, data: bytes, fields: dict) -> None:
        out.append({"name": title, "hex": data.hex()} | fields)

    def good(title: str, view: int = 3, width: int = 1920, height: int = 1080,
             area: tuple = (0.25, 0.5, 0.75, 0.75), extra: bytes = b"") -> None:
        edges = {name: as_f32(value) for name, value in zip(("left", "top", "right", "bottom"), area)}
        fields = {"picture": {"view": view, "width": width, "height": height} | edges | {"jpeg": jpeg.hex()}}
        add(title, picture(view=view, width=width, height=height, area=area, extra=extra),
            fields | ({"reencodes": False} if extra else {}))

    def ignored(title: str, data: bytes) -> None:
        add(title, data, {"picture": None, "reencodes": False})

    def bad(title: str, data: bytes, error: str) -> None:
        add(title, data, {"error": error})

    add("keep-alive", b"\x02", {"picture": None})
    add("paused", b"\x03", {"picture": None, "paused": True})
    good("a picture of part of the monitor")
    good("the whole monitor, upright", view=255, width=1, height=MAX_SIDE, area=(0.0, 0.0, 1.0, 1.0))
    good("the bottom right third, whose edges f32 rounds", width=640, height=360, area=(2 / 3, 2 / 3, 1.0, 1.0))
    good("a longer header of a newer minor version", extra=b"\x01\x02\x03")
    good("the longest header", extra=bytes(255 - PICTURE_HEADER))
    ignored("content type 0 is ignored", picture(kind=0))
    ignored("an unknown content type is ignored", picture(kind=127))
    ignored("an unknown content type alone", b"\xff")
    bad("nothing", b"", "TooShort")
    bad("keep-alive with a byte after it", b"\x02\x00", "LengthMismatch")
    bad("paused with a byte after it", b"\x03\x00", "LengthMismatch")
    bad("header one byte short", picture(jpeg=b"")[:-1], "Truncated")
    bad("picture without image bytes", picture(jpeg=b""), "Truncated")
    bad("a longer header without image bytes", picture(extra=b"\x01", jpeg=b""), "Truncated")
    bad("a header length below the known header", picture(length=PICTURE_HEADER - 1), "LengthMismatch")
    bad("a header length of 0", picture(length=0), "LengthMismatch")
    bad("a header length past the packet", picture(length=len(picture()) + 1), "LengthMismatch")
    for title, change in (("no width", {"width": 0}), ("no height", {"height": 0}),
                          ("width above 1920", {"width": MAX_SIDE + 1}),
                          ("height above 1920", {"height": MAX_SIDE + 1}),
                          ("an area without width", {"area": (0.5, 0.0, 0.5, 1.0)}),
                          ("an area without height", {"area": (0.0, 0.5, 1.0, 0.5)}),
                          ("an area with its sides swapped", {"area": (0.75, 0.0, 0.25, 1.0)}),
                          ("an area upside down", {"area": (0.0, 0.75, 1.0, 0.25)}),
                          ("an area left of the monitor", {"area": (-0.25, 0.0, 0.5, 0.5)}),
                          ("an area above the monitor", {"area": (0.0, -0.25, 0.5, 0.5)}),
                          ("an area past the right edge", {"area": (0.75, 0.0, 1.25, 0.5)}),
                          ("an area past the bottom", {"area": (0.0, 0.75, 0.5, 1.25)}),
                          ("an infinite area", {"area": (0.0, 0.0, math.inf, 0.5)})):
        bad(title, picture(**change), "OutOfRange")
    for index, title in enumerate(("left", "top", "right", "bottom")):
        area = [0.0, 0.0, 0.5, 0.5]
        area[index] = None
        bad(f"a NaN area {title}", picture(area=tuple(area)), "NotANumber")
    return out


def jpeg_of(width: int, height: int, frame: int = 0xC0, end: bytes = b"\xff\xd9") -> bytes:
    """The markers of a JPEG of that size, without a picture behind them."""
    header = struct.pack(">BHH", 8, height, width) + bytes((1, 1, 0x11, 0))
    return b"\xff\xd8\xff" + bytes([frame]) + struct.pack(">H", len(header) + 2) + header + end


def canvas(number: int = 5, tile: int = 4, view: int = 3, width: int = 200, height: int = 100,
           jpeg: bytes | None = None, jpeg_length: int | None = None, padding: bytes = b"",
           newer: bytes = b"") -> bytes:
    """A whole picture with the longer header. As it stands: 4 by 2 tiles of 64 pixels, of which the last column is 8 wide
    and the last row 36 high."""
    jpeg = jpeg_of(width, height) if jpeg is None else jpeg
    extra = struct.pack("<HBI", number, tile, len(jpeg) if jpeg_length is None else jpeg_length) + newer
    return picture(view=view, width=width, height=height, area=(0.0, 0.0, 1.0, 1.0), jpeg=jpeg + padding, extra=extra)


def piece(column: int = 0, row: int = 0, columns: int = 1, rows: int = 1, data: bytes = b"\x01", kind: int = 1,
          length: int | None = None) -> tuple[bytes, bytes, dict]:
    """The entry of a piece, its data, and what a decoder makes of both."""
    entry = struct.pack("<BBBBBI", kind, column, row, columns, rows, len(data) if length is None else length)
    return entry, data, {"column": column, "row": row, "columns": columns, "rows": rows, "data": data.hex()}


def tiles(pieces: list[tuple], number: int = 5, view: int = 3, count: int | None = None, header: int | None = None,
          entry: int | None = None, newer: bytes = b"", newer_entry: bytes = b"", padding: bytes = b"") -> bytes:
    """A packet of type 4. `newer` and `newer_entry` are what a newer sender adds to the header and to each entry."""
    return (struct.pack("<BBBHBB", 4, 7 + len(newer) if header is None else header, view, number,
                        len(pieces) if count is None else count, 9 + len(newer_entry) if entry is None else entry)
            + newer + b"".join(e + newer_entry for e, _, _ in pieces) + b"".join(data for _, data, _ in pieces) + padding)


def tile_packets() -> list[dict]:
    """What only a client with `caps` bit 8 gets (spec-v0 section 5, "Tiles"), read without knowing the canvas."""
    out: list[dict] = []

    def add(title: str, data: bytes, fields: dict) -> None:
        out.append({"name": title, "hex": data.hex()} | fields)

    def whole(title: str, number: int = 5, tile: int = 4, view: int = 3, reencodes: bool = True,
              jpeg: bytes = jpeg_of(200, 100), padding: bytes = b"", **change: object) -> None:
        kept = jpeg if change.get("jpeg_length") != 0 else jpeg + padding
        fields = {"picture": {"view": view, "width": 200, "height": 100, "canvas": number, "tile": tile if number else 0,
                              "jpeg": kept.hex()}}
        add(title, canvas(number=number, tile=tile, view=view, jpeg=jpeg, padding=padding, **change),
            fields | ({} if reencodes else {"reencodes": False}))

    def good(title: str, pieces: list[tuple], view: int = 3, number: int = 5, reencodes: bool = True,
             **change: object) -> None:
        fields = {"tiles": {"view": view, "canvas": number, "pieces": [fields for _, _, fields in pieces]}}
        add(title, tiles(pieces, view=view, number=number, **change),
            fields | ({} if reencodes else {"reencodes": False}))

    def bad(title: str, data: bytes, error: str) -> None:
        add(title, data, {"error": error})

    whole("a whole picture that begins a canvas")
    whole("the largest canvas number and the largest tiles", number=0xFFFF, tile=8)
    whole("the smallest tiles", tile=2)
    whole("a whole picture with padding", padding=bytes(9))
    whole("a whole picture whose JPEG goes to the end", jpeg_length=0, padding=b"\x07", reencodes=False)
    whole("a whole picture that no tiles follow", number=0, tile=0)
    whole("a tile size without a canvas means nothing", number=0, tile=200, reencodes=False)
    whole("a backdrop with padding", number=0, tile=0, view=0, padding=bytes(3))
    whole("a whole picture with a newer, longer header", newer=b"\x01\x02", padding=bytes(2), reencodes=False)
    add("a header one byte short of the canvas's fields is today's",
        picture(width=200, height=100, area=(0.0, 0.0, 1.0, 1.0), jpeg=b"\x01", extra=bytes([5, 0, 4, 1, 0, 0])),
        {"picture": {"view": 3, "width": 200, "height": 100, "canvas": 0, "tile": 0, "jpeg": "01"}, "reencodes": False})
    for length, error in ((PICTURE_HEADER + 1, "LengthMismatch"), (29, "LengthMismatch"), (30, "Truncated")):
        bad(f"a header length of 30 in a packet of {length} bytes", canvas()[:length], error)
    bad("a canvas for a backdrop", canvas(view=0), "OutOfRange")
    bad("tiles of 16 pixels", canvas(tile=1), "OutOfRange")
    bad("tiles of 144 pixels", canvas(tile=9), "OutOfRange")
    bad("a JPEG length past the packet", canvas(jpeg_length=len(jpeg_of(200, 100)) + 1), "Truncated")
    bad("the largest JPEG length", canvas(jpeg_length=2**32 - 1), "Truncated")
    bad("a canvas without image bytes", canvas(jpeg=b""), "Truncated")
    bad("a canvas of no width", canvas(width=0), "OutOfRange")

    good("one tile", [piece(1, 1, data=b"\x01\x02\x03")])
    good("two pieces in the order of their entries",
         [piece(2, 0, 2, 1, b"\xaa\xbb"), piece(0, 1, 1, 1, b"\xcc")], view=255, number=0xFFFF)
    good("as many pieces as allowed", [piece(i, 0, data=bytes([i])) for i in range(32)])
    good("the last tile of the largest grid", [piece(59, 59)])
    good("a piece as large as the largest grid", [piece(0, 0, 60, 60)])
    good("padding of one byte", [piece()], padding=b"\x00")
    good("padding that isn't zeros is ignored", [piece()], padding=b"\x05\x06", reencodes=False)
    good("a newer, longer header", [piece(3, 1)], newer=b"\x01\x02\x03", reencodes=False)
    good("the longest header", [piece(3, 1)], newer=bytes(248), reencodes=False)
    good("newer, longer entries", [piece(1, 0), piece(2, 0, data=b"\x02\x03")], newer_entry=b"\x09\x08",
         reencodes=False)
    good("the longest entries", [piece(1, 0), piece(2, 0)], newer_entry=bytes(246), reencodes=False)
    good("no pieces", [], view=0, number=0)
    good("no pieces, with padding", [], view=0, number=0, padding=bytes(40))
    good("no pieces, for a canvas", [], padding=bytes(2))

    one = tiles([piece()])
    bad("tiles, one byte short of a header", tiles([])[:6], "Truncated")
    bad("tiles, the type alone", b"\x04", "Truncated")
    bad("tiles, a header length below the known header", tiles([piece()], header=6), "LengthMismatch")
    bad("tiles, a header length of 0", tiles([piece()], header=0), "LengthMismatch")
    bad("tiles, a header length past the packet", tiles([piece()], header=len(one) + 1), "LengthMismatch")
    bad("tiles, entries below the known length", tiles([piece()], entry=8), "LengthMismatch")
    bad("no pieces, but entries of no length", tiles([], entry=0), "LengthMismatch")
    bad("33 pieces", tiles([piece(i, 0) for i in range(33)]), "OutOfRange")
    bad("255 pieces named, one there", tiles([piece()], count=255), "OutOfRange")
    bad("the entries end one byte early", tiles([piece(data=b"")])[:-1], "Truncated")
    bad("more pieces named than entries fit", tiles([piece()], count=2), "Truncated")
    bad("tiles for view 0", tiles([piece()], view=0), "OutOfRange")
    bad("tiles for canvas 0", tiles([piece()], number=0), "OutOfRange")
    for title, change in (("of kind 0", {"kind": 0}), ("of an unknown kind", {"kind": 2}),
                          ("without columns", {"columns": 0}), ("without rows", {"rows": 0}),
                          ("without data", {"data": b""}),
                          ("one column past the largest grid", {"column": 1, "columns": 60}),
                          ("one row past the largest grid", {"row": 60}),
                          ("whose columns pass a byte", {"column": 255, "columns": 255}),
                          ("whose rows pass a byte", {"row": 255, "rows": 255}),
                          ("whose columns come to 0 in a byte", {"column": 255, "columns": 1}),
                          ("whose rows come to 0 in a byte", {"row": 255, "rows": 1})):
        bad(f"a piece {title}", tiles([piece(**change)]), "OutOfRange")
        bad(f"a second piece {title}", tiles([piece(), piece(**change)], padding=bytes(4)), "OutOfRange")
    bad("a piece one byte longer than the packet", tiles([piece(length=2)]), "Truncated")
    bad("the second piece one byte longer than the packet", tiles([piece(), piece(1, 0, length=2)]), "Truncated")
    bad("the largest length", tiles([piece(length=2**32 - 1)]), "Truncated")
    bad("lengths that come to 1 in 32 bits",
        tiles([piece(length=2**32 - 1), piece(1, 0, length=2)], padding=bytes(9)), "Truncated")
    return out


def tile_sequences() -> list[dict]:
    """Packets one after another, and which of them a reader takes that keeps the canvas (spec-v0 section 5, "Tiles").

    `pieces` is where they lie on the canvas: left, top, width and height in pixels. `of_jpeg` marks a refusal that takes
    a look at the JPEG itself."""
    out: list[dict] = []
    paused, keep_alive = b"\x03", b"\x02"
    backdrop = picture(view=0, width=96, height=54, area=(0.0, 0.0, 1.0, 1.0), jpeg=jpeg_of(96, 54))
    begin = canvas()

    def part(column: int, row: int, columns: int, rows: int, width: int, height: int, **kind: object) -> tuple:
        return piece(column, row, columns, rows, jpeg_of(width, height, **kind))

    corner = tiles([part(0, 0, 1, 1, 64, 64)])
    in_corner = [[0, 0, 64, 64]]

    def add(title: str, *steps: tuple, **more: bool) -> None:
        """Each step is a packet and what comes of it: None when it is refused, else the places of its pieces."""
        packets = [{"hex": data.hex(), "taken": places is not None} | ({"pieces": places} if places else {})
                   for data, places in steps]
        out.append({"name": title, "packets": packets} | more)

    add("tiles on their canvas", (begin, []), (corner, in_corner), (corner, in_corner))
    add("the cut-off last column and row", (begin, []),
        (tiles([part(3, 0, 1, 1, 8, 64), part(0, 1, 2, 1, 128, 36), part(3, 1, 1, 1, 8, 36)]),
         [[192, 0, 8, 64], [0, 64, 128, 36], [192, 64, 8, 36]]))
    add("the whole canvas in one piece", (begin, []), (tiles([part(0, 0, 4, 2, 200, 100)]), [[0, 0, 200, 100]]))
    add("tiles of another size", (canvas(tile=8), []),
        (tiles([part(1, 0, 1, 1, 72, 100)]), [[128, 0, 72, 100]]))
    add("a keep-alive and a backdrop leave the canvas", (begin, []), (keep_alive, []), (backdrop, []),
        (corner, in_corner))
    add("no pieces before a canvas, on one and after a pause", (tiles([], view=0, number=0, padding=bytes(5)), []),
        (begin, []), (tiles([], view=0, number=0), []), (paused, []), (tiles([]), []))
    add("tiles before any picture", (corner, None))
    add("tiles after a backdrop alone", (backdrop, []), (corner, None))
    add("tiles after a picture with today's header",
        (picture(width=200, height=100, area=(0.0, 0.0, 1.0, 1.0), jpeg=jpeg_of(200, 100)), []), (corner, None))
    add("tiles after a picture that none should follow", (begin, []), (canvas(number=0, tile=0), []), (corner, None))
    add("tiles after a pause", (begin, []), (paused, []), (corner, None))
    add("tiles for the canvas before", (begin, []), (canvas(number=6), []), (corner, None))
    add("tiles for the next canvas", (begin, []), (tiles([part(0, 0, 1, 1, 64, 64)], number=6), None))
    add("tiles for another view", (begin, []), (tiles([part(0, 0, 1, 1, 64, 64)], view=4), None))
    add("a new canvas after a pause", (begin, []), (paused, []), (canvas(number=6), []),
        (tiles([part(1, 0, 1, 1, 64, 64)], number=6), [[64, 0, 64, 64]]))
    add("a piece one column outside", (begin, []), (tiles([part(4, 0, 1, 1, 64, 64)]), None))
    add("a piece that reaches one row outside", (begin, []), (tiles([part(0, 1, 1, 2, 64, 36)]), None))
    add("the same tile twice", (begin, []), (tiles([part(1, 0, 1, 1, 64, 64)] * 2), None))
    add("pieces that overlap in one tile", (begin, []),
        (tiles([part(0, 0, 2, 2, 128, 100), part(1, 1, 2, 1, 128, 36)]), None))
    for title, width, height, kind in (("one pixel too wide", 65, 64, {}), ("one pixel too high", 64, 65, {}),
                                       ("of a size with nothing to do with it", 60_000, 60_000, {}),
                                       ("that is progressive", 64, 64, {"frame": 0xC2}),
                                       ("without its end marker", 64, 64, {"end": b""}),
                                       ("with a byte after its end marker", 64, 64, {"end": b"\xff\xd9\x00"})):
        add(f"a piece with a JPEG {title}", (begin, []),
            (tiles([part(1, 0, 1, 1, 64, 64), part(0, 0, 1, 1, width, height, **kind)]), None), of_jpeg=True)
    add("a last column with a JPEG that isn't cut off", (begin, []), (tiles([part(3, 0, 1, 1, 64, 64)]), None),
        of_jpeg=True)
    add("a whole picture without its end marker", (canvas(jpeg=jpeg_of(200, 100, end=b"")), None), of_jpeg=True)
    return out


def invalid() -> list[dict]:
    out: list[dict] = []

    def add(title: str, data: bytes, error: str) -> None:
        out.append({"name": title, "hex": data.hex(), "error": error})

    def bad_sample(title: str, error: str, **change: float | None) -> None:
        add(f"pen sample with {title}", message(0x10, pen([DOWN | change])), error)

    ping = struct.pack("<Q", 1)
    add("nothing", b"", "TooShort")
    add("seven bytes", message(0x20, ping)[:7], "TooShort")
    add("a later major version", message(0x20, ping, version=1), "BadVersion")
    add("a length above the bytes received", message(0x20, ping, length=17), "LengthMismatch")
    add("a length below the bytes received", message(0x20, ping, length=15), "LengthMismatch")
    add("a length below the header", message(0x20, ping, length=0), "LengthMismatch")
    add("type 0", message(0x00, b""), "UnknownType")
    add("an unknown type with a body", message(0x7F, b"\x01\x02"), "UnknownType")
    for kind, body, title in ((0x01, hello(), "hello"), (0x02, bytes(7), "hello ack"), (0x03, bytes(48), "pairing key"),
                              (0x04, bytes(16), "pairing key ack"), (0x05, name(b"iPad"), "device name"),
                              (0x10, pen([DOWN, HOVER]), "pen frame"), (0x11, bytes(16), "estimate update"),
                              (0x12, bytes(10), "button event"), (0x20, bytes(8), "ping"), (0x21, bytes(24), "pong"),
                              (0x30, bytes(1), "bye"), (0x40, offer(), "mirror offer"),
                              (0x41, bytes(8), "picture shown"), (0x13, diagnostics(), "diagnostics")):
        add(f"{title} one byte short", message(kind, body[:-1]), "Truncated")
    for field in ("waited_frames", "untimed_waits", "below_zero", "late_timers"):
        add(f"diagnostics with {field} above its range",
            message(0x13, diagnostics(**{field: MAX_COUNT + 1})), "OutOfRange")
    add("diagnostics with max_queued_bytes above its range",
        message(0x13, diagnostics(max_queued_bytes=MAX_QUEUED + 1)), "OutOfRange")
    add("diagnostics with max_late_us above its range",
        message(0x13, diagnostics(max_late_us=MAX_TIME_US + 1)), "OutOfRange")
    for name_ in STAGES:
        add(f"diagnostics with a {name_} maximum above its range",
            message(0x13, diagnostics(**{name_: stage(MAX_TIME_US + 1)})), "OutOfRange")
        add(f"diagnostics with a {name_} count above its range",
            message(0x13, diagnostics(**{name_: stage(0, {BUCKETS - 1: MAX_COUNT + 1})})), "OutOfRange")
    add("mirror offer with the same key for both directions",
        message(0x40, offer(client_key=TEST_AGENT_KEY)), "OutOfRange")
    add("hello with its versions swapped", message(0x01, hello(low=1, high=0)), "OutOfRange")
    add("hello from client kind 0", message(0x01, hello(kind=0)), "OutOfRange")
    add("hello from client kind 3", message(0x01, hello(kind=3)), "OutOfRange")
    add("hello with no width", message(0x01, hello(width=0.0)), "OutOfRange")
    add("hello with a negative height", message(0x01, hello(height=-1.0)), "OutOfRange")
    add("hello with an infinite width", message(0x01, hello(width=math.inf)), "OutOfRange")
    add("hello with a NaN height", message(0x01, hello()[:-4] + NAN), "NotANumber")
    add("device name of length 0", message(0x05, name(b"")), "OutOfRange")
    add("device name of 65 bytes", message(0x05, name(b"n" * 65)), "OutOfRange")
    add("device name longer than its message", message(0x05, name(b"iPad", length=5)), "Truncated")
    add("device name that isn't UTF-8", message(0x05, name(b"\xc3\x28")), "InvalidText")
    add("pen frame without samples", message(0x10, pen([])), "OutOfRange")
    add("pen frame with only a predicted sample", message(0x10, pen([], [PREDICTED])), "OutOfRange")
    add("pen frame with 33 samples", message(0x10, pen([DOWN] * 32, [PREDICTED])), "OutOfRange")
    add("pen frame claiming 255 and 255 samples", message(0x10, struct.pack("<HQBB", 1, SENT, 255, 255)), "OutOfRange")
    add("pen frame claiming more samples than it holds", message(0x10, struct.pack("<HQBB", 1, SENT, 2, 0)
                                                                 + sample(DOWN)), "Truncated")
    add("pen sample from before time 0", message(0x10, pen([DOWN], sent=3999)), "OutOfRange")
    add("pen sample after the last possible time", message(0x10, pen([DOWN | {"dt_us": 1}], sent=2**64 - 1)),
        "OutOfRange")
    for field in ("x", "y", "pressure"):
        bad_sample(f"a NaN {field}", "NotANumber", **{field: None})
    for field, above in (("x", 1.5), ("y", 1.5), ("pressure", 1.5), ("altitude", 1.75), ("azimuth", 6.5),
                         ("hover_z", 1.5)):
        bad_sample(f"{field} above its range", "OutOfRange", **{field: above})
        bad_sample(f"{field} below its range", "OutOfRange", **{field: -0.5})
        bad_sample(f"an infinite {field}", "OutOfRange", **{field: math.inf})
    bad_sample("phase 6", "OutOfRange", phase=6)
    add("a bad second sample", message(0x10, pen([DOWN, DOWN | {"x": 2.0}])), "OutOfRange")
    add("a bad predicted sample", message(0x10, pen([DOWN], [PREDICTED | {"y": None}])), "NotANumber")
    add("estimate update without an index", message(0x11, struct.pack("<I", 0) + f32(0.5) + NAN + NAN), "OutOfRange")
    for index, field in enumerate(("pressure", "altitude", "azimuth")):
        values = [None, None, None]
        values[index] = 7.0
        add(f"estimate update with {field} above its range",
            message(0x11, struct.pack("<I", 7) + b"".join(f32(v) for v in values)), "OutOfRange")
        for title, value in (("a negative", -0.5), ("an infinite", math.inf)):
            values[index] = value
            add(f"estimate update with {title} {field}",
                message(0x11, struct.pack("<I", 7) + b"".join(f32(v) for v in values)), "OutOfRange")
    bad_sample("altitude one step above its top", "OutOfRange", altitude=OVER_HALF_PI)
    bad_sample("azimuth one step above its top", "OutOfRange", azimuth=OVER_TWO_PI)
    bad_sample("x above its range before a NaN y", "OutOfRange", x=2.0, y=None)
    bad_sample("a NaN x before y above its range", "NotANumber", x=None, y=2.0)
    add("a later major version with a wrong length", message(0x20, ping, version=1, length=9), "BadVersion")
    add("an unknown type with a wrong length", message(0x7F, b"", length=9), "LengthMismatch")
    add("hello from client kind 0, cut short", message(0x01, hello(kind=0)[:-1]), "Truncated")
    add("device name with an overlong zero", message(0x05, name(b"\xc0\x80")), "InvalidText")
    add("device name with half a surrogate pair", message(0x05, name(b"\xed\xa0\x80")), "InvalidText")
    for kind, phase in ((0, 2), (5, 2), (255, 2), (2, 0), (2, 3), (1, 1), (3, 0), (3, 1), (3, 3), (4, 0), (4, 1),
                        (4, 3)):
        add(f"button event of kind {kind} and phase {phase}", message(0x12, struct.pack("<QBB", SENT, kind, phase)),
            "OutOfRange")
    for tool, phase in ((0, 2), (3, 2), (255, 2), (1, 0), (1, 1), (2, 1), (1, 3)):
        add(f"tool event of tool {tool} and phase {phase}", message(0x14, struct.pack("<QBB", SENT, tool, phase)),
            "OutOfRange")
    add("tool event one byte short", message(0x14, bytes(9)), "Truncated")
    for kind in (0, 3, 255):
        add(f"mirror signal of kind {kind}", message(0x42, struct.pack("<QB", SENT, kind)), "OutOfRange")
    add("mirror signal one byte short", message(0x42, bytes(8)), "Truncated")
    for every in (0, 3_999, 50_001, 2**32 - 1):
        add(f"screen frames every {every} us", message(0x43, struct.pack("<QI", SENT, every)), "OutOfRange")
    add("screen frames one byte short", message(0x43, struct.pack("<QI", SENT, 16_667)[:-1]), "Truncated")
    add("wanted view one byte short", message(0x15, wanted()[:-1]), "Truncated")
    for field in ("left", "top", "size"):
        add(f"wanted view with a NaN {field}", message(0x15, wanted(**{field: None})), "NotANumber")
        add(f"wanted view with an infinite {field}", message(0x15, wanted(**{field: math.inf})), "OutOfRange")
        add(f"wanted view with a {field} of minus infinity", message(0x15, wanted(**{field: -math.inf})), "OutOfRange")
    add("shown view one byte short", message(0x16, shown()[:-1]), "Truncated")
    for title, change in (("number 0", {"number": 0}), ("no monitor width", {"monitor": (0, 1080)}),
                          ("no monitor height", {"monitor": (1920, 0)}),
                          ("an area past the monitor's right edge", {"area": (240, 135, 1921, 945)}),
                          ("an area past the monitor's bottom", {"area": (240, 135, 1680, 1081)}),
                          ("an area without width", {"area": (600, 135, 600, 945), "view": (600, 540, 600, 844)}),
                          ("an area upside down", {"area": (240, 945, 1680, 135)}),
                          ("a view left of its area", {"view": (239, 540, 1140, 844)}),
                          ("a view above its area", {"view": (600, 134, 1140, 844)}),
                          ("a view past its area's right edge", {"view": (600, 540, 1681, 844)}),
                          ("a view past its area's bottom", {"view": (600, 540, 1140, 946)}),
                          ("a view without width", {"view": (600, 540, 600, 844)}),
                          ("a view without height", {"view": (600, 540, 1140, 540)})):
        add(f"shown view with {title}", message(0x16, shown(**change)), "OutOfRange")
    add("own address one byte short", message(0x17, HOME_ADDRESS[:-1]), "Truncated")
    add("own address without a body", message(0x17, b""), "Truncated")
    return out


def base64url(data: bytes) -> str:
    return base64.urlsafe_b64encode(data).decode("ascii").rstrip("=")


def pairing_codes() -> list[dict]:
    """The texts of QR codes (spec-v0 section 5, "Pairing", step 1). Made-up secrets: no PC ever showed one."""
    out: list[dict] = []

    def add(title: str, text: str, address: str | None = None, port: int = 47810) -> None:
        code = None if address is None else {"address": address, "port": port, "key_id": KEY_ID.hex(), "key": KEY.hex()}
        out.append({"name": title, "text": text, "code": code})

    def content(version: int = 1, address: tuple = (192, 168, 1, 20), port: int = 47810) -> bytes:
        return bytes([version]) + KEY_ID + KEY + bytes(address) + struct.pack("<H", port)

    def release(data: bytes) -> str:
        return "UMBRAPEN " + base64url(data)

    good, secret = release(content()), base64url(content()[:49])
    web = f"http://192.168.1.20:47810/#{secret}"
    add("release", good, "192.168.1.20")
    add("release, another address and port", release(content(address=(10, 0, 0, 1), port=1)), "10.0.0.1", 1)
    add("release, the highest address and port", release(content(address=(223, 255, 255, 255), port=65535)),
        "223.255.255.255", 65535)
    add("web address", web, "192.168.1.20")
    add("web address, another address and port", f"http://10.0.0.1:1/#{secret}", "10.0.0.1", 1)

    add("nothing", "")
    add("only the word", "UMBRAPEN ")
    add("release, version 0", release(content(version=0)))
    add("release, version 2", release(content(version=2)))
    add("release, one byte short", release(content()[:-1]))
    add("release, one byte long", release(content() + b"\x00"))
    add("release, one character short", good[:-1])
    add("release, one character long", good + "A")
    add("release, padded", good + "==")
    add("release, unused bits set in the last character", good[:-1] + chr(ord(good[-1]) + 1))
    add("release, the plain base64 alphabet", good[:20] + "+" + good[21:])
    add("release, a character outside ASCII", good[:20] + "\u00e9" + good[21:])
    add("release, in small letters", "umbrapen " + good[9:])
    add("release, without the space", "UMBRAPEN" + good[9:])
    add("release, a space before", " " + good)
    add("release, a line break after", good + "\n")
    add("release, port 0", release(content(port=0)))
    for title, address in (("0.0.0.0", (0, 0, 0, 0)), ("a multicast address", (224, 0, 0, 1)),
                           ("the broadcast address", (255, 255, 255, 255))):
        add(f"release, {title}", release(content(address=address)))
        add(f"web address, {title}", f"http://{'.'.join(map(str, address))}:47810/#{secret}")
    add("the content alone", good[9:])
    add("the web address's secret after the word", "UMBRAPEN " + secret)

    def bad_web(title: str, old: str, new: str) -> None:
        add(f"web address, {title}", web.replace(old, new, 1))

    bad_web("https", "http:", "https:")
    bad_web("scheme in capitals", "http:", "HTTP:")
    bad_web("no scheme", "http://", "")
    bad_web("another scheme", "http:", "umbrapen:")
    bad_web("a host name", "192.168.1.20", "example.com")
    bad_web("a user before the host", "192.168.1.20", "192.168.1.20@10.0.0.1")
    bad_web("three numbers", "192.168.1.20", "192.168.20")
    bad_web("five numbers", "192.168.1.20", "192.168.1.20.1")
    bad_web("an empty number", "192.168.1.20", "192.168..20")
    bad_web("a number above 255", "192.168.1.20", "192.168.1.256")
    bad_web("a leading zero", "192.168.1.20", "192.168.01.20")
    bad_web("a number in hex", "192.168.1.20", "0xc0.168.1.20")
    bad_web("an IPv6 address", "192.168.1.20", "[fe80::1]")
    bad_web("no port", ":47810", "")
    bad_web("an empty port", ":47810", ":")
    bad_web("port 0", ":47810", ":0")
    bad_web("port 65536", ":47810", ":65536")
    bad_web("a port longer than any number type", ":47810", ":" + "9" * 40)
    bad_web("a port with a sign", ":47810", ":+4781")
    bad_web("a path", "/#", "/pen#")
    bad_web("a query", "/#", "/?a=1#")
    bad_web("no slash", "/#", "#")
    bad_web("no fragment", "#" + secret, "")
    bad_web("an empty fragment", secret, "")
    bad_web("a second fragment", "/#", "/##")
    add("web address, version 2", f"http://192.168.1.20:47810/#{base64url(content(version=2)[:49])}")
    add("web address, padded", web + "==")
    add("web address, unused bits set in the last character", web[:-1] + chr(ord(web[-1]) + 1))
    add("web address, the release's content", f"http://192.168.1.20:47810/#{good[9:]}")
    return out


def main(check: bool) -> int:
    folder = pathlib.Path(__file__).resolve().parent
    stale = 0
    for file, vectors in (("valid.json", valid()), ("invalid.json", invalid()), ("pictures.json", pictures()),
                          ("tiles.json", {"packets": tile_packets(), "sequences": tile_sequences()}),
                          ("views.json", views()), ("pairing-codes.json", pairing_codes())):
        parts = list(vectors.values()) if isinstance(vectors, dict) else [vectors]
        names = [v["name"] for part in parts for v in part]
        if len(names) != len(set(names)):
            sys.exit(f"{file}: two vectors share a name")
        text = json.dumps(vectors, indent=1, ensure_ascii=False) + "\n"
        path = folder / file
        if not check:
            path.write_text(text, encoding="utf-8", newline="\n")
            print(f"{file}: {len(names)} vectors")
        elif not path.is_file() or path.read_text(encoding="utf-8") != text:
            print(f"{file} differs from what make_vectors.py writes. Change the script, then run it")
            stale += 1
    return 1 if stale else 0


if __name__ == "__main__":
    sys.exit(main(check="--check" in sys.argv[1:]))
