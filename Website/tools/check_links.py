#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Looks for links, headings, pictures and other files in the finished website that don't exist.

    python3 Website/tools/check_links.py [folder]

Run it after "npm run build". Needs nothing but Python. The folder is Website/dist if none is given. Reads every page and every
style sheet. Other websites are not asked. Ends with 1 if something leads nowhere.
"""

import argparse
import re
import sys
from collections import Counter, defaultdict
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import unquote, urljoin, urlsplit

SITE = "https://skellyvamps.github.io"
BASE = "/GraveShift/"
MOST = 50  # problems that are listed, so that a missing guidebook doesn't fill the whole log

LINKS = {("a", "href"), ("area", "href"), ("link", "href")}
FILES = {("img", "src"), ("source", "src"), ("script", "src"), ("video", "src"), ("video", "poster"), ("audio", "src"),
         ("iframe", "src"), ("embed", "src"), ("object", "data"), ("image", "href"), ("use", "href")}
PICTURES = {"og:image", "twitter:image"}
CSS_FILE = re.compile(r"""url\(\s*(?:"([^"]*)"|'([^']*)'|([^)"'\s]*))\s*\)""")


def files_in_css(text):
    return ["".join(match) for match in CSS_FILE.findall(re.sub(r"/\*.*?\*/", "", text, flags=re.S))]


class Page(HTMLParser):
    """The names that links can jump to on a page (anchors), and all addresses on it: (kind, address)."""

    def __init__(self, text):
        super().__init__()
        self.anchors = set()
        self.found = []
        self.in_style = False
        self.feed(text)
        self.close()

    def handle_starttag(self, tag, attrs):
        self.in_style = tag == "style"
        attrs = {name: value or "" for name, value in attrs}
        if "id" in attrs:
            self.anchors.add(attrs["id"])
        if tag == "a" and attrs.get("name"):
            self.anchors.add(attrs["name"])
        if tag == "meta" and attrs.get("property", attrs.get("name")) in PICTURES:
            self.found.append(("picture", attrs.get("content", "")))
        for name, value in attrs.items():
            if (tag, name) in LINKS:
                # The "official address" of the 404 page is no page.
                if not (tag == "link" and attrs.get("rel") == "canonical"):
                    self.found.append(("link" if tag != "link" else "file", value))
            elif (tag, name) in FILES:
                self.found.append(("picture" if tag in ("img", "source", "image") else "file", value))
            elif name == "srcset":
                self.found += [("picture", part.split()[0]) for part in value.split(",") if part.strip()]
            elif name == "style":
                self.found += [("picture", address) for address in files_in_css(value)]

    def handle_endtag(self, tag):
        if tag == "style":
            self.in_style = False

    def handle_data(self, data):
        if self.in_style:
            self.found += [("file", address) for address in files_in_css(data)]


class Checker:
    def __init__(self, dist):
        # Compared with this list and not with the disk, because Windows doesn't care about capital letters, but the web does.
        self.files = {path.relative_to(dist).as_posix() for path in dist.rglob("*") if path.is_file()}
        self.folders = {parent.as_posix() for file in self.files for parent in Path(file).parents} - {"."}
        read = {file: (dist / file).read_text(encoding="utf-8") for file in self.files if file.endswith((".html", ".css"))}
        self.pages = {file: Page(text) for file, text in read.items() if file.endswith(".html")}
        self.styles = {file: files_in_css(text) for file, text in read.items() if file.endswith(".css")}
        self.counts = Counter()
        self.problems = defaultdict(set)

    def fault(self, file, kind, address):
        """What is wrong with an address in a file, or None. Addresses of other websites are None too."""
        if not address:
            return "is empty"
        if file == "404.html" and not address.startswith(("/", "#", "data:")) and ":" not in address:
            return "has to begin with / because the 404 page is shown at any address"
        try:
            url = urlsplit(urljoin(SITE + BASE + file.removesuffix("index.html"), address))
        except ValueError:
            return "is not an address"
        if url.scheme not in ("http", "https") or url.netloc != urlsplit(SITE).netloc:
            return None

        self.counts[kind] += 1
        path = unquote(url.path)
        if not path.startswith(BASE):
            return f"has to begin with {BASE}"
        target = path.removeprefix(BASE)
        if target in self.folders:
            return "has to end with /"
        if not target or target.endswith("/"):
            target += "index.html"
        if target not in self.files:
            return "there is no such page or file"
        if url.fragment and target in self.pages:
            self.counts["heading"] += 1
            anchor = unquote(url.fragment)
            if anchor != "top" and anchor not in self.pages[target].anchors:
                return "there is no such heading"
        return None

    def run(self):
        sources = [(file, page.found) for file, page in self.pages.items()]
        sources += [(file, [("file", address) for address in found]) for file, found in self.styles.items()]
        for file, found in sources:
            for kind, address in found:
                if fault := self.fault(file, kind, address):
                    self.problems[f'"{address}": {fault}'].add(file.removesuffix("index.html") or "the front page")
        return self.problems


def main():
    options = argparse.ArgumentParser(description="Looks for links and pictures of the finished website that lead nowhere.")
    options.add_argument("folder", nargs="?", type=Path, default=Path(__file__).resolve().parents[1] / "dist")
    dist = options.parse_args().folder
    if not (dist / "index.html").is_file():
        print(f'There is no website in {dist}. Run "npm run build" first.', file=sys.stderr)
        return 1

    checker = Checker(dist)
    problems = checker.run()
    for problem, where in sorted(problems.items())[:MOST]:
        more = f" and {len(where) - 5} more" if len(where) > 5 else ""
        print(f"{problem}\n    on: {', '.join(sorted(where)[:5])}{more}", file=sys.stderr)
    if len(problems) > MOST:
        print(f"... and {len(problems) - MOST} more", file=sys.stderr)
    counts = checker.counts
    print(f"{len(checker.pages)} pages: {counts['link']} links, {counts['heading']} jumps to a heading, {counts['picture']} pictures "
          f"and {counts['file']} other files checked, {len(problems)} lead nowhere.")
    return 1 if problems else 0


if __name__ == "__main__":
    sys.exit(main())
