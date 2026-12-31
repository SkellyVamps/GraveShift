# SPDX-License-Identifier: AGPL-3.0-or-later
"""Reads the game's texts (Fluent files, Resources/Locale/en-US) and the names of entities.

    texts = Locale.from_repo(repo)
    texts.get("guide-entry-jobs")                       # the text, or the id itself if there is none
    texts.get("guidebook-plant-growth-stage", stage=1)
    texts.entity(protos, "Crowbar").name                # also .desc
"""

import re
from collections import namedtuple
from decimal import ROUND_HALF_UP, Decimal
from pathlib import Path

ENTRY = re.compile(r"^(-?[A-Za-z][\w-]*)[ \t]*=[ \t]?(.*)$")
ATTRIBUTE = re.compile(r"^[ \t]+\.([A-Za-z][\w-]*)[ \t]*=[ \t]?(.*)$")
NAME = re.compile(r"[A-Za-z][\w-]*")
NUMBER = re.compile(r"-?\d+(?:\.\d+)?")

EntityText = namedtuple("EntityText", "name desc")


class LocaleError(Exception):
    pass


# Reading patterns. A pattern is a list of strings and of expressions, and an expression is a tuple that starts with
# what it is: text, number, var, message, term, call or select.


class _Reader:
    def __init__(self, text):
        self.text = text
        self.at = 0

    def fail(self, what):
        raise LocaleError(f"{what} at {self.text[self.at:self.at + 30]!r}")

    def peek(self):
        return self.text[self.at:self.at + 1]

    def space(self):
        while self.peek() and self.peek() in " \t\r\n":
            self.at += 1

    def take(self, char):
        if self.peek() != char:
            self.fail(f"expected {char!r}")
        self.at += 1

    def match(self, regex):
        found = regex.match(self.text, self.at)
        if found:
            self.at = found.end()
            return found.group(0)
        return None

    def pattern(self, nested=False):
        """Text and placeables. A nested one (a choice of a selector) ends before the next choice or the closing brace."""
        parts, text = [], []
        while self.at < len(self.text):
            char = self.peek()
            if char == "{":
                if text:
                    parts.append("".join(text))
                    text = []
                self.at += 1
                parts.append(self.placeable())
                continue
            if nested and char == "}":
                break
            if nested and char == "\n" and re.compile(r"\s*(\*?\[|\})").match(self.text, self.at):
                break
            text.append(char)
            self.at += 1
        if text:
            parts.append("".join(text))
        return _dedent(parts)

    def placeable(self):
        self.space()
        value = self.expression()
        self.space()
        if self.text.startswith("->", self.at):
            self.at += 2
            value = self.choices(value)
            self.space()
        self.take("}")
        return value

    def choices(self, selector):
        found, default = [], None
        while True:
            self.space()
            star = self.peek() == "*"
            if star:
                self.at += 1
            if self.peek() != "[":
                break
            self.at += 1
            self.space()
            number = self.match(NUMBER)
            key = float(number) if number else self.match(NAME)
            self.space()
            self.take("]")
            while self.peek() and self.peek() in " \t":
                self.at += 1
            if star:
                default = len(found)
            found.append((key, self.pattern(nested=True)))
        if default is None:
            self.fail("no default choice")
        return "select", selector, found, default

    def expression(self):
        char = self.peek()
        if char == "{":
            self.at += 1
            return self.placeable()
        if char == '"':
            return "text", self.string()
        if char == "$":
            self.at += 1
            return "var", self.match(NAME)
        number = self.match(NUMBER)
        if number:
            return "number", float(number)
        term = char == "-"
        if term:
            self.at += 1
        name = self.match(NAME)
        if not name:
            self.fail("unknown expression")
        attribute = None
        if self.peek() == ".":
            self.at += 1
            attribute = self.match(NAME)
        if self.peek() == "(":
            positional, named = self.arguments()
            return ("term", name, attribute, named) if term else ("call", name, positional, named)
        return ("term", name, attribute, {}) if term else ("message", name, attribute)

    def arguments(self):
        self.take("(")
        positional, named = [], {}
        while True:
            self.space()
            if self.peek() == ")":
                self.at += 1
                return positional, named
            start = self.at
            name = self.match(NAME)
            self.space()
            if name and self.peek() == ":":
                self.at += 1
                self.space()
                named[name] = self.expression()
            else:
                self.at = start
                positional.append(self.expression())
            self.space()
            if self.peek() == ",":
                self.at += 1

    def string(self):
        self.take('"')
        result = []
        while self.peek() != '"':
            if not self.peek():
                self.fail("text without an end")
            if self.peek() == "\\":
                code = self.text[self.at + 1:self.at + 2]
                length = {"u": 4, "U": 6}.get(code, 0)
                if length:
                    result.append(chr(int(self.text[self.at + 2:self.at + 2 + length], 16)))
                else:
                    result.append(code)
                self.at += 2 + length
                continue
            result.append(self.peek())
            self.at += 1
        self.at += 1
        return "".join(result)


