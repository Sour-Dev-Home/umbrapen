"""Makes the finished website in site/upload/, the folder to drag into Cloudflare (docs/website.md). From the repo root:

  python site/build.py             builds and checks it
  python site/build.py --preview   and shows it on this PC, with the headers of `_headers` really sent

/privacy and /support are made from PRIVACY.md and SUPPORT.md. The converter knows only the Markdown that these two use
and stops at anything else, so that nothing reaches a visitor half converted.
"""

from __future__ import annotations

import base64
import hashlib
import html
import http.server
import pathlib
import re
import shutil
import sys
import tomllib
from html.parser import HTMLParser

ROOT = pathlib.Path(__file__).resolve().parents[1]
UPLOAD = "site/upload"
ADDRESS = "https://umbrapen.com"
REPOSITORY = "https://github.com/Sour-Dev-Home/umbrapen"
MOST_BYTES = 300_000  # index.html with everything it can load
PAGES = {  # file: (address, title, description)
    "index.html": ("/", "Umbrapen: your iPad as a pen tablet for Windows",
                   "Draw on your iPad with Apple Pencil, and your Windows PC gets a real pen with pressure and tilt."),
    "privacy.html": ("/privacy", "Privacy: Umbrapen", "What Umbrapen and this website store and send, and how to delete it."),
    "support.html": ("/support", "Support: Umbrapen", "How to get help with Umbrapen, and what to write."),
    "404.html": ("", "Page not found: Umbrapen", "This page doesn’t exist."),
}
FROM_MARKDOWN = {"PRIVACY.md": "privacy.html", "SUPPORT.md": "support.html"}
STORES = {"microsoft_store": r"https://apps\.microsoft\.com/detail/[\w./?=&-]+",
          "app_store": r"https://(apps\.apple\.com|testflight\.apple\.com/join)/[\w./?=&-]+"}
# The only files copied from site/static. Cloudflare would obey some others, such as _redirects and _worker.js.
STATIC = ("apple-touch-icon.png", "bigger-buttons.webp", "code.svg", "favicon.ico", "gabarito-OFL.txt", "gabarito-bold.woff2",
          "icon.svg", "light-touch.webp", "line-on-ipad.svg", "line-on-pc.svg", "social.png", "steady-hand.webp")
NOT_OUT = r"only development builds|not out yet|not released yet|isn[’']t released|being tested|isn[’']t ready yet"


class Refused(Exception):
    """The site can't be built like this. The message says why."""


# ---------- Markdown ----------

MAIL = re.compile(r"[\w.+-]+@[\w-]+(?:\.[\w-]+)+")
PIECE = re.compile(r"`(?P<code>[^`]+)`|\*\*(?P<bold>[^*]+)\*\*|\[(?P<text>[^\[\]]+)\]\((?P<link>[^()\s]+)\)")
# What is left after the pieces above must be plain words.
NOT_PLAIN = re.compile(r"[*`\[\]<>\\|~]|(?<!\w)_|_(?!\w)|://|&#?\w+;")


def mail_link(address: str) -> str:
    """The comments keep Cloudflare from replacing the address with a script of its own."""
    return f'<!--email_off--><a href="mailto:{address}">{address}</a><!--/email_off-->'


def plain(text: str) -> str:
    if found := NOT_PLAIN.search(text):
        raise Refused(f"Markdown that the converter doesn't know, at “{found[0]}” in: {text.strip()[:80]}")
    text = re.sub(r"(^|[\s(])\"", r"\1“", text).replace('"', "”")
    text = re.sub(r"(^|[\s(])'", r"\1‘", text).replace("'", "’")
    return MAIL.sub(lambda found: mail_link(found[0]), html.escape(text, quote=False))


def address_of(link: str, root: pathlib.Path) -> str:
    if link in FROM_MARKDOWN:
        return PAGES[FROM_MARKDOWN[link]][0]
    if re.fullmatch(r"https://[\w.-]+(/[\w./-]*)?", link):
        return link
    if re.fullmatch(r"[\w-][\w./-]*", link) and ".." not in link and (root / link).is_file():
        return f"{REPOSITORY}/blob/main/{link}"
    raise Refused(f"a link to neither a file in the repository nor an https address: {link}")


def inline(text: str, root: pathlib.Path) -> str:
    done, at = [], 0
    for piece in PIECE.finditer(text):
        done.append(plain(text[at:piece.start()]))
        at = piece.end()
        if piece["code"] is not None:
            done.append(f"<code>{html.escape(piece['code'])}</code>")
        elif piece["bold"] is not None:
            done.append(f"<b>{inline(piece['bold'], root)}</b>")
        else:
            done.append(f'<a href="{html.escape(address_of(piece["link"], root))}">{plain(piece["text"])}</a>')
    return "".join(done) + plain(text[at:])


