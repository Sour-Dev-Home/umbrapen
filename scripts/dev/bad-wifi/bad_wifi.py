"""How long pen frames take over TCP and over UDP when the link between two containers is made worse on purpose.

Started by run.sh, never on its own: it changes the network settings of the machine that it runs on.
  bad_wifi.py pc GROUP SEED          the receiving end; prints one JSON line per link and way of sending
  bad_wifi.py ipad GROUP SEED HOST   the sending end
  bad_wifi.py versions               what it ran on
  bad_wifi.py table FILE           the table, from the JSON lines of all runs

Both ends run on one kernel, so CLOCK_MONOTONIC is the same clock on both.
"""

from __future__ import annotations

import collections
import gc
import json
import multiprocessing
import platform
import random
import re
import select
import socket
import struct
import subprocess
import sys
import time

SECONDS = 45
PENS = 4  # Pens that draw at the same time on each link: more data in the same minute
WAYS = {"tcp": "TCP", "udp": "UDP, once", "udp3": "UDP, last 2 again"}

# One PenFrame with 4 samples and a view: 8 + 12 + 4 * 34 + 1 bytes, sealed + 29 (spec-v0.md, sections 3 and 5).
SEALED = 186
WEBSOCKET = 8  # The header of a masked WebSocket message of this length
FRAME = struct.Struct("<HIHBQ")  # length, seq, stroke, kind, time sent (ns); the rest of the frame is padding
MOVE, END, COPY = 0, 1, 2  # COPY: the end of a stroke is sent three times
FRAME_S = 1 / 60
TOO_OLD_MS, WATCHDOG_MS = 250, 100  # spec-v0.md, sections 4 and 5

GOOD = "delay 2ms 1ms"
# With a rate, netem never lets a packet overtake another, however the delay varies.
LINKS = {
    "wires": {
        "nothing changed": None,
        "good": GOOD,
        "busy: delay varies": "delay 8ms 6ms distribution pareto",
        "stops 30-50 ms each second": "stops",
        "0.5 % lost": GOOD + " loss random 0.5%",
        "1 % lost": GOOD + " loss random 1%",
        "3 % lost": GOOD + " loss random 3%",
        # By time, not with netem's own "gemodel": that counts packets, so a TCP that waits would never leave a burst.
        "all lost 20-80 ms every 3 s": "holes",
    },
    "pictures": {
        "pictures": GOOD,
        "pictures, 1 % lost": GOOD + " loss random 1%",
    },
}
TIMED = ("stops", "holes")
# One queue for all pens; on the other links each pen has its own
SHARED = {link for links in LINKS.values() for link, how in links.items() if how in TIMED} | set(LINKS["pictures"])
PICTURE, PICTURE_RATE, PICTURE_LINK = 336_000, 60, "200mbit"  # ADR 0016
CONTROL, PICTURES, FLOWS = 19000, 19100, 20000  # Ports


def flows(group):
    """Every pen on every link in every way: (link, way, pen, class of the queue)."""
    out, shared = [], {}
    for link in LINKS[group]:
        for way in WAYS:
            for pen in range(PENS):
                minor = shared.setdefault(link, 0x800 + len(shared)) if link in SHARED else 0x10 + len(out)
                out.append((link, way, pen, minor))
    return out


def plan(seed, pen):
    """What one pen sends: (time, seq, stroke, kind). The same for every link and way."""
    rng, out, t, seq, stroke = random.Random(f"{seed}/{pen}"), [], 0.1, 0, 0
    while t < SECONDS - 3:
        stroke += 1
        count = int(rng.uniform(1, 2) / FRAME_S)
        for i in range(count):
            seq += 1
            out.append((t + i * FRAME_S, seq, stroke, END if i == count - 1 else MOVE))
        t += (count - 1) * FRAME_S
        for copy in (1, 2):
            seq += 1
            out.append((t + copy * 0.008, seq, stroke, COPY))
        t += rng.uniform(0.3, 0.8)
    return out


def bad_times(how, seed):
    """When the link is away: (from, to)."""
    rng = random.Random(f"{how}/{seed}")
    if how == "stops":
        return [(s, s + rng.uniform(0.030, 0.050)) for s in (i + rng.uniform(0, 0.5) for i in range(SECONDS))]
    return [(s, s + rng.uniform(0.020, 0.080)) for s in (i + rng.uniform(0, 2) for i in range(0, SECONDS, 3))]


# --- the link

def tc(*args):
    subprocess.run(["tc", *args], check=True, capture_output=True, text=True)


