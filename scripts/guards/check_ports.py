"""Port guard: only one place in the program opens a port (docs/own-network-check.md, S8).

Usage: check_ports.py FILE...  (files under agent/src/)

That place refuses every sender from outside the own network. A port opened anywhere else would not, and UDP needs a
decision of its own, because a UDP sender's address can be made up. Comments count too, so that nothing has to be told
apart.
"""

from __future__ import annotations

import pathlib
import re
import sys

NAMES = {
    # As whole words, so that MirrorSocket( and ClientWebSocket( pass.
    "Socket(": r"\bSocket\s*\(",
    ".Bind(": r"\.Bind\s*\(",
    "TcpListener": r"\bTcpListener\b",
    "HttpListener": r"\bHttpListener\b",
    "UdpClient": r"\bUdpClient\b",
    "QuicListener": r"\bQuicListener\b",
    "KestrelServer(": r"\bKestrelServer\s*\(",
    "UseKestrel": r"\bUseKestrel",
    "WebApplication": r"\bWebApplication",
    "ConfigureWebHost": r"\bConfigureWebHost",
    "WebHost": r"\bWebHost\b",
    "SocketTransportFactory": r"\bSocketTransportFactory\b",
    "CreateDefaultBoundListenSocket": r"\bCreateDefaultBoundListenSocket\b",
    # Our own port, opened by somebody who then doesn't ask who connects.
    "ListeningSocket.Open": r"\bListeningSocket\s*\.\s*Open\b",
    # A pipe can be reached from the network too.
    "NamedPipeServerStream": r"\bNamedPipeServerStream",
    # "Socket one = new(...)" and Windows' own calls.
    "SocketType": r"\bSocketType\b",
    "ws2_32": r"(?i)\bws2_32\b",
    # What lets a test listen on the loopback address (S6).
    "loopbackForTests: true": r"\bloopbackForTests\s*:\s*true\b",
}

# Our own transport's port, and the server that gets its connections.
ALLOWED = {
    "agent/src/Network/ListeningSocket.cs": {"Socket(", ".Bind(", "SocketType"},
    "agent/src/Network/PageListener.cs": {"KestrelServer(", "ListeningSocket.Open"},
}


def names_in(text: str) -> list[str]:
    return [name for name, pattern in NAMES.items() if re.search(pattern, text)]


def main(files: list[str]) -> int:
    bad = 0
    for file in files:
        path = pathlib.Path(file)
        if path.suffix.lower() != ".cs" or not path.exists():
            continue  # git still lists a deleted file until the deletion is staged
        allowed = ALLOWED.get(path.as_posix(), set())
        # Without its zero bytes, UTF-16 reads like UTF-8.
        content = path.read_bytes().replace(b"\0", b"").decode("utf-8", errors="replace")
        for number, line in enumerate(content.split("\n"), start=1):
            for name in names_in(line):
                if name not in allowed:
                    print(f"{file}:{number}: {name} can open a port. Only PageListener.cs does that, "
                          "with ListeningSocket.cs")
                    bad += 1
    return 1 if bad else 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
