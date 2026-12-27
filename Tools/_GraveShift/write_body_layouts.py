#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Writes the lists of limbs and organs for official's way of storing bodies from the body prototypes ("type: body").

    python3 Tools/_GraveShift/write_body_layouts.py                      write Resources/Prototypes/_GraveShift/Body/body_layouts.yml
    python3 Tools/_GraveShift/write_body_layouts.py --check              change nothing, fail if a list is missing or differs
    python3 Tools/_GraveShift/write_body_layouts.py --initial-body FILE  also write the lists as entities with official's InitialBody
                                                                         component, with the later organs. For the switch.

Run it after a change to a body prototype or to the slots of a limb, for example after a merge from Goob. Only lists that differ
are written again; the others keep their comments. A list without a body prototype is named, but never removed. The test
BodyLayoutListTest compares the lists with the bodies in the game.
"""

import argparse
import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
PROTOTYPES = ROOT / "Resources" / "Prototypes"
PARTIAL = PROTOTYPES / "_GraveShift/Partial"
TARGET = PROTOTYPES / "_GraveShift" / "Body" / "body_layouts.yml"
HEADER = """\
# SPDX-License-Identifier: AGPL-3.0-or-later
# The limbs and organs of every body for official's way of storing them. Nothing uses them yet, see Docs/Designs/body-system-port.md.
# Written by Tools/_GraveShift/write_body_layouts.py from the body prototypes. Run it again when a body changes.
# "laterOrgans" don't exist in today's bodies. They come with the switch.
"""

LIMB_CATEGORIES = {"Chest": "Torso"}  # The others have the name of the part type.
UNSPLIT_LIMBS = {"Arm": "Arms", "Hand": "Hands", "Leg": "Legs", "Foot": "Feet"}  # Those without a left or right side.
# Where a body has two of these, the one in this limb keeps the plain name.
USUAL_PLACE = {"Brain": "Head", "Stomach": "Groin", "Liver": "Groin", "Kidneys": "Groin"}

# Ears and an appendix, for the bodies that official gives them to. The species' own ones come with official's files.
LATER_BODIES = {"Human", "Dwarf", "Gingerbread", "Arachnid", "Moth", "Reptilian", "Vox", "Vulpkanin"}
LATER_ORGANS = {"Head": {"Ears": "OrganHumanEars"}, "Groin": {"Appendix": "OrganHumanAppendix"}}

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


def entries_of(text, kinds):
    """The lines of each prototype of these kinds in a file."""
    result = []
    for line in text.splitlines():
        if line.startswith("- "):
            match = re.match(r"- type: (\w+)", line)
            result.append([line] if match and match.group(1) in kinds else None)
        elif result and result[-1] is not None:
            result[-1].append(line)
    return [entry for entry in result if entry]


# The game's data


class Limbs:
    """What the limb prototypes say about themselves, with what they take from their parents."""

    def __init__(self):
        self.lines = {}
        self.known = {}

    def add(self, lines):
        for line in lines:
            if line.startswith("  id:"):
                id_ = read_pair(without_comment(line))[1]
                if isinstance(id_, str) and id_:
                    self.lines[id_] = lines

    def read(self, id_):
        """The parents and the BodyPart component of an entity."""
        if id_ in self.known:
            return self.known[id_]
        parents, fields = [], {}
        lines = clean(self.lines.get(id_, []))
        for number, line in enumerate(lines):
            is_part = re.match(r"\s+- type: BodyPart$", line)
            if not is_part and not line.startswith("  parent:"):
                continue
            end = number + 1
            while end < len(lines) and (
                    indent_of(lines[end]) > indent_of(line) or not is_part and re.match(r"  - \S+$", lines[end])):
                end += 1
            if is_part:
                fields = read_block(lines[number + 1:end]) or {}
            else:
                parents = read_block(lines[number:end])["parent"]
        self.known[id_] = [parents] if isinstance(parents, str) else parents, fields
        return self.known[id_]

    def field(self, id_, name):
        """The entity's own value, or that of the first parent that has one."""
        parents, fields = self.read(id_)
        if name in fields:
            return fields[name]
        return next((value for value in (self.field(parent, name) for parent in parents) if value is not None), None)