def shape(group, seed, end):
    """Gives each pen its own queue in this direction, with the link's delay and loss."""
    subprocess.run(["ip", "link", "set", "eth0", "gso_max_segs", "1"], check=True)
    tc(*"qdisc add dev eth0 root handle 1: htb default 1".split())
    tc(*"class add dev eth0 parent 1: classid 1:1 htb rate 10gbit quantum 60000".split())
    done = set()
    for link, _, pen, minor in flows(group):
        if minor in done:
            continue
        done.add(minor)
        tc(*f"class add dev eth0 parent 1: classid 1:{minor:x} htb rate 10gbit quantum 60000".split())
        netem = LINKS[group][link]
        if netem is None:
            continue
        if netem in TIMED:
            netem = "delay 2ms"
        rate = PICTURE_LINK if group == "pictures" and end == "pc" else "1gbit"
        luck = random.Random(f"{seed}/{link}/{pen}/{end}").getrandbits(32)
        tc(*f"qdisc add dev eth0 parent 1:{minor:x} netem limit 10000 {netem} rate {rate} seed {luck}".split())


def spoil(how, t0, seed, minor):
    """During each bad time: "stops" holds back what is sent, by giving it the time that is left as its delay;
    "holes" loses it."""
    tool = subprocess.Popen(["tc", "-batch", "-"], stdin=subprocess.PIPE, text=True)

    def change(ms, loss=""):
        tool.stdin.write(
            f"qdisc change dev eth0 parent 1:{minor:x} netem limit 10000 delay {ms:.2f}ms {loss} rate 1gbit\n")
        tool.stdin.flush()

    for start, end in bad_times(how, seed):
        sleep_until(t0 + start)
        if how == "holes":
            change(2, "loss 100%")
            sleep_until(t0 + end)
        while (left := t0 + end - time.monotonic()) > 0:
            change(2 + left * 1000)
            time.sleep(min(0.002, left))
        change(2)


def sleep_until(t):
    while (left := t - time.monotonic()) > 0:
        time.sleep(left)


def in_class(sock, minor):
    sock.setsockopt(socket.SOL_SOCKET, socket.SO_PRIORITY, 0x10000 | minor)
    return sock


# --- pictures of the PC's screen, over TCP, the other way

def send_pictures(sock, t0):
    """A picture 60 times a second, but never more than 2 without an answer, as ADR 0016 has it."""
    picture, unanswered, tick = bytes(PICTURE), 0, t0
    while time.monotonic() < t0 + SECONDS:
        while unanswered and select.select([sock], [], [], 0)[0]:
            unanswered -= len(sock.recv(64))
        if unanswered < 2:
            sock.sendall(picture)
            unanswered += 1
        tick = max(tick + 1 / PICTURE_RATE, time.monotonic())
        sleep_until(tick)


def take_pictures(sock, t0, link):
    buffer, got, count = bytearray(1 << 20), 0, 0
    sock.settimeout(1)
    while time.monotonic() < t0 + SECONDS - 1:
        got += sock.recv_into(buffer, PICTURE - got)
        if got == PICTURE:
            sock.send(b"!")
            got, count = 0, count + 1
    print(f"{link}: {count / (SECONDS - 1):.0f} pictures a second", file=sys.stderr)


def start(function, *args):
    multiprocessing.Process(target=function, args=args, daemon=True).start()


# --- the two ends

def picture_links(group):
    return [(link, minor) for link, way, pen, minor in flows(group) if (way, pen) == ("tcp", 0)] \
        if group == "pictures" else []


def start_spoiling(group, t0, seed):
    for how, minor in {(LINKS[group][link], minor) for link, _, _, minor in flows(group)}:
        if how in TIMED:
            start(spoil, how, t0, seed, minor)


def listen(port):
    return socket.create_server(("", port), backlog=200)