def _dedent(parts):
    """Takes the indentation all following lines share away, and the empty space around the pattern."""
    indents = []
    for part in parts:
        if isinstance(part, str):
            for found in re.finditer(r"\n([ \t]*)(?=[^ \t\r\n]|$(?!\n))", part):
                if found.end() < len(part) or part is not parts[-1]:
                    indents.append(len(found.group(1)))
    common = min(indents, default=0)
    result = [re.sub(r"\n[ \t]*(?=\n)", "\n", re.sub(r"\n[ \t]{0,%d}" % common, "\n", part))
              if isinstance(part, str) else part for part in parts]
    if result and isinstance(result[0], str):
        result[0] = re.sub(r"^(?:[ \t]*\r?\n)+[ \t]*", "", result[0])
    if result and isinstance(result[-1], str):
        result[-1] = result[-1].rstrip()
    return [part for part in result if part != ""]


def _open(lines):
    """Whether a placeable goes on: the choices of a selector may start at the beginning of a line."""
    return sum(line.count("{") - line.count("}") for line in lines) > 0


def split_messages(text):
    """name -> {attribute or None: text of the pattern}, for one file."""
    messages, current, lines = {}, None, None
    for line in text.splitlines():
        entry = ENTRY.match(line)
        if entry:
            lines = [entry.group(2)]
            current = messages[entry.group(1)] = {None: lines}
            continue
        attribute = ATTRIBUTE.match(line) if current is not None else None
        if attribute:
            lines = current[attribute.group(1)] = [attribute.group(2)]
        elif lines is not None and (not line.strip() or line[0] in " \t}" or _open(lines) and line[0] in "*["):
            lines.append(line)
        else:
            current = lines = None  # A comment, or something Fluent skips too.
    return {name: {key: "\n".join(value).rstrip() for key, value in parts.items()} for name, parts in messages.items()}


# Formatting


def text_of(value):
    if isinstance(value, bool):
        return "true" if value else "false"
    if isinstance(value, float):
        return str(int(value)) if value.is_integer() and abs(value) < 1e15 else repr(value)
    return "" if value is None else str(value)


def fixed(number, digits):
    """The number with thousands separators and at most this many digits after the point."""
    quantum = Decimal(1).scaleb(-int(digits))
    rounded = Decimal(repr(float(number))).quantize(quantum, ROUND_HALF_UP)
    text = f"{rounded:,}"
    return (text.rstrip("0").rstrip(".") if "." in text else text) or "0"


def plural(word):
    return word + ("es" if re.search(r"(s|sh|ch|x|z)$", word) else "s")


