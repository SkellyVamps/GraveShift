#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Makes the guidebook and reference pages of the website from the files of the game.

    python3 Website/tools/build_content.py [--strict] [--verbose]

Needs PyYAML and Pillow. Deletes and writes again: guide and reference in src/content/docs, public/generated/sprites, and
sidebar.json, reference-sidebar.json, entries.json, job-tables.json and sprite-credits.json in src/generated. With --strict it fails if the
game's files have an error, like a picture of a thing that doesn't exist.
"""

import argparse
import json
import shutil
import sys
import time
from collections import Counter
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))

from gs_guide import SPRITE_FOLDER, Guide  # noqa: E402
from gs_reference import write_reference  # noqa: E402

WEBSITE = Path(__file__).resolve().parents[1]


def emptied(folder):
    shutil.rmtree(folder, ignore_errors=True)
    folder.mkdir(parents=True)
    return folder


def write_json(name, data):
    path = WEBSITE / "src/generated" / name
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")


def main():
    options = argparse.ArgumentParser(description="Makes the guidebook and reference pages of the website.")
    options.add_argument("--strict", action="store_true", help="fail if anything in the guidebook is wrong")
    options.add_argument("--verbose", action="store_true", help="list warnings, missing pictures and what was left out too")
    options = options.parse_args()
    start = time.monotonic()

    pages = emptied(WEBSITE / "src/content/docs/guide")
    guide = Guide(WEBSITE.parent, emptied(WEBSITE / "public" / SPRITE_FOLDER))
    if not (WEBSITE.parent / "RobustToolbox/Resources/Locale").is_dir():
        guide.report("error", "The engine is missing, so the names of the keys would be wrong. Get it with: "
                              "git submodule update --init RobustToolbox")
    texts = guide.render()
    for slug, text in texts.items():
        (pages / f"{slug}.md").write_text(text, encoding="utf-8", newline="\n")
    write_json("sidebar.json", guide.sidebar())
    write_json("entries.json", {ident: {"slug": page.slug, "title": page.title} for ident, page in guide.pages.items()})

    emptied(WEBSITE / "src/content/docs/reference")
    reference = write_reference(guide, WEBSITE, guide.report)
    # Last, because the reference pages have pictures too.
    credits = guide.sprites.credits()
    write_json("sprite-credits.json", credits)

    kinds = Counter(kind for kind, _, _ in guide.problems)
    print(f"{len(texts) + len(reference)} pages, {len(credits)} pictures, {len(guide.sprites.failed)} things without a picture, "
          f"{kinds['error']} errors, {kinds['warning']} warnings, {time.monotonic() - start:.1f} s")
    for kind, entry, text in guide.problems:
        if kind == "error" or options.verbose:
            print(f"{kind}: {entry}: {text}" if entry else f"{kind}: {text}")
    if options.verbose:
        for name, reason in sorted(guide.sprites.failed.items()):
            print(f"no picture: {name}: {reason}")
        print("tags:", ", ".join(f"{name} {count}" for name, count in sorted(guide.controls.counts.items())))
    return 1 if options.strict and kinds["error"] else 0


if __name__ == "__main__":
    sys.exit(main())