def read_game():
    bodies, limbs = {}, Limbs()
    for path in sorted(PROTOTYPES.rglob("*.yml")):
        if PARTIAL in path.parents:  # Additions to other prototypes, not whole ones. The game test would notice a difference.
            continue
        text = path.read_text(encoding="utf-8-sig")
        try:
            for lines in entries_of(text, {"body", "entity"}):
                if lines[0].startswith("- type: body"):
                    body = read_block(clean(lines))[0]
                    bodies[body["id"]] = body
                else:
                    limbs.add(lines)
        except CannotRead as error:
            raise SystemExit(f"{path.relative_to(ROOT)}: can't read {error}") from error
    return bodies, limbs


# Making the lists


def side_of(slot):
    word = slot.split(" ")[0].capitalize()
    return word if word in ("Left", "Right") else "None"


def limb_category(kind, side):
    return LIMB_CATEGORIES.get(kind, kind if side != "None" or kind not in UNSPLIT_LIMBS else UNSPLIT_LIMBS[kind]) + side.replace("None", "")


def organ_category(slot):
    return "".join(word[:1].upper() + word[1:] for word in slot.split("_"))


def free_name(name, taken):
    number = 2
    while name in taken:
        name = f"{re.sub('[0-9]+$', '', name)}{number}"
        number += 1
    return name


def make_layout(body, limbs):
    slots = {name: slot or {} for name, slot in body["slots"].items()}
    # A connection on one limb also counts for the other, after the other's own ones.
    links = {name: list(dict.fromkeys(slot.get("connections") or [])) for name, slot in slots.items()}
    for name in slots:
        for other in list(links[name]):
            if name not in links[other]:
                links[other].append(name)

    # The game goes outwards from the root, one ring after the other.
    order, parents = [body["root"]], {body["root"]: None}
    for name in order:
        for other in links[name]:
            if other not in parents:
                parents[other] = name
                order.append(other)

    categories = {}
    for name in order:
        part = slots[name]["part"]
        kind = limbs.field(part, "partType")
        if not kind:
            raise SystemExit(f"{body['id']}: {part} doesn't say what kind of limb it is.")
        category = limb_category(kind, limbs.field(part, "symmetry") or "None")
        categories[name] = free_name(category, categories.values())

    organ_names, taken = {}, set(categories.values())
    places = [(name, slot) for name in order for slot in slots[name].get("organs") or {}]
    places.sort(key=lambda place: USUAL_PLACE.get(organ_category(place[1])) != categories[place[0]])
    for place in places:
        organ_names[place] = free_name(organ_category(place[1]), taken)
        taken.add(organ_names[place])

    layout = {"type": "bodyLayout", "id": body["id"], "root": categories[body["root"]], "organs": {}, "relationships": {}, "slots": {}}
    for name in order:
        category, part = categories[name], slots[name]["part"]
        organs = slots[name].get("organs") or {}
        layout["organs"][category] = part
        for slot, organ in organs.items():
            layout["organs"][organ_names[name, slot]] = organ

        limb_slots = {}
        for slot, value in (limbs.field(part, "children") or {}).items():
            side = value.get("symmetry", side_of(slot))
            limb_slots[slot] = {"category": limb_category(value["type"], side), "type": value["type"], "side": side}
        children = [other for other in links[name] if parents[other] == name]
        for other in children:
            child = slots[other]["part"]
            limb_slots[other] = {
                "category": categories[other],
                "type": limbs.field(child, "partType"),
                "side": limbs.field(child, "symmetry") or "None",
            }
        organ_slots = {slot: organ_category(slot) for slot in limbs.field(part, "organs") or {}}
        organ_slots.update((slot, organ_names[name, slot]) for slot in organs)

        related = [slot["category"] for slot_name, slot in limb_slots.items() if slot_name in children]
        related += [value for slot, value in organ_slots.items() if slot in organs]
        if related:
            layout["relationships"][category] = related
        for slot in limb_slots.values():
            if slot["side"] == "None":
                del slot["side"]
        held = {key: value for key, value in (("limbs", limb_slots), ("organs", organ_slots)) if value}
        if held:
            layout["slots"][category] = held

    if body["id"] in LATER_BODIES:
        layout["laterOrgans"] = {limb: dict(organs) for limb, organs in LATER_ORGANS.items()}
        assert all(limb in layout["organs"] for limb in LATER_ORGANS), body["id"]
    return {key: value for key, value in layout.items() if value}