def indefinite(text):
    """"a" or "an", by the engine's rules."""
    if not text:
        return ""
    found = re.search(r"\w+", text)
    if not found:
        return "an"
    word, lower = found.group(0), found.group(0).lower()
    if lower.startswith(("euler", "heir", "honest")) or lower.startswith("hour") and not lower.startswith("houri"):
        return "an"
    if len(lower) == 1:
        return "an" if lower in "aedhilmnorsx" else "a"
    if re.search(r"(?!FJO|[HLMNS]Y.|RY[EO]|SQU|(F[LR]?|[HL]|MN?|N|RH?|S[CHKLMNPTVW]?|X(YL)?)[AEIOU])[FHLMNRSX][A-Z]", word):
        return "an"
    if re.match(r"e[uw]|onc?e\b|uni([^nmd]|mo)|u[bcfhjkqrst][aeiou]", lower) or re.match(r"U[NK][AIEO]", word):
        return "a"
    if word == word.upper():
        return "an" if lower[0] in "aedhilmnorsx" else "a"
    if lower[0] in "aeiou" or re.match(r"y(b[lor]|cl[ea]|fere|gg|p[ios]|rou|tt)", lower):
        return "an"
    return "a"


def dotnet_format(value, pattern):
    """The few .NET number formats the texts use: F1, N0, P0, 0.00, 0.##."""
    number = float(value)
    kind, digits = pattern[:1].upper(), pattern[1:]
    if kind in ("F", "N", "P") and (digits.isdigit() or not digits):
        places = int(digits) if digits else 2
        if kind == "P":
            number *= 100
        rounded = Decimal(repr(number)).quantize(Decimal(1).scaleb(-places), ROUND_HALF_UP)
        return (f"{rounded:f}" if kind == "F" else f"{rounded:,f}") + ("%" if kind == "P" else "")
    if re.fullmatch(r"[0#,]*(\.[0#]+)?", pattern) and pattern:
        decimals = pattern.partition(".")[2]
        rounded = Decimal(repr(number)).quantize(Decimal(1).scaleb(-len(decimals)), ROUND_HALF_UP)
        text = f"{rounded:f}"
        for _ in range(len(decimals) - decimals.count("0")):
            if text.endswith("0"):
                text = text[:-1]
        return text.rstrip(".")
    raise LocaleError(f"unknown number format {pattern!r}")


