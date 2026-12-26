"""Tests for site/build.py: builds the real site into a temporary folder, and spoiled copies of it, which it must refuse.
Run from the repo root: python scripts/tests/test_site.py"""

from __future__ import annotations

import http.client
import pathlib
import re
import shutil
import sys
import tempfile
import threading
import unittest

ROOT = pathlib.Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT / "site"))
sys.dont_write_bytecode = True
import build  # noqa: E402

STORE = 'microsoft_store = "https://apps.microsoft.com/detail/abc123"'
APP = 'app_store = "https://apps.apple.com/app/id1"'
TESTFLIGHT = 'app_store = "https://testflight.apple.com/join/abc"'


class SiteCase(unittest.TestCase):
    def setUp(self):
        self.root = pathlib.Path(tempfile.mkdtemp())
        self.addCleanup(shutil.rmtree, self.root, ignore_errors=True)
        shutil.copytree(ROOT / "site", self.root / "site", ignore=shutil.ignore_patterns("upload", "__pycache__"))
        (self.root / "docs").mkdir()
        for name in ("PRIVACY.md", "SUPPORT.md", "SECURITY.md", "docs/troubleshooting.md"):
            shutil.copy(ROOT / name, self.root / name)
        self.out = self.root / "out"

    def build(self) -> dict[str, str]:
        build.build(self.root, self.out)
        return {name: (self.out / name).read_text(encoding="utf-8") for name in (*build.PAGES, "_headers", "style.css")}

    def change(self, name: str, old: str, new: str) -> None:
        path = self.root / name
        text = path.read_text(encoding="utf-8")
        self.assertIn(old, text, name)
        path.write_text(text.replace(old, new, 1), encoding="utf-8", newline="\n")

    def add(self, name: str, text: str) -> None:
        with (self.root / name).open("a", encoding="utf-8", newline="\n") as file:
            file.write(text)

    def settings(self, *lines: str) -> None:
        (self.root / "site/settings.toml").write_text("\n".join(lines), encoding="utf-8")

    def release(self, app: str = APP) -> None:
        """Both links, and the two sentences in PRIVACY.md that a release makes untrue."""
        self.settings("released = true", STORE, app)
        self.change("PRIVACY.md", "It is not released yet, and this page", "This page")
        self.change("PRIVACY.md", " Only development builds have this so far.", "")

    def refuses(self, why: str) -> None:
        with self.assertRaisesRegex(build.Refused, why):
            build.build(self.root, self.out)
        self.assertFalse(self.out.exists(), "a refused build left a folder that could be uploaded")


class ConverterCase(unittest.TestCase):
    def html(self, markdown: str) -> str:
        return "".join(build.convert("# Title\n\nLead.\n\n## Part\n\n" + markdown, ROOT))

    def test_it_converts_what_the_two_files_use(self):
        for markdown, expected in (
                ("One\ntwo **bold `x`** end.", "<p>One two <b>bold <code>x</code></b> end.</p>"),
                ("- a\n  more\n- **b:** c", '<ul class="lines"><li>a more</li><li><b>b:</b> c</li></ul>'),
                ("| A | B |\n|---|---|\n| `c` | d |", '<td role="cell" data-column="A"><code>c</code></td>'),
                ('Say "yes" (\'no\'), it\'s Windows\' own.', "Say “yes” (‘no’), it’s Windows’ own."),
                ("`a\"b`", "<code>a&quot;b</code>"),
                ("Tom & Ann", "Tom &amp; Ann"),
                ("`<b>&`", "<code>&lt;b&gt;&amp;</code>")):
            with self.subTest(markdown):
                self.assertIn(expected, self.html(markdown))

    def test_links_lead_to_the_site_or_to_github(self):
        for link, expected in (("PRIVACY.md", "/privacy"), ("SUPPORT.md", "/support"),
                               ("SECURITY.md", build.REPOSITORY + "/blob/main/SECURITY.md"),
                               ("docs/troubleshooting.md", build.REPOSITORY + "/blob/main/docs/troubleshooting.md"),
                               ("https://example.com/a", "https://example.com/a")):
            with self.subTest(link):
                self.assertIn(f'<a href="{expected}">x</a>', self.html(f"[x]({link})"))

    def test_it_refuses_every_other_link(self):
        for link in ("missing.md", "../x.md", "/etc/x", "http://example.com", "javascript:alert", "#part", "//example.com",
                     "docs/../SECURITY.md", 'https://example.com/"x'):
            with self.subTest(link), self.assertRaises(build.Refused):
                self.html(f"[x]({link})")

    def test_it_refuses_markdown_it_does_not_know(self):
        for markdown in ("### Third level", "> quote", "1. one", "2) two", "* star", "+ plus", "---", "Title\n===", "```\ncode\n```",
                         "    code", "- a\n  - nested", "- a\nlazy", "text\n- list at once", "a *b*", "a _b_", "a ~~b~~", "![x](y.png)",
                         "[x][y]", "<b>x</b>", "a \\* b", "a &amp; b", "see https://example.com", "two  \nlines", "a\tb",
                         "`open", "**open", "| A |\n|---|\n| a | b |", "| A |\n|:--|\n| a |", "| A |\n|---|", "|a|\ntext",
                         "# Second title", "[x]: y", "Wait. [LATER]"):
            with self.subTest(markdown), self.assertRaises(build.Refused):
                self.html(markdown)


