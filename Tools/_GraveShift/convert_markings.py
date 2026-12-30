#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Rewrites markings (hair, tails, tattoos and so on) from the old format into official's format.

    python3 Tools/_GraveShift/convert_markings.py            rewrite the files
    python3 Tools/_GraveShift/convert_markings.py --check    change nothing, fail if something is still in the old format

Run it again after a merge that brings markings in the old format, for example from Goob. The YAML linter doesn't notice them,
the test MarkingFilesTest does. Markings that are already in the new format are left alone. The files are edited as text, so comments, licence headers, line ends and order stay.

What changes in a marking:

    speciesRestriction: [Human, SlimePerson]   groupWhitelist: [Human, Slime]
    markingCategory: Hair                      goes, if it is what the body part gives anyway
    followSkinColor: true                      goes, nothing reads it
    layering, colorLinks, shader               "layer", "colorLink" and "shader" of each picture
    coloring: layers:                          "coloring" of each picture

"layer", "colorLink", "markingCategory" and "wagging" are not in official's format.
Everything that is dropped, or can't be converted, is listed at the end.
"""

import argparse
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SPECIES_TO_GROUP = {"SlimePerson": "Slime"}  # The others have a group with the name of the species.
OLD_PICTURE_KEYS = {"sprite", "state"}
KNOWN_KEYS = {
    "type", "id", "bodyPart", "markingCategory", "sexRestriction", "followSkinColor", "forcedColoring", "canBeDisplaced",
    "randomWeight", "wagging", "sprites", "coloring", "groupWhitelist", "speciesRestriction", "layering", "colorLinks", "shader",
}
OLD_KEYS = {"speciesRestriction", "layering", "colorLinks", "shader", "shaders"}

# Must match MarkingCategoriesConversion.FromHumanoidVisualLayers. Body parts that aren't listed give Overlay.
SAME_NAME = {
    "Special", "Face", "Hair", "FacialHair", "Head", "HeadTop", "HeadSide", "Snout", "Chest", "UndergarmentTop",
    "UndergarmentBottom", "Groin", "Wings", "Tail",
}
SIDES = {"RArm": "RightArm", "LArm": "LeftArm", "RHand": "RightHand", "LHand": "LeftHand",
         "RLeg": "RightLeg", "LLeg": "LeftLeg", "RFoot": "RightFoot", "LFoot": "LeftFoot"}

OUR_PICTURE_KEYS = {"layer", "colorLink"}  # The old format never had these with a picture.

KEY = re.compile(r"""^(\s*)((?:- )?\s*)("[^"]*"|'[^']*'|[^\s#:'"!][^:#]*?)\s*:(?=\s|$)[ \t]*(.*)$""")


class CannotConvert(Exception):
    pass


def category_of(body_part):
    return body_part if body_part in SAME_NAME else SIDES.get(body_part, "Overlay")


def split_comment(text):
    """Splits "value  # comment" into the value and the comment with the blanks before it."""
    match = re.match(r"""^((?:"[^"]*"|'[^']*'|[^#"']|(?<!\s)[#"'])*?)(\s*(?:(?<=\s)|^)#.*)?$""", text)
    if not match:
        raise CannotConvert(f"can't read: {text}")
    return match.group(1).rstrip(), match.group(2) or ""


def unquote(text):
    return text[1:-1] if len(text) > 1 and text[0] == text[-1] and text[0] in "'\"" else text


def indent_of(line):
    return len(line) - len(line.lstrip(" "))


def is_filler(line):
    return not line.strip() or line.lstrip().startswith("#")


class Entry:
    """A key with its value and all the lines that belong to it."""

    def __init__(self, line):
        match = KEY.match(line)
        if not match:
            raise CannotConvert(f"can't read: {line.strip()}")
        self.indent = len(match.group(1)) + len(match.group(2))
        self.key = unquote(match.group(3))
        self.value, self.comment = split_comment(match.group(4))
        if self.comment:
            self.comment = " " + self.comment.strip()
        self.lines = [line]
        self.before = []

    @property
    def body(self):
        return self.lines[1:]

    def before_at(self, offset):
        """The comments in front of the entry, for a new place."""
        return [" " * offset + line.lstrip(" ") for line in self.before if line.strip()]


def read_map(lines, indent=None):
    """Splits a block into its keys. Comments in front of a key belong to that key."""
    result, before = [], []
    for line in lines:
        if is_filler(line):
            before.append(line)
            continue
        level = indent_of(line)
        if indent is None:
            indent = level
        if level < indent:
            raise CannotConvert(f"unexpected indentation: {line.strip()}")
        if level == indent and not (result and line.lstrip().startswith(("- ", "!"))):
            entry = Entry(line)
            entry.before = before
            result.append(entry)
        else:
            result[-1].lines += before + [line]
        before = []
    if before:
        if not result:
            raise CannotConvert("a block that holds only comments")
        result[-1].lines += before
    return result


def split_list(lines):
    """Splits the lines of "sprites:" into its items."""
    items, before, indent = [], [], None
    for line in lines:
        if is_filler(line):
            before.append(line)
            continue
        if indent is None:
            indent = indent_of(line)
        if indent_of(line) == indent:
            if not line.lstrip().startswith("- "):
                raise CannotConvert(f"not a list of pictures: {line.strip()}")
            items.append([])
        items[-1] += before + [line]
        before = []
    return items, before


class Converter:
    def __init__(self):
        self.markings = self.changed = 0
        self.notes = []

    def convert(self, lines, where):
        """Takes the lines of one marking without trailing blanks and comments. Returns the new lines."""
        self.markings += 1
        entries = read_map(["  " + lines[0][2:]] + lines[1:], 2)
        keys = {}
        for entry in entries:
            if entry.key in keys:
                raise CannotConvert(f"{entry.key} is there twice")
            keys[entry.key] = entry

        name = keys["id"].value if "id" in keys else "?"
        where = f"{where}: {name}"
        for key in keys.keys() - KNOWN_KEYS:
            self.notes.append(f"NOT CONVERTED, unknown field: {where}: {key}")

        coloring = read_map(keys["coloring"].body) if "coloring" in keys else []
        old_colors = next((entry for entry in coloring if entry.key == "layers"), None)
        body_part = keys["bodyPart"].value if "bodyPart" in keys else None
        category = keys.get("markingCategory")
        spare_category = category is not None and category.value == category_of(body_part)
        old = bool(OLD_KEYS & keys.keys()) or old_colors is not None
        if not old and not spare_category and "followSkinColor" not in keys:
            return lines
        if "shaders" in keys:
            raise CannotConvert("shaders")
        if "groupWhitelist" in keys and "speciesRestriction" in keys:
            raise CannotConvert("groupWhitelist and speciesRestriction, sort it out by hand")

        moved = self.read_moved(keys, old_colors)
        pictures = self.convert_pictures(keys, moved, body_part, old, where)

        result = []
        for entry in entries:
            new = entry.lines
            if entry.key == "speciesRestriction":
                new = [self.groups(entry)]
            elif entry.key == "markingCategory" and spare_category:
                new = []
                if entry.comment:
                    self.notes.append(f"comment dropped: {where}: markingCategory{entry.comment}")
            elif entry.key in ("layering", "colorLinks", "shader", "followSkinColor"):
                new = []
            elif entry.key == "sprites":
                # A comment behind "layering:" and the like speaks about all of it, for example "imp edit start".
                loose = [keys[key].comment for key in ("layering", "colorLinks") if key in keys and keys[key].comment]
                new = [entry.lines[0] + "".join(loose)] + pictures if loose else [entry.lines[0]] + pictures
            elif entry.key == "coloring" and old_colors is not None:
                rest = [line for other in coloring if other is not old_colors for line in other.before + other.lines]
                new = [entry.lines[0]] + old_colors.before + rest if rest else old_colors.before
                if not rest and entry.comment:
                    self.notes.append(f"comment dropped: {where}: {entry.lines[0].strip()}")
            result += entry.before + new

        result[0] = "- " + result[0][2:]
        self.changed += result != lines
        return result

    @staticmethod
    def groups(entry):
        line = entry.lines[0]
        if len(entry.lines) > 1 or not re.fullmatch(r"\[.*\]", entry.value):
            raise CannotConvert("speciesRestriction isn't a list on one line")
        old = re.sub(r"[^\s,\[\]]+", lambda match: SPECIES_TO_GROUP.get(match.group(), match.group()), entry.value)
        return line.replace("speciesRestriction", "groupWhitelist", 1).replace(entry.value, old, 1)

    @staticmethod
    def read_moved(keys, old_colors):
        """What the marking says about single pictures: field > picture > entry."""
        moved = {"layer": {}, "colorLink": {}, "coloring": {}}
        for field, block in (("layer", keys.get("layering")), ("colorLink", keys.get("colorLinks")), ("coloring", old_colors)):
            if block is None:
                continue
            if block.value:
                raise CannotConvert(f"{block.key} is on one line")
            for entry in read_map(block.body):
                if entry.key in moved[field]:
                    raise CannotConvert(f"{block.key} names {entry.key} twice")
                moved[field][entry.key] = entry
        return moved

    def convert_pictures(self, keys, moved, body_part, old, where):
        if "sprites" not in keys:
            raise CannotConvert("no pictures")
        items, tail = split_list(keys["sprites"].body)
        pictures = []
        for item in items:
            indent = indent_of(next(line for line in item if not is_filler(line)))
            start = next(i for i, line in enumerate(item) if not is_filler(line))
            offset = len(item[start]) - len(item[start][indent + 1:].lstrip())  # where the keys stand
            fields = read_map([" " * offset + item[start][offset:]] + item[start + 1:], offset)
            pictures.append((item[:start], fields, item[start][:offset], offset))

        states = [next((unquote(f.value) for f in fields if f.key == "state"), None) for _, fields, _, _ in pictures]
        if None in states or len(set(states)) != len(states):
            raise CannotConvert("a picture without a state, or the same state twice")

        links = {child: unquote(entry.value) for child, entry in moved["colorLink"].items()}
        for child, parent in links.items():
            if parent in links and child in states:
                raise CannotConvert(f"the colour of {child} is linked over several steps")

        for field, entries in moved.items():
            for state, entry in entries.items():
                if state not in states:
                    self.notes.append(f"dropped, had no effect, no such picture: {where}: {field} of {state}")
                    if entry.comment or any(line.strip() for line in entry.before):
                        self.notes.append(f"comment dropped: {where}: {field} of {state}{entry.comment}")

        result = []
        for (before, fields, dash, offset), state in zip(pictures, states):
            space = " " * offset
            new = []
            for field in fields:
                lines = field.lines
                if old and field.key not in OLD_PICTURE_KEYS and ("speciesRestriction" not in keys or field.key in OUR_PICTURE_KEYS):
                    raise CannotConvert("a mixture of the old and the new format, sort it out by hand")
                if old and field.key not in OLD_PICTURE_KEYS:
                    # The old code didn't know these fields. Nothing may change, so they stay without effect.
                    lines = [f"{space}# GraveShift: had no effect in the old format"] + [f"{space}# {line[offset:]}" for line in lines]
                    self.notes.append(f"switched off, had no effect: {where}: {field.key} of {state}")
                new += field.before + lines

            if entry := moved["layer"].get(state):
                new += entry.before_at(offset)
                if entry.value != body_part:
                    new.append(f"{space}layer: {entry.value}{entry.comment}")
                elif entry.comment:
                    self.notes.append(f"comment dropped: {where}: layer of {state}{entry.comment}")
            if entry := moved["colorLink"].get(state):
                new += entry.before_at(offset)
                if links[state] in states:
                    new.append(f"{space}colorLink: {entry.value}{entry.comment}")
                else:
                    raise CannotConvert(f"the colour of {state} is linked to a missing picture")
            if entry := moved["coloring"].get(state):
                new += entry.before_at(offset)
                new.append(f"{space}coloring:{entry.comment}")
                shift = offset + 2 - indent_of(next(line for line in entry.body if not is_filler(line)))
                new += [line if not line.strip() else " " * (indent_of(line) + shift) + line.lstrip(" ") for line in entry.body]
            if shader := keys.get("shader"):
                new.append(f"{space}shader: {shader.value}{shader.comment}")

            # A comment that marks the end of an edit stays at the end.
            last = sum(len(field.before) + len(field.lines) for field in fields) - 1
            comment = fields[-1].comment
            if old and len(new) > last + 1 and re.search(r"\bend\b", comment, re.IGNORECASE):
                new[last] = new[last][:new[last].index(comment.strip())].rstrip()
                new[-1] += comment

            result += before + [dash + new[0][offset:]] + new[1:]
        return result + tail


def convert_file(path, converter):
    raw = path.read_bytes().decode("utf-8")
    if "type: marking" not in raw:
        return raw, raw
    ending = "\r\n" if "\r\n" in raw else "\n"
    lines = raw.split(ending)
    where = path.relative_to(ROOT).as_posix()

    result, position = [], 0
    while position < len(lines):
        if not re.match(r"^\ufeff?- type: marking\s*(#.*)?$", lines[position]):
            result.append(lines[position])
            position += 1
            continue
        end = position + 1
        while end < len(lines) and (is_filler(lines[end]) or lines[end].startswith(" ")):
            end += 1
        while is_filler(lines[end - 1]):
            end -= 1
        block = lines[position:end]
        try:
            mark = "\ufeff" if block[0].startswith("\ufeff") else ""
            new = converter.convert([block[0][len(mark):]] + block[1:], where)
            result += [mark + new[0]] + new[1:]
        except CannotConvert as problem:
            converter.notes.append(f"NOT CONVERTED: {where}:{position + 1}: {problem}")
            result += block
        position = end
    return raw, ending.join(result)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true", help="change nothing, fail if something is still in the old format")
    arguments = parser.parse_args()

    converter = Converter()
    files = 0
    for path in sorted((ROOT / "Resources" / "Prototypes").rglob("*.yml")):
        old, new = convert_file(path, converter)
        if old != new:
            files += 1
            if not arguments.check:
                path.write_bytes(new.encode("utf-8"))

    for note in converter.notes:
        print(note)
    print(f"{converter.markings} markings read, {converter.changed} in the old format, in {files} files.")
    failed = any(note.startswith("NOT CONVERTED") for note in converter.notes)
    return 1 if failed or arguments.check and files else 0


if __name__ == "__main__":
    sys.exit(main())
