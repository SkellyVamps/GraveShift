# SPDX-License-Identifier: AGPL-3.0-or-later
"""Turns the rich text of the game ([bold], [color=red], [textlink=...]) into HTML."""

import colorsys
import re

from gs_markup import Mark, escape_html, parse_rich
from gs_prototypes import seq
from gs_sprites import SpriteError, parse_color, scaled

SIMPLE = {"bold": ("<strong>", "</strong>"), "italic": ("<em>", "</em>"), "mono": ("<code>", "</code>"),
          "bolditalic": ("<strong><em>", "</em></strong>"), "head": ("<strong>", "</strong>"), "font": ("", "")}
EMPTY = {"bullet", "keybind", "protodata", "tex", "textlink"}  # Tags without an end.
HUES = ((15, "red"), (40, "orange"), (50, "gold"), (65, "yellow"), (95, "lime"), (155, "green"), (175, "teal"),
        (200, "cyan"), (255, "blue"), (290, "purple"), (345, "pink"), (361, "red"))


def color_class(value):
    """The nearest colour the website has. Its own colours stay readable on dark and on light pages."""
    try:
        red, green, blue = parse_color(value)[:3]
    except (SpriteError, ValueError, TypeError):
        return None
    hue, light, strength = colorsys.rgb_to_hls(red / 255, green / 255, blue / 255)
    hue *= 360
    if strength < 0.15 or light > 0.97 or light < 0.04:
        return "white" if light > 0.75 else "black" if light < 0.2 else "gray"
    if 15 <= hue < 45 and (light < 0.36 or strength < 0.45) and light < 0.7:
        return "brown"
    return next(name for limit, name in HUES if hue < limit)


def color_code(value):
    """#rrggbb, or None."""
    try:
        return "#{:02x}{:02x}{:02x}".format(*parse_color(value)[:3]) if value else None
    except (SpriteError, ValueError, TypeError):
        return None


class Keys:
    """The keys the game has when nobody changed them."""

    def __init__(self, binds, texts):
        self.texts = texts
        self.binds = {}
        for bind in seq(binds):
            self.binds.setdefault(bind.get("function"), bind)

    def key(self, function):
        """Like "Shift+Q", or None if there is no key."""
        bind = self.binds.get(function)
        if not bind or not bind.get("key"):
            return None
        names = [bind.get("mod3"), bind.get("mod2"), bind.get("mod1"), bind["key"]]
        return "+".join(self.texts.maybe(f"input-key-{name}") or name for name in names if name)

    def name(self, function):
        """What the key does, in the words of the options menu."""
        slug = re.sub(r"(?<=[a-z0-9])(?=[A-Z])|(?<=[A-Z])(?=[A-Z][a-z])", "-", function).lower()
        return self.texts.maybe(f"ui-options-function-{slug}") or re.sub(r"(?<=[a-z0-9])(?=[A-Z])", " ", function)


class RichText:
    """`link(target)` gives the address for a [textlink], or None. `report(kind, what)` hears of every problem."""

    def __init__(self, keys, sprites, link, protodata, report, picture_url):
        self.keys = keys
        self.sprites = sprites
        self.link = link
        self.protodata = protodata
        self.report = report
        self.picture_url = picture_url

    def html(self, markup):
        pieces, problems = parse_rich(markup)
        for problem in problems:
            self.report("warning", problem)
        result, stack = [], []
        for piece in pieces:
            if isinstance(piece, str):
                result.append(escape_html(piece))
                continue
            name = piece.name
            if piece.closing:
                if name in EMPTY:
                    continue
                if name not in [entry[0] for entry in stack]:
                    self.report("warning", f"[/{name}] without a start")
                    continue
                # Tags may overlap in the game but not in HTML: close what is inside, and open it again.
                again = []
                while stack[-1][0] != name:
                    again.append(stack.pop())
                    result.append(again[-1][2])
                result.append(stack.pop()[2])
                for entry in reversed(again):
                    stack.append(entry)
                    result.append(entry[1])
                continue
            if name in EMPTY:
                result.append(self.single(piece))
                continue
            if name == "color":
                kind = color_class(piece.value)
                if kind is None:
                    self.report("warning", f"unknown colour {piece.value}")
                start, end = (f'<span class="gs-c-{kind}">', "</span>") if kind else ("", "")
            elif name in SIMPLE:
                start, end = SIMPLE[name]
            else:
                self.report("warning", f"unknown text tag [{name}]")
                continue
            if piece.alone:
                continue
            stack.append((name, start, end))
            result.append(start)
        if stack:
            # Common in the game's files, and harmless there: the end of the text ends the tag.
            if any(entry[0] != "color" for entry in stack):
                self.report("warning", f"[{stack[-1][0]}] without an end")
            result.extend(entry[2] for entry in reversed(stack))
        return re.sub(r"<(strong|em|code)></\1>|<span [^>]*></span>", "", "".join(result)).strip()

    def single(self, piece):
        value, args = piece.value or "", piece.args
        if piece.name == "bullet":
            return " · "
        if piece.name == "textlink":
            address = self.link(args.get("link"))
            text = escape_html(value)
            return f'<a href="{escape_html(address)}">{text}</a>' if address else text
        if piece.name == "keybind":
            key = self.keys.key(value)
            if key is None:
                self.report("warning", f"no key for {value}")
            does = self.keys.name(value)
            return f'<kbd class="gs-key" title="{escape_html(does)}">{escape_html(key or does)}</kbd>'
        if piece.name == "protodata":
            return escape_html(self.protodata(value, args.get("comp"), args.get("member"), args.get("format")))
        return self.texture(args.get("path"), args.get("state"), args.get("scale"))

    def texture(self, path, state, scale):
        if not path:
            self.report("error", "[tex] without a path")
            return ""
        value = {"sprite": path, "state": state} if state else path
        picture = self.sprites.specifier(value, f"tex-{path}-{state or ''}")
        if not picture:
            self.report("warning", f"no picture {path} {state or ''}")
            return ""
        width, height = scaled(picture, scale or 1)
        return (f'<img class="gs-tex" src="{self.picture_url(picture)}" width="{width}" height="{height}" '
                f'style="width:{width}px" alt="" loading="lazy">')

    def plain(self, markup):
        """Only the words."""
        words = []
        for piece in parse_rich(markup)[0]:
            if isinstance(piece, str):
                words.append(piece)
            elif piece.name == "textlink":
                words.append(piece.value or "")
            elif piece.name == "keybind":
                words.append(self.keys.key(piece.value) or self.keys.name(piece.value))
            elif piece.name == "protodata":
                words.append(self.protodata(piece.value, piece.args.get("comp"), piece.args.get("member"), piece.args.get("format")))
            elif piece.name == "bullet":
                words.append(" · ")
        return re.sub(r"\s+", " ", "".join(words)).strip()


def only_head(markup):
    """(level, markup inside) if the whole text is one [head=n], which is a heading then."""
    pieces = parse_rich(markup)[0]
    words = [piece for piece in pieces if not isinstance(piece, str) or piece.strip()]
    if len(words) < 2 or not all(isinstance(piece, Mark) for piece in (words[0], words[-1])):
        return None
    heads = [piece for piece in words if isinstance(piece, Mark) and piece.name == "head"]
    if len(heads) != 2 or not heads[1].closing:
        return None
    outside = words[:words.index(heads[0])] + words[words.index(heads[1]) + 1:]
    if any(isinstance(piece, str) for piece in outside):
        return None
    level = heads[0].value or "1"
    return min(3, max(1, int(level))) if level.isdigit() else 1