def table(lines: list[str], root: pathlib.Path) -> str:
    rows = []
    for line in lines:
        if not re.fullmatch(r"\|.*\|", line):
            raise Refused(f"a line in a table that doesn't begin and end with “|”: {line[:80]}")
        rows.append([cell.strip() for cell in line[1:-1].split("|")])
    if len(rows) < 3 or any(cell != "---" for cell in rows[1]) or len({len(row) for row in rows}) != 1:
        raise Refused(f"a table without a head, a line of |---| and rows of the same length: {lines[0][:80]}")
    names = [inline(cell, root) for cell in rows[0]]
    if any("<" in name for name in names):
        raise Refused(f"a table's head must be plain words: {lines[0][:80]}")
    # The roles stay when the narrow layout turns the rows into cards, which would hide the table from a screen reader.
    head = "".join(f'<th scope="col" role="columnheader">{name}</th>' for name in names)
    body = "".join('<tr role="row">' + "".join(
        f'<td role="cell" data-column="{name}">{inline(cell, root)}</td>' for name, cell in zip(names, row)) + "</tr>\n"
        for row in rows[2:])
    return (f'<table role="table"><thead role="rowgroup"><tr role="row">{head}</tr></thead>\n'
            f'<tbody role="rowgroup">\n{body}</tbody></table>')


def bullets(lines: list[str], root: pathlib.Path) -> str:
    items: list[str] = []
    for line in lines:
        if line.startswith("- "):
            items.append(line[2:])
        elif re.match(r"  [^\s\-*+#>|]", line):
            items[-1] += " " + line[2:]
        else:
            raise Refused(f"a list with a line that is neither “- ” nor its continuation: {line[:80]}")
    return '<ul class="lines">' + "".join(f"<li>{inline(item, root)}</li>" for item in items) + "</ul>"


def blocks(markdown: str, root: pathlib.Path) -> list[tuple[str, str]]:
    """The text as (kind, HTML), where the kind is h1, h2, p, ul or table."""
    found = []
    for block in re.split(r"\n(?:[ \t]*\n)+", markdown.strip("\n")):
        lines = block.split("\n")
        if any(line.endswith("  ") or "\t" in line for line in lines):
            raise Refused(f"two spaces at a line's end, or a tab: {lines[0][:80]}")
        if heading := re.fullmatch(r"(#{1,2}) (\S.*)", block):
            found.append((f"h{len(heading[1])}", inline(heading[2], root)))
        elif block.startswith("- "):
            found.append(("ul", bullets(lines, root)))
        elif block.startswith("|"):
            found.append(("table", table(lines, root)))
        elif any(re.match(r"\s|#|>|[-+*=]|\d+[.)]|\||:", line) and not line.startswith("**") for line in lines):
            raise Refused(f"Markdown that the converter doesn't know, in: {block[:120]}")
        else:
            found.append(("p", f"<p>{inline(' '.join(lines), root)}</p>"))
    return found


def convert(markdown: str, root: pathlib.Path) -> tuple[str, str]:
    """The page's top (its heading and first words) and the rest, one part for each `## `."""
    found = blocks(markdown, root)
    if not found or [kind for kind, _ in found].count("h1") != 1 or found[0][0] != "h1":
        raise Refused("the text must begin with its only “# ” heading")
    first = next((at for at, (kind, _) in enumerate(found) if kind == "h2"), len(found))
    lead = found[1:first]
    if any(kind != "p" for kind, _ in lead):
        raise Refused("only paragraphs can stand before the first “## ” heading")
    top = f'<div class="two"><h1>{found[0][1]}</h1>\n<div class="end">{"".join(text for _, text in lead)}</div></div>'
    parts, cell = [], []

    def close_cell() -> None:
        if cell:
            parts.append(f'<div class="rest">{"".join(cell)}</div>')
            cell.clear()

    for kind, text in found[first:]:
        if kind == "h2":
            close_cell()
            parts.append(("</div>\n" if parts else "") + f'<div class="two fact"><h2>{text}</h2>')
        elif kind == "table":
            close_cell()
            parts.append(text)
        else:
            cell.append(text)
    close_cell()
    return top, '<section class="text">\n' + "\n".join(parts) + ("</div>" if parts else "") + "\n</section>"


# ---------- the pages ----------