class Locale:
    def __init__(self, files=()):
        """`files`: a list of (name, text of the file)."""
        self.errors = []
        self.duplicates = []
        self._texts = {}
        self._patterns = {}
        self._entities = {}
        for name, text in files:
            for ident, parts in split_messages(text).items():
                if ident in self._texts:
                    self.duplicates.append(f"{name}: {ident}")
                else:
                    self._texts[ident] = parts

    @classmethod
    def from_repo(cls, repo):
        files = []
        for root in (Path(repo) / "Resources", Path(repo) / "RobustToolbox" / "Resources"):
            folder = root / "Locale" / "en-US"
            for path in sorted(folder.rglob("*.ftl")):
                if path.is_file():
                    files.append((path.relative_to(folder).as_posix(), path.read_text(encoding="utf-8-sig")))
        return cls(files)

    def has(self, ident, attribute=None):
        return attribute in self._texts.get(ident or "", {}) and bool(self._texts[ident][attribute] or attribute)

    def ids(self):
        return self._texts.keys()

    def get(self, ident, **args):
        """The text of a message. Like in the game, an unknown id is its own text."""
        if ident is None:
            return ""
        return self.format(ident, None, args)

    def maybe(self, ident, **args):
        """The text of a message, or None if there is none."""
        return self.format(ident, None, args) if self.has(ident) else None

    def attribute(self, ident, name, **args):
        return self.format(ident, name, args) if self.has(ident, name) else None

    def format(self, ident, attribute, args):
        if attribute not in self._texts.get(ident, {}):
            return ident
        key = ident, attribute
        if key not in self._patterns:
            try:
                self._patterns[key] = _Reader(self._texts[ident][attribute]).pattern()
            except LocaleError as error:
                self.errors.append(f"text {ident}: {error}")
                self._patterns[key] = [self._texts[ident][attribute]]
        try:
            return self._pattern(self._patterns[key], args)
        except (LocaleError, IndexError, ValueError) as error:
            self.errors.append(f"text {ident}: {error}")
            return ident

    def _pattern(self, parts, args):
        return "".join(part if isinstance(part, str) else text_of(self._value(part, args)) for part in parts)

    def _value(self, node, args):
        kind = node[0]
        if kind in ("text", "number"):
            return node[1]
        if kind == "var":
            name = node[1]
            if name not in args:
                raise LocaleError(f"the value ${name} is missing")
            return args[name]
        if kind == "message":
            if node[1] not in self._texts:
                raise LocaleError(f"the text {node[1]} doesn't exist")
            return self.format(node[1], node[2], args)
        if kind == "term":
            named = {key: self._value(value, args) for key, value in node[3].items()}
            return self.format("-" + node[1], node[2], named)
        if kind == "call":
            return self._call(node[1], [self._value(arg, args) for arg in node[2]],
                              {key: self._value(value, args) for key, value in node[3].items()})
        _, selector, choices, default = node
        return self._pattern(choices[self._choose(self._value(selector, args), choices, default)][1], args)

    @staticmethod
    def _choose(value, choices, default):
        number = isinstance(value, (int, float)) and not isinstance(value, bool)
        for index, (key, _) in enumerate(choices):
            if number and isinstance(key, float) and float(value) == key:
                return index
            if not number and isinstance(key, str) and text_of(value) == key:
                return index
        if number:
            category = "one" if float(value) == 1 else "other"
            for index, (key, _) in enumerate(choices):
                if key == category:
                    return index
        return default

    def _call(self, name, args, named):
        first = text_of(args[0]) if args else ""
        if name == "CAPITALIZE":
            return first[:1].upper() + first[1:]
        if name == "UPPER":
            return first.upper()
        if name == "LOWER":
            return first.lower()
        if name == "INDEFINITE":
            return indefinite(first)
        if name == "A":
            return f"{indefinite(first)} {first}"
        if name == "THE":
            return f"the {first}"
        if name in ("ESCAPE", "ESCAPE-PARAM"):
            return re.sub(r"([\\\[])", r"\\\1", first)
        if name == "NATURALFIXED":
            return fixed(args[0], args[1])
        if name == "NATURALPERCENT":
            return fixed(float(args[0]) * 100, args[1]) + "%"
        if name == "MAKEPLURAL":
            return plural(first)
        if name == "MANY":
            return first if abs(float(args[1]) - 1) < 0.0001 else plural(first)
        if name == "TOSTRING":
            return dotnet_format(args[0], text_of(args[1])) if isinstance(args[0], (int, float)) else first
        if name == "LOC":
            return self.get(first, **named)
        if name in ("PRESSURE", "POWERWATTS", "POWERJOULES", "ENERGYWATTHOURS"):
            message = {"PRESSURE": "pressure", "POWERWATTS": "power-watts", "POWERJOULES": "power-joules",
                       "ENERGYWATTHOURS": "energy-watt-hours"}[name]
            value = float(args[0]) / (3600 if name == "ENERGYWATTHOURS" else 1)
            places = 0
            while value > 1000 and places < 5:
                value /= 1000
                places += 1
            return self.get(f"zzzz-fmt-{message}", divided=value, places=places)
        raise LocaleError(f"the function {name} only works in the game")

    # Lists, as the game's ContentLocalizationManager writes them

    def _list(self, items, word):
        items = [text_of(item) for item in items]
        if len(items) < 2:
            return "".join(items)
        comma = "," if len(items) > 2 else ""
        return f"{', '.join(items[:-1])}{comma} {self.get(word)} {items[-1]}"

    def join_and(self, items):
        return self._list(items, "generic-and")

    def join_or(self, items):
        return self._list(items, "generic-or")

    # Entities

    def entity(self, protos, ident):
        """Name and description of an entity prototype, as the game shows them."""
        if ident not in self._entities:
            proto = protos.get("entity", ident) or {}
            message = proto.get("localizationId") or f"ent-{ident}"
            name = self.maybe(message)
            desc = self.attribute(message, "desc")
            self._entities[ident] = EntityText(
                proto.get("name", "") if name is None else name,
                proto.get("description", "") if desc is None else desc)
        return self._entities[ident]