class TextCase(SiteCase):
    def test_the_whole_text_of_both_files_is_on_their_pages(self):
        """Word for word, and /index has no second copy of a paragraph."""
        pages = self.build()

        def words(text: str) -> str:
            return re.sub(r"[^\w%/]+", " ", text).strip()

        for file, page in build.FROM_MARKDOWN.items():
            main = re.sub(r"<[^>]+>", " ", pages[page].replace("&amp;", "&"))
            text = re.sub(r"\]\([^)]*\)", "]", (ROOT / file).read_text(encoding="utf-8"))
            for block in re.split(r"\n\n|\n(?=[-|])", text):
                if words(block):
                    self.assertIn(words(block), words(main), file)

    def test_a_change_in_the_file_changes_the_page(self):
        self.change("SUPPORT.md", "it can take some days", "it can take a <week")
        self.refuses("SUPPORT.md: Markdown that the converter doesn't know")
        self.change("SUPPORT.md", "a <week", "a week & more")
        self.assertIn("it can take a week &amp; more", self.build()["support.html"])

    def test_an_open_question_never_reaches_a_visitor(self):
        for name, where in (("PRIVACY.md", "\n\nWords. **NEEDS VERIFICATION**\n"), ("site/style.css", "/* needs verification */"),
                            ("site/404.html", "<p>[NEEDS\nVERIFICATION]</p>")):
            with self.subTest(name):
                self.setUp()
                self.add(name, where)
                self.refuses(re.escape("a mark for an open question"))

    def test_nothing_of_the_draft_or_a_placeholder_is_left(self):
        for text, why in (("<p>Draft: later</p>", "draft"), ("<!--released-->", "placeholder"), ("<p>TODO</p>", "draft"),
                          ("<p>{{unknown}}</p>", "nothing to put in")):
            with self.subTest(text):
                self.setUp()
                self.add("site/index.html", text)
                self.refuses(why)