def read_settings(folder: pathlib.Path) -> dict:
    settings = tomllib.loads((folder / "settings.toml").read_text(encoding="utf-8"))
    if set(settings) != {"released", *STORES} or not isinstance(settings["released"], bool):
        raise Refused("settings.toml must hold released (true or false), microsoft_store and app_store, and nothing else")
    if settings["released"]:
        for name, shape in STORES.items():
            if not re.fullmatch(shape, str(settings[name])):
                raise Refused(f"released is true, but {name} in settings.toml isn't a link into that store")
    return settings


def choose(text: str, states: dict[str, bool]) -> str:
    """Keeps one side of each <!--released-->...<!--else-->...<!--end-->, and of each <!--testflight-->... the same way."""
    return re.sub(r"<!--(released|testflight)-->(.*?)<!--else-->(.*?)<!--end-->",
                  lambda both: both[2 if states[both[1]] else 3], text, flags=re.DOTALL)


def copy_static(source: pathlib.Path, out: pathlib.Path) -> None:
    found = {path.name for path in source.iterdir()}
    if extra := sorted(found - set(STATIC)):
        raise Refused(f"site/static holds {', '.join(extra)}, which isn't on the list STATIC in site/build.py")
    if missing := sorted(set(STATIC) - found):
        raise Refused(f"site/static has no {', '.join(missing)}")
    out.mkdir(parents=True)
    for name in STATIC:
        shutil.copyfile(source / name, out / name)


def fill(text: str, values: dict[str, str]) -> str:
    def value(name: re.Match[str]) -> str:
        if name[1] not in values:
            raise Refused(f"nothing to put in for {name[0]}")
        return values[name[1]]
    return re.sub(r"\{\{([^{}]*)\}\}", value, text)


def hash_of(script: str) -> str:
    return "sha256-" + base64.b64encode(hashlib.sha256(script.encode("utf-8")).digest()).decode()


def make(root: pathlib.Path, out: pathlib.Path) -> None:
    source = root / "site"

    def read(name: str) -> str:
        return (source / name).read_text(encoding="utf-8")

    settings = read_settings(source)
    texts = {name: (root / name).read_text(encoding="utf-8") for name in FROM_MARKDOWN}
    mail = MAIL.search(texts["SUPPORT.md"])
    if mail is None:
        raise Refused("SUPPORT.md names no address to write to")
    script = "\n" + read("site.js")
    testflight = settings["released"] and "testflight." in settings["app_store"]
    values = {
        "repository": REPOSITORY,
        "mail": mail_link(mail[0]).replace("<a ", '<a class="mail" ').replace("@gmail.com</a>", "<wbr>@gmail.com</a>"),
        "microsoft store": html.escape(settings["microsoft_store"]),
        "app store": html.escape(settings["app_store"]),
        "app store words": "Get the test version in TestFlight" if testflight else "Get it in the App Store",
        "script hash": hash_of(script),
    }
    parts = {}
    for name in ("index.html", "404.html"):
        states = {"released": settings["released"], "testflight": testflight}
        top, main = choose(read(name), states).split("<!--main-->")
        parts[name] = (fill(top, values), fill(main, values))
    for text, name in FROM_MARKDOWN.items():
        try:
            parts[name] = convert(texts[text], root)
        except Refused as why:
            raise Refused(f"{text}: {why}") from why

    copy_static(source / "static", out)
    for name, (address, title, description) in PAGES.items():
        meta = "" if not address else (
            f'<link rel="canonical" href="{ADDRESS}{address}">\n<meta property="og:title" content="{html.escape(title)}">\n'
            f'<meta property="og:description" content="{html.escape(description)}">\n<meta property="og:type" content="website">\n'
            f'<meta property="og:url" content="{ADDRESS}{address}">\n<meta property="og:image" content="{ADDRESS}/social.png">')
        page = fill(read("layout.html"), values | {
            "title": html.escape(title), "description": html.escape(description), "address": meta,
            "top": parts[name][0].strip(), "main": parts[name][1].strip(),
            "script": f"<script>{script}</script>" if name == "index.html" else ""})
        if address:
            page = re.sub(rf'(<nav .*?<a )(href="{address}">)(?!<svg)', r'\1aria-current="page" \2', page, count=1)
        (out / name).write_text(page, encoding="utf-8", newline="\n")
    for name in ("style.css", "noscript.css", "robots.txt"):
        (out / name).write_text(read(name), encoding="utf-8", newline="\n")
    (out / "_headers").write_text(fill(read("_headers"), values), encoding="utf-8", newline="\n")
    check(out, settings["released"])


# ---------- what must be true of the finished folder ----------