def pc(group, seed):
    all_flows = flows(group)
    listeners, socks = {}, []
    for i, (_, way, _, minor) in enumerate(all_flows):
        if way == "tcp":
            listeners[i] = listen(FLOWS + i)
            socks.append(None)
        else:
            socks.append(socket.socket(socket.AF_INET, socket.SOCK_DGRAM))
            socks[i].bind(("", FLOWS + i))
            socks[i].setsockopt(socket.SOL_SOCKET, socket.SO_RCVBUF, 1 << 20)
    pictures = [(listen(PICTURES + k), minor) for k, (_, minor) in enumerate(picture_links(group))]
    control = listen(CONTROL).accept()[0]
    for i, listener in listeners.items():
        socks[i] = in_class(listener.accept()[0], all_flows[i][3])
    pictures = [in_class(listener.accept()[0], minor) for listener, minor in pictures]
    shape(group, seed, "pc")
    control.sendall(b"!")
    t0 = struct.unpack("<d", control.recv(8))[0]
    for sock in pictures:
        start(send_pictures, sock, t0)
    start_spoiling(group, t0, seed)

    poll, arrived = select.epoll(), [[] for _ in socks]
    number = {}
    for i, sock in enumerate(socks):
        sock.setblocking(False)
        number[sock.fileno()] = i
        poll.register(sock, select.EPOLLIN)
    gc.disable()
    while time.monotonic() < t0 + SECONDS:
        for fd, _ in poll.poll(0.1):
            i = number[fd]
            data = socks[i].recv(65536)
            arrived[i].append((time.monotonic_ns(), data))
    gc.enable()

    results = collections.defaultdict(list)
    for i, (link, way, pen, _) in enumerate(all_flows):
        results[link, way].append(judge(arrived[i], plan(seed, pen)))
    for (link, way), parts in results.items():
        line = {"link": link, "way": way, "seed": seed}
        for key in parts[0]:
            if isinstance(parts[0][key], collections.Counter):
                line[key] = sum((p[key] for p in parts), collections.Counter())
            else:
                line[key] = (max if key.startswith("max") else sum)(p[key] for p in parts)
        print(json.dumps(line))


def ipad(group, seed, host):
    def connect(port):
        for _ in range(100):
            try:
                return socket.create_connection((host, port), timeout=5)
            except OSError:
                time.sleep(0.1)
        raise SystemExit("The other end doesn't answer")

    all_flows = flows(group)
    control = connect(CONTROL)
    socks = []
    for i, (_, way, _, minor) in enumerate(all_flows):
        if way == "tcp":
            sock = connect(FLOWS + i)
            sock.setsockopt(socket.IPPROTO_TCP, socket.TCP_NODELAY, 1)
        else:
            sock = socket.socket(socket.AF_INET, socket.SOCK_DGRAM)
            sock.connect((host, FLOWS + i))
        sock.setblocking(False)
        socks.append(in_class(sock, minor))
    pictures = [(in_class(connect(PICTURES + k), minor), link) for k, (link, minor) in enumerate(picture_links(group))]
    shape(group, seed, "ipad")
    control.settimeout(60)
    control.recv(1)
    t0 = time.monotonic() + 0.5
    control.sendall(struct.pack("<d", t0))
    for sock, link in pictures:
        start(take_pictures, sock, t0, link)
    start_spoiling(group, t0, seed)

    # Flow after flow a little later, so that the pens don't all send in the same moment.
    events = sorted((t + i * 0.00015, i, *rest) for i, f in enumerate(all_flows) for t, *rest in plan(seed, f[2]))
    before = [collections.deque(maxlen=2) for _ in socks]
    padding, late, refused = bytes(SEALED + WEBSOCKET), 0.0, 0
    gc.disable()
    look = None
    for t, i, seq, stroke, kind in events:
        if look is None and t > SECONDS * 2 / 3:  # In the background, to see what TCP makes of the link
            look = subprocess.Popen(["ss", "-tiOnH"], stdout=subprocess.PIPE, text=True)
        sleep_until(t0 + t)
        way = all_flows[i][1]
        size = SEALED + WEBSOCKET if way == "tcp" else SEALED
        now = time.monotonic_ns()
        frame = FRAME.pack(size, seq, stroke, kind, now) + padding[FRAME.size:size]
        packet = b"".join(before[i]) + frame if way == "udp3" else frame
        before[i].append(frame)
        late = max(late, now / 1e9 - t0 - t)
        try:
            if socks[i].send(packet) != len(packet):
                raise SystemExit("A frame was sent in part: the figures would be wrong")
        except BlockingIOError:
            refused += 1
    print(f"{group}, seed {seed}: sent {len(events)} frames, at most {late * 1000:.1f} ms late, "
          f"{refused} refused", file=sys.stderr)
    tell_tcp_state(look.communicate()[0], all_flows)
    sleep_until(t0 + SECONDS)


def tell_tcp_state(sockets, all_flows):
    """What `ss -ti` said after two thirds of the time: one line per link, its pens side by side."""
    pens = collections.defaultdict(list)
    for line in sorted(sockets.splitlines(), key=lambda line: line.split()[4]):
        port = int(line.split()[4].rpartition(":")[2])
        if port >= FLOWS:
            pens[all_flows[port - FLOWS][0]].append(
                " ".join(re.findall(r"\b(?:rto|cwnd|ssthresh|retrans):\S+", line)))
    for link, states in pens.items():
        print(f"  ss -ti, {link}: " + " | ".join(states), file=sys.stderr)