class ReleaseCase(SiteCase):
    def test_before_the_release_there_is_no_link_to_a_store(self):
        page = self.build()["index.html"]
        self.assertIn("Microsoft Store: not out yet", page)
        self.assertIn("App Store: not out yet", page)
        self.assertNotIn('class="store"', page)
        self.assertIn("under the pen isn’t ready yet", page)

    def test_after_it_both_links_are_there(self):
        for app, words in ((APP, "Get it in the App Store"), (TESTFLIGHT, "Get the test version in TestFlight")):
            with self.subTest(app):
                self.setUp()
                self.release(app)
                page = self.build()["index.html"]
                self.assertIn('href="https://apps.microsoft.com/detail/abc123">Get it in the Microsoft Store', page)
                self.assertIn(f'{app[13:-1]}">{words}', page)
                self.assertNotRegex(page, "(?i)not out yet|being tested|isn’t ready yet")

    def test_it_refuses_a_release_without_both_real_links(self):
        for lines in (('microsoft_store = ""', APP), (STORE, 'app_store = ""'), (STORE, 'app_store = "https://example.com/app"'),
                      ('microsoft_store = "https://apps.microsoft.com.example.com/detail/a"', APP),
                      (STORE, 'app_store = "https://apps.apple.com/\\"onclick"')):
            with self.subTest(lines):
                self.settings("released = true", *lines)
                self.refuses("isn't a link into that store")

    def test_it_refuses_other_settings(self):
        for lines in (("released = false", STORE), ('released = "false"', STORE, APP), ("released = false", STORE, APP, "x = 1")):
            with self.subTest(lines):
                self.settings(*lines)
                self.refuses("settings.toml must hold")

    def test_a_released_site_does_not_say_that_it_is_not(self):
        """PRIVACY.md says both today, so a release must change it first."""
        for old, new, left in ((" Only development builds have this so far.", "", "not released yet"),
                               ("It is not released yet, and this page", "This page", "Only development builds")):
            with self.subTest(left):
                self.setUp()
                self.settings("released = true", STORE, APP)
                self.change("PRIVACY.md", old, new)
                self.refuses(f"privacy.html: says “{left}”")

    def test_a_link_to_testflight_says_twice_what_apple_sends_us(self):
        words = "In the test version, Apple sends us crash logs and usage data."
        self.assertNotIn(words, self.build()["index.html"])
        for app, times in ((APP, 0), (TESTFLIGHT, 2)):
            with self.subTest(app):
                self.setUp()
                self.release(app)
                self.assertEqual(self.build()["index.html"].count(words), times)

    def test_only_a_released_site_says_that_the_ipad_shows_the_monitor(self):
        words = "Whoever holds the iPad can then see it and use the PC."
        self.assertNotIn(words, self.build()["index.html"])
        self.release()
        self.assertIn(words, self.build()["index.html"])