class Page(HTMLParser):
    """What a page loads, links to and holds."""

    def __init__(self, text: str) -> None:
        super().__init__()
        self.loads: list[str] = []
        self.links: list[str] = []
        self.ids: set[str] = set()
        self.tags: list[str] = []
        self.scripts: list[str] = []
        self.wrong: list[str] = []
        self.inside = ""
        self.feed(text)
        self.close()

    def handle_starttag(self, tag, attributes):
        named = {name: value or "" for name, value in attributes}
        self.tags.append(tag)
        self.inside = tag
        if tag == "script":
            self.scripts.append("")
        if "id" in named:
            self.ids.add(named["id"])
        for name, value in named.items():
            if name == "style" or name.startswith("on"):
                self.wrong.append(f"the policy forbids {name}= in <{tag}>")
            elif name in ("src", "srcset", "poster", "data", "action", "formaction", "xlink:href", "background"):
                self.loads.append(value)
            elif name == "href" and tag in ("a", "area"):
                self.links.append(value)
            elif name == "href" and named.get("rel") != "canonical":
                self.loads.append(value)
        if tag in ("style", "iframe", "object", "embed", "base", "form") or named.get("http-equiv"):
            self.wrong.append(f"the page can't have <{tag}>")

    def handle_startendtag(self, tag, attributes):
        self.handle_starttag(tag, attributes)
        self.inside = ""

    def handle_endtag(self, tag):
        self.inside = ""

    def handle_data(self, data):
        if self.inside == "script":
            self.scripts[-1] += data


def css_loads(text: str) -> list[str]:
    text = re.sub(r"/\*.*?\*/", "", text, flags=re.DOTALL)
    return re.findall(r"url\(\s*[\"']?([^\"')]*)", text) + re.findall(r"@import[^;]*", text)


def check(out: pathlib.Path, released: bool) -> None:
    wrong: list[str] = []
    files = {path.relative_to(out).as_posix(): path for path in out.rglob("*") if path.is_file()}
    texts = {name: path.read_text(encoding="utf-8") for name, path in files.items()
             if path.suffix in (".html", ".css", ".js", ".svg", ".txt") or name == "_headers"}
    pages = {name: Page(texts[name]) for name in PAGES}
    policy = re.search(r"^/\*\n(?:  .*\n)*?  Content-Security-Policy: (.*)$", texts["_headers"], re.MULTILINE)
    if policy is None:
        raise Refused("_headers has no Content-Security-Policy for every page")
    if "unsafe" in policy[1]:
        wrong.append("_headers: the policy allows something unsafe")
    hashes = set(re.findall(r"'(sha256-[^']+)'", policy[1]))
    wanted = {hash_of(script) for page in pages.values() for script in page.scripts}
    if hashes != wanted:
        wrong.append("_headers: the hashes aren't those of the scripts in the pages")

    for name, text in texts.items():
        if name == "gabarito-OFL.txt":
            continue
        for pattern, why in ((r"NEEDS[\s_-]*VERIFICATION", "a mark for an open question would reach visitors"),
                             (r"\{\{[\w ]*\}\}|<!--\s*(released|testflight|else|end|main)\s*-->", "a placeholder is left"),
                             (r"\bdraft\b|\bTODO\b", "a rest of the draft is left")):
            if re.search(pattern, text, re.IGNORECASE):
                wrong.append(f"{name}: {why}")

    def loaded(names: list[str], where: str) -> None:
        for name in names:
            if not re.fullmatch(r"/[\w.-]+", name) or name[1:] not in files:
                wrong.append(f"{where}: loads something that isn't a file of this site: {name[:80]}")

    addresses = {address: name for name, (address, _, _) in PAGES.items() if address}
    for name, page in pages.items():
        text = texts[name]
        wrong += [f"{name}: {why}" for why in page.wrong]
        loaded(page.loads, name)
        for link in page.links:
            place, _, part = link.partition("#")
            target = name if not place else addresses.get(place)
            if re.match(r"https://[\w.-]+(/|$)|mailto:", link):
                continue
            if target is None or (part and part not in pages[target].ids):
                wrong.append(f"{name}: a link that leads nowhere: {link[:80]}")
        if page.tags.count("h1") != 1 or '<html lang="en">' not in text:
            wrong.append(f"{name}: needs one h1 and its language")
        if not re.search(r"<title>[^<]+</title>", text) or not re.search(r'name="description" content="[^"]+"', text):
            wrong.append(f"{name}: needs a title and a description")
        if MAIL.search(re.sub(r"<!--email_off-->.*?<!--/email_off-->", "", text, flags=re.DOTALL)):
            wrong.append(f"{name}: an email address outside email_off, which Cloudflare could replace")
        if released and (found := re.search(NOT_OUT, text, re.IGNORECASE)):
            wrong.append(f"{name}: says “{found[0]}”, but released is true")
    for name in ("style.css", "noscript.css"):
        loaded(css_loads(texts[name]), name)
    if any("://" in script for page in pages.values() for script in page.scripts):
        wrong.append("the script names an address")
    if not wrong and (total := weight(out)) > MOST_BYTES:  # Only now is everything that it loads a file here.
        wrong.append(f"index.html with everything it loads has {total} bytes, over {MOST_BYTES}")
    if wrong:
        raise Refused("\n  ".join(["the finished pages aren't right:", *wrong]))


