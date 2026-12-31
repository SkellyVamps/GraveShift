# SPDX-License-Identifier: AGPL-3.0-or-later
"""Tests of the link checker, with a small made-up website."""

import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from check_links import Checker  # noqa: E402


class LinkTests(unittest.TestCase):
    def problems(self, body, name="index.html"):
        with tempfile.TemporaryDirectory() as folder:
            dist = Path(folder)
            files = {
                "index.html": "<h1 id='_top'>Front</h1>",
                "guide/bar/index.html": "<h2 id='café'>Drinks</h2><p id=a&amp;b>",
                "pictures/Cat.png": "",
                "look.css": "",
                name: body,
            }
            for file, text in files.items():
                (dist / file).parent.mkdir(parents=True, exist_ok=True)
                (dist / file).write_text(text, encoding="utf-8")
            return sorted(Checker(dist).run())

    def assert_good(self, body, name="index.html"):
        self.assertEqual(self.problems(body, name), [])

    def assert_bad(self, body, reason, name="index.html"):
        problems = self.problems(body, name)
        self.assertEqual(len(problems), 1, problems)
        self.assertIn(reason, problems[0])

    def test_good_links(self):
        for address in ("/GraveShift/", "/GraveShift/guide/bar/", "guide/bar/", "/GraveShift/guide/bar/#caf%C3%A9",
                        "/GraveShift/guide/bar/#a&amp;b", "#top", "/GraveShift/pictures/Cat.png",
                        "https://skellyvamps.github.io/GraveShift/guide/bar/"):
            with self.subTest(address):
                self.assert_good(f'<a href="{address}">x</a>')

    def test_other_places_are_not_checked(self):
        self.assert_good('<a href="https://example.com/x">x</a><a href="mailto:x">x</a><img src="data:image/png;base64,AA">')

    def test_comments_and_scripts_hold_no_links(self):
        self.assert_good("<!-- <a href='/x/'>x</a> --><script>const a = '<a href=\"/x/\">';</script>")

    def test_bad_links(self):
        for address, reason in (("/guide/bar/", "has to begin with"), ("/GraveShift/guide/pub/", "no such page"),
                                ("/GraveShift/guide/bar", "end with /"), ("/GraveShift/guide/", "no such page"),
                                ("/GraveShift/guide/bar/#food", "no such heading"), ("#food", "no such heading"), ("", "empty")):
            with self.subTest(address):
                self.assert_bad(f'<a href="{address}">x</a>', reason)

    def test_pictures(self):
        self.assert_bad('<img src="/GraveShift/pictures/dog.png">', "no such page or file")
        self.assert_bad('<img src="/GraveShift/pictures/cat.png">', "no such page or file")
        self.assert_bad('<img srcset="/GraveShift/pictures/Cat.png 1x, /GraveShift/pictures/dog.png 2x">', "dog.png")
        self.assert_bad('<meta property="og:image" content="https://skellyvamps.github.io/GraveShift/dog.png">', "dog.png")
        self.assert_bad('<p style="background: url(/GraveShift/dog.png)">', "dog.png")

    def test_files(self):
        self.assert_good('<link rel="stylesheet" href="/GraveShift/look.css">')
        self.assert_bad('<script src="/GraveShift/look.js"></script>', "look.js")
        self.assert_bad("<style>@font-face { src: url('font.woff2') }</style>", "font.woff2")

    def test_addresses_in_a_style_sheet_start_at_its_folder(self):
        self.assert_good("a { background: url(../pictures/Cat.png) }", "css/a.css")
        self.assert_bad("a { background: url(pictures/Cat.png) }", "no such page or file", "css/a.css")

    def test_page_for_missing_pages_is_shown_anywhere(self):
        self.assert_good('<a href="/GraveShift/guide/bar/">x</a>', "404.html")
        self.assert_bad('<a href="guide/bar/">x</a>', "404 page", "404.html")


if __name__ == "__main__":
    unittest.main()