# Writing


def write(value, level=0):
    """Texts, lists and the innermost dictionaries take one line."""
    pad = "  " * level
    lines = []
    for key, inner in value.items():
        if isinstance(inner, dict) and (level < 2 or any(isinstance(x, dict) for x in inner.values())):
            lines += [f"{pad}{key}:"] + write(inner, level + 1)
        else:
            lines.append(f"{pad}{key}: {flow(inner)}")
    return lines


def flow(value):
    if isinstance(value, dict):
        return "{ " + ", ".join(f"{key}: {flow(inner)}" for key, inner in value.items()) + " }"
    if isinstance(value, list):
        return "[ " + ", ".join(value) + " ]"
    return value


def as_entry(value):
    first, *others = write(value)
    return "\n".join([f"- {first}"] + [f"  {line}" for line in others]) + "\n"


def initial_body(layout):
    """The list with the later organs, as an entity that mobs can take as a parent."""
    organs, related = dict(layout["organs"]), {limb: list(names) for limb, names in layout.get("relationships", {}).items()}
    for limb, later in layout.get("laterOrgans", {}).items():
        organs.update(later)
        related.setdefault(limb, []).extend(later)
    lines = write({"organs": organs, **({"relationships": related} if related else {})})
    return f"- type: entity\n  abstract: true\n  id: InitialBody{layout['id']}\n  components:\n  - type: InitialBody\n" \
        + "".join(f"    {line}\n" for line in lines)


def split_file(text):
    """The text before the first entry, and each entry with its ID. Comments behind an entry stay with it."""
    parts = re.split(r"(?m)^(?=- type: )", text)
    return parts[0], [(read_block(clean(part.splitlines()))[0], part) for part in parts[1:]]


def replace_entry(old, new):
    """Keeps the comments and blank lines behind the entry, which may belong to the next one."""
    lines = old.splitlines(keepends=True)
    end = max(i for i, line in enumerate(lines) if without_comment(line).strip()) + 1
    return new + "".join(lines[end:])


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--check", action="store_true")
    parser.add_argument("--initial-body", type=Path, metavar="FILE")
    args = parser.parse_args()
    if args.check and args.initial_body:
        parser.error("--check writes nothing, so it can't be used with --initial-body.")

    bodies, limbs = read_game()
    layouts = {id_: make_layout(body, limbs) for id_, body in bodies.items()}
    head, entries = split_file(TARGET.read_text(encoding="utf-8")) if TARGET.exists() else (HEADER + "\n", [])

    known, result, changed, left = set(), [], [], []
    for old, text in entries:
        id_ = old["id"]
        known.add(id_)
        if id_ not in layouts:
            left.append(id_)
            print(f"No body prototype any more: {id_}")
        elif json.dumps(old) != json.dumps(layouts[id_]):
            changed.append(id_)
            text = replace_entry(text, as_entry(layouts[id_]))
        result.append(text)
    for id_ in layouts:
        if id_ not in known:
            changed.append(id_)
            if result:
                result[-1] = result[-1].rstrip("\n") + "\n\n"
            result.append(as_entry(layouts[id_]))

    print(f"{len(bodies)} body prototypes, {len(changed)} lists to write{': ' if changed else ''}{', '.join(changed)}")
    if args.check:
        return 1 if changed or left else 0
    if changed:
        TARGET.write_text(head + "".join(result), encoding="utf-8", newline="\n")
    if args.initial_body:
        lists = [layout for layout, _ in split_file(TARGET.read_text(encoding="utf-8"))[1]]
        args.initial_body.write_text(
            "# SPDX-License-Identifier: AGPL-3.0-or-later\n\n" + "\n".join(map(initial_body, lists)), encoding="utf-8", newline="\n")
    return 0


if __name__ == "__main__":
    sys.exit(main())