def weight(out: pathlib.Path) -> int:
    """index.html with everything it can load, uncompressed, also what only a browser without JavaScript needs."""
    names = set(Page((out / "index.html").read_text(encoding="utf-8")).loads)
    for name in [name for name in names if name.endswith(".css")]:
        names |= set(css_loads((out / name[1:]).read_text(encoding="utf-8")))
    return sum((out / name[1:]).stat().st_size for name in names) + (out / "index.html").stat().st_size


def build(root: pathlib.Path, out: pathlib.Path) -> None:
    """After a refusal there is no folder, so that an old or a wrong one can't be uploaded."""
    if out.is_symlink() or out.is_junction():
        raise Refused(f"{out.name} is a link. Remove it")
    if out.exists():
        shutil.rmtree(out)
    try:
        make(root, out)
    except BaseException:
        shutil.rmtree(out, ignore_errors=True)
        raise


# ---------- a look at it on this PC ----------

def headers_of(text: str) -> list[tuple[str, str]]:
    """The headers for every page: the lines under `/*`."""
    block = re.search(r"^/\*\n((?:  .*\n)+)", text, re.MULTILINE)
    return [tuple(line.strip().split(": ", 1)) for line in block[1].splitlines()] if block else []


def server(out: pathlib.Path, port: int) -> http.server.ThreadingHTTPServer:
    """Serves the folder as Cloudflare does, as far as docs/website.md knows it: /privacy, 404.html and the headers."""
    headers = headers_of((out / "_headers").read_text(encoding="utf-8"))

    class Handler(http.server.SimpleHTTPRequestHandler):
        extensions_map = http.server.SimpleHTTPRequestHandler.extensions_map | {
            ".woff2": "font/woff2", ".webp": "image/webp", ".svg": "image/svg+xml", ".ico": "image/x-icon"}

        def do_GET(self):
            name = self.path.split("?")[0][1:] or "index.html"
            name = name if (out / name).is_file() else f"{name}.html"
            status = 200
            if not re.fullmatch(r"[\w.-]+", name) or name == "_headers" or not (out / name).is_file():
                name, status = "404.html", 404
            data = (out / name).read_bytes()
            self.send_response(status)
            kind = self.guess_type(name)
            self.send_header("Content-Type", kind + ("; charset=utf-8" if kind.startswith("text/") else ""))
            self.send_header("Content-Length", str(len(data)))
            for header, value in headers:
                self.send_header(header, value)
            self.end_headers()
            self.wfile.write(data)

        def log_message(self, *_):
            pass

    return http.server.ThreadingHTTPServer(("127.0.0.1", port), Handler)


def main(arguments: list[str]) -> int:
    if arguments not in ([], ["--preview"]):
        print("usage: python site/build.py [--preview]", file=sys.stderr)
        return 2
    sys.stdout.reconfigure(encoding="utf-8")
    sys.stderr.reconfigure(encoding="utf-8")
    out = ROOT / UPLOAD
    try:
        build(ROOT, out)
    except Refused as why:
        print(f"Not built. {why}", file=sys.stderr)
        return 1
    files = sorted(path.relative_to(out).as_posix() for path in out.rglob("*") if path.is_file())
    released = read_settings(ROOT / "site")["released"]
    print(f"Built as {'released' if released else 'not out yet'}. Drag this folder into Cloudflare: {UPLOAD}/")
    for name in files:
        print(f"  {name:24}{(out / name).stat().st_size:>8} bytes")
    print(f"index.html with everything it loads: {weight(out)} bytes")
    if arguments:
        with server(out, 8737) as running:
            print("Look at it: http://127.0.0.1:8737/ (Ctrl+C ends it)", flush=True)
            try:
                running.serve_forever()
            except KeyboardInterrupt:
                pass
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv[1:]))
