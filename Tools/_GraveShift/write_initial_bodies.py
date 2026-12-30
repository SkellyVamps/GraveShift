#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Writes official's InitialBody component for every body from the lists in body_layouts.yml ("type: bodyLayout").

    python3 Tools/_GraveShift/write_initial_bodies.py          write Resources/Prototypes/_GraveShift/Body/initial_bodies.yml
    python3 Tools/_GraveShift/write_initial_bodies.py --check  change nothing, fail if the file differs from the lists

The lists are the source: change a body there and run this. A mob gets the body with the ID X by taking InitialBodyX as its
first parent. The test BodyLayoutListTest fails when the two files drift apart, and compares both with the bodies in the game.

Goob keeps its bodies as "type: body", a kind that we no longer have. After a merge, carry a change to one of those over to the
list by hand.
"""

import argparse
import re
import sys
from pathlib import Path

FOLDER = Path(__file__).resolve().parents[2] / "Resources" / "Prototypes" / "_GraveShift" / "Body"
SOURCE = FOLDER / "body_layouts.yml"
TARGET = FOLDER / "initial_bodies.yml"
HEADER = """\
# SPDX-License-Identifier: AGPL-3.0-or-later
# Written by Tools/_GraveShift/write_initial_bodies.py from body_layouts.yml. Don't change it by hand.
# A mob gets one of these bodies by taking the entity as its first parent.
"""

KEY = re.compile(r"""^("[^"]*"|'[^']*'|[^\s"'\[{][^:]*?)\s*:(?:\s+(.*))?$""")


class CannotRead(Exception):
    pass


# Reading the part of YAML that bodies and limbs use


def without_comment(line):
    quote = None
    for i, char in enumerate(line):
        if quote:
            quote = None if char == quote else quote
        elif char in "\"'" and (i == 0 or line[i - 1] in " [{,"):
            quote = char
        elif char == "#" and (i == 0 or line[i - 1] in " \t"):
            return line[:i].rstrip()
    return line.rstrip()


def clean(lines):
    """The lines without comments and empty ones."""
    return [line for line in map(without_comment, lines) if line.strip()]


def indent_of(line):
    return len(line) - len(line.lstrip(" "))


def read_value(text):
    text = re.sub(r"^!\S+\s*", "", text.strip())
    if text and text[0] in "[{":
        if text[-1] != {"[": "]", "{": "}"}[text[0]]:
            raise CannotRead(f"a list over several lines: {text}")
        parts, depth, start = [], 0, 1
        for i, char in enumerate(text[1:-1], 1):
            depth += (char in "[{") - (char in "]}")
            if char == "," and depth == 0:
                parts.append(text[start:i])
                start = i + 1
        parts = [part for part in parts + [text[start:-1]] if part.strip()]
        return [read_value(part) for part in parts] if text[0] == "[" else dict(read_pair(part) for part in parts)
    return text[1:-1] if len(text) > 1 and text[0] == text[-1] and text[0] in "\"'" else text


def read_pair(text):
    match = KEY.match(text.strip())
    if not match:
        raise CannotRead(text.strip())
    return read_value(match.group(1)), read_value(match.group(2) or "")


def read_block(lines):
    """Reads lines that were cleaned into dictionaries, lists and texts."""
    if not lines:
        return ""
    level = indent_of(lines[0])
    is_list = lines[0].lstrip().startswith("- ")
    items = []
    for line in lines:
        starts = indent_of(line) == level and line.lstrip().startswith("- ") == is_list
        if starts:
            items.append([line])
        elif indent_of(line) < level:
            raise CannotRead(line.strip())
        else:
            items[-1].append(line)
    if is_list:
        result = []
        for item in items:
            first = " " * (level + 2) + item[0].lstrip()[2:].lstrip()
            simple = len(item) == 1 and not KEY.match(first.strip())
            result.append(read_value(first) if simple else read_block([first] + item[1:]))
        return result
    result = {}
    for item in items:
        key, value = read_pair(item[0])
        if key in result:
            raise CannotRead(f"{key} is there twice")
        result[key] = read_block(item[1:]) if len(item) > 1 else value
    return result


# Writing


def write_entry(layout):
    lines = [
        "- type: entity",
        "  abstract: true",
        f"  id: InitialBody{layout['id']}",
        "  components:",
        "  - type: Body",
        "  - type: SurgicalBody",
        f"    layout: {layout['id']}",
        "  - type: InitialBody",
        "    organs:",
    ]
    lines += [f"      {category}: {prototype}" for category, prototype in layout["organs"].items()]
    # Never left out: a mob would take over the relationships of another body from its next parent.
    related = layout.get("relationships", {})
    lines.append("    relationships:" if related else "    relationships: {}")
    lines += [f"      {category}: [ {', '.join(children)} ]" for category, children in related.items()]
    return "\n".join(lines) + "\n"


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true")
    args = parser.parse_args()

    try:
        layouts = read_block(clean(SOURCE.read_text(encoding="utf-8").splitlines()))
    except CannotRead as error:
        raise SystemExit(f"{SOURCE.name}: can't read {error}") from error

    text = "\n".join([HEADER] + [write_entry(layout) for layout in layouts])
    same = TARGET.exists() and TARGET.read_text(encoding="utf-8") == text
    print(f"{len(layouts)} bodies, {TARGET.name} {'is up to date' if same else 'differs'}")
    if not same and not args.check:
        TARGET.write_text(text, encoding="utf-8", newline="\n")
    return 1 if args.check and not same else 0


if __name__ == "__main__":
    sys.exit(main())