# --- the figures

def judge(arrived, planned):
    """Follows spec-v0.md, section 4: a frame counts if it is newer than the last one and at most 250 ms old."""
    delays, lag = collections.Counter(), collections.Counter()  # In steps of 0.1 ms
    last, applied, late, overtaken, seen = 0, 0, 0, 0, set()
    strokes = collections.defaultdict(list)
    data = b""
    for now, more in arrived:
        data += more
        while len(data) >= FRAME.size and len(data) >= (size := FRAME.unpack_from(data)[0]):
            _, seq, stroke, kind, sent = FRAME.unpack_from(data)
            data = data[size:]
            if seq in seen:
                continue
            seen.add(seq)
            age = (now - sent) / 1e6
            if kind != COPY:
                late += age > TOO_OLD_MS
                delays[int(age * 10)] += 1
            if seq <= last or age > TOO_OLD_MS:
                if kind != COPY and age <= TOO_OLD_MS:
                    delays[int(age * 10)] -= 1  # Overtaken by a newer frame: it moves nothing, so it is lost
                    overtaken += 1
                continue
            last = seq
            applied += kind != COPY
            strokes[stroke].append((now / 1e6, sent / 1e6, kind))
    gaps = []
    for frames in strokes.values():
        for (then, sent, kind), (now, _, _) in zip(frames, frames[1:]):
            if kind != MOVE:
                break  # The stroke has ended; what follows are copies
            gaps.append(now - then)
            for ms in range(int(now - then)):
                lag[int((then + ms - sent) * 10)] += 1
    frames = sum(kind != COPY for *_, kind in planned)
    return {"frames": frames, "late": late, "lost": frames - applied - late, "overtaken": overtaken,
            "max_gap": max(gaps, default=0),
            "breaks": sum(g > WATCHDOG_MS for g in gaps), "delays": delays, "lag": lag}


def versions():
    tool = subprocess.run(["tc", "-V"], check=True, capture_output=True, text=True).stdout.strip()
    with open("/proc/sys/net/ipv4/tcp_congestion_control", encoding="ascii") as file:
        control = file.read().strip()
    print(f"Linux {platform.release()}; {tool}; Python {platform.python_version()}; congestion control {control}")


def percentile(counts, share):
    left = share * sum(counts.values())
    for step in sorted(counts):
        left -= counts[step]
        if left <= 0:
            return step / 10
    return 0.0


def table(file):
    runs = collections.defaultdict(list)
    for line in open(file, encoding="utf-8"):
        run = json.loads(line)
        for key in ("delays", "lag"):
            run[key] = collections.Counter({int(k): v for k, v in run[key].items() if v})
        runs[run["link"], run["way"]].append(run)
    print("| Link | Sent by | p50 | p95 | p99 | p99 by run | p99.5 | Worst | Lost | Of these overtaken (frames) "
          "| Over 250 ms | Longest gap | Breaks a minute | Lag p99 |")
    print("|---" * 14 + "|")
    for (link, way), parts in runs.items():
        delays, lag = (sum((p[key] for p in parts), collections.Counter()) for key in ("delays", "lag"))
        frames, single = sum(p["frames"] for p in parts), [percentile(p["delays"], 0.99) for p in parts]
        lost, late = (100 * sum(p[key] for p in parts) / frames for key in ("lost", "late"))
        minutes = frames * FRAME_S / 60
        print(f"| {link} | {WAYS[way]} | {percentile(delays, 0.5):.1f} | {percentile(delays, 0.95):.1f} "
              f"| {percentile(delays, 0.99):.1f} | {min(single):.1f}-{max(single):.1f} "
              f"| {percentile(delays, 0.995):.1f} | {max(delays) / 10:.0f} "
              f"| {lost:.2f} % | {sum(p['overtaken'] for p in parts)} | {late:.2f} % "
              f"| {max(p['max_gap'] for p in parts):.0f} | {sum(p['breaks'] for p in parts) / minutes:.1f} | {percentile(lag, 0.99):.0f} |")
    print(f"\n{len(parts)} runs, {frames} frames in each row, {minutes:.0f} minutes of drawing. Times in ms.")


if __name__ == "__main__":
    command, *rest = sys.argv[1:]
    if command == "pc":
        pc(rest[0], int(rest[1]))
    elif command == "ipad":
        ipad(rest[0], int(rest[1]), rest[2])
    elif command == "versions":
        versions()
    else:
        table(rest[0])