class LoadingCase(SiteCase):
    def test_the_policy_allows_the_one_script_and_nothing_unsafe(self):
        pages = self.build()
        policy = dict(build.headers_of(pages["_headers"]))["Content-Security-Policy"]
        scripts = [script for name in build.PAGES for script in re.findall(r"<script>(.*?)</script>", pages[name], re.DOTALL)]
        self.assertEqual(len(scripts), 1)
        self.assertIn(f"script-src '{build.hash_of(scripts[0])}';", policy)
        self.assertIn("default-src 'none'", policy)
        self.assertIn("frame-ancestors 'none'", policy)
        self.assertNotIn("unsafe", policy)
        self.assertLess(max(map(len, pages["_headers"].splitlines())), 2000)  # Cloudflare's limit

    def test_it_refuses_hashes_that_are_not_those_of_the_scripts(self):
        self.change("site/_headers", "{{script hash}}", "sha256-AAAA")
        self.refuses("the hashes aren't those of the scripts")

    def test_it_refuses_a_second_script(self):
        self.add("site/404.html", "<script>1</script>")
        self.refuses("the hashes aren't those of the scripts")

    def test_it_refuses_an_unsafe_policy(self):
        self.change("site/_headers", "style-src 'self'", "style-src 'self' 'unsafe-inline'")
        self.refuses("unsafe")

    def test_it_refuses_what_loads_from_another_address(self):
        for name, text in (("site/index.html", '<img src="https://example.com/a.png" alt="">'),
                           ("site/index.html", '<img src="//example.com/a.png" alt="">'),
                           ("site/index.html", '<link rel="preload" href="https://example.com/a.css">'),
                           ("site/index.html", '<script src="https://example.com/a.js"></script>'),
                           ("site/index.html", '<img src="data:image/png;base64,AA" alt="">'),
                           ("site/index.html", '<img src="/missing.png" alt="">'),
                           ("site/style.css", 'p{background:url("https://example.com/a.png")}'),
                           ("site/noscript.css", '@import "https://example.com/a.css";')):
            with self.subTest(text):
                self.setUp()
                self.add(name, text)
                self.refuses("loads something that isn't a file of this site")

    def test_it_refuses_a_script_that_names_an_address(self):
        self.add("site/site.js", "fetch('https://example.com')")
        self.refuses("the script names an address")

    def test_it_refuses_what_the_policy_would_block(self):
        for text in ('<p style="color:red">x</p>', '<p onclick="x()">x</p>', "<style>p{}</style>", '<iframe title="x"></iframe>',
                     "<form></form>"):
            with self.subTest(text):
                self.setUp()
                self.add("site/index.html", text)
                self.refuses("the policy forbids|the page can't have")

    def test_it_refuses_dead_links_a_second_h1_and_a_bare_email_address(self):
        for text, why in (('<a href="/nowhere">x</a>', "leads nowhere"), ('<a href="/#nowhere">x</a>', "leads nowhere"),
                          ("<h1>x</h1>", "one h1"), ("<p>a@example.com</p>", "outside email_off")):
            with self.subTest(text):
                self.setUp()
                self.add("site/index.html", text)
                self.refuses(why)

    def test_it_refuses_a_heavy_page(self):
        (self.root / "site/static/light-touch.webp").write_bytes(bytes(build.MOST_BYTES))
        self.refuses("over 300000")

    def test_it_refuses_files_that_are_not_on_its_list(self):
        """Cloudflare would obey the first two, and publish the others."""
        for name in ("_redirects", "_worker.js", "_routes.json", "notes.txt", "functions/a.js"):
            with self.subTest(name):
                self.setUp()
                path = self.root / "site/static" / name
                path.parent.mkdir(exist_ok=True)
                path.write_text("x", encoding="utf-8")
                self.refuses(f"site/static holds {name.split('/')[0]}")

    def test_it_refuses_a_missing_file(self):
        (self.root / "site/static/social.png").unlink()
        self.refuses("site/static has no social.png")

    def test_the_font_brings_its_licence(self):
        self.build()
        licence = (self.out / "gabarito-OFL.txt").read_text(encoding="utf-8")
        self.assertEqual(licence, (ROOT / "agent/src/App/Fonts/Gabarito-OFL.txt").read_text(encoding="utf-8"))


class PreviewCase(SiteCase):
    def test_it_answers_like_the_host(self):
        self.build()
        running = build.server(self.out, 0)
        self.addCleanup(running.server_close)
        threading.Thread(target=running.serve_forever, daemon=True).start()
        self.addCleanup(running.shutdown)
        for path, status, words in (("/", 200, "Your iPad as a pen tablet"), ("/privacy", 200, "<h1>Privacy</h1>"),
                                    ("/support", 200, "<h1>Support</h1>"), ("/no/such/page", 404, "Nothing is drawn here"),
                                    ("/_headers", 404, "Nothing is drawn here")):
            with self.subTest(path):
                asked = http.client.HTTPConnection("127.0.0.1", running.server_port, timeout=5)
                asked.request("GET", path)
                answer = asked.getresponse()
                self.assertEqual(answer.status, status)
                self.assertIn(words, answer.read().decode("utf-8"))
                self.assertIn("script-src 'sha256-", answer.getheader("Content-Security-Policy"))
                self.assertEqual(answer.getheader("X-Content-Type-Options"), "nosniff")
                self.assertEqual(answer.getheader("Referrer-Policy"), "no-referrer")
                self.assertEqual(answer.getheader("Strict-Transport-Security"), "max-age=31536000")
                self.assertIn("camera=()", answer.getheader("Permissions-Policy"))
                self.assertIn("no-transform", answer.getheader("Cache-Control"))
                asked.close()


if __name__ == "__main__":
    unittest.main()
