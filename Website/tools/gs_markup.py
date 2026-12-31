# SPDX-License-Identifier: AGPL-3.0-or-later
"""Reads the two languages of the guidebook: documents (headings, lists, <Tags>) and rich text ([bold], [color=red]).

`parse_document` follows Content.Client/Guidebook/DocumentParsingManager.static.cs, `parse_rich` the FormattedMessage of
the engine. Nothing here knows what a tag means; see gs_controls.py for that.
"""

import html
import re
from collections import namedtuple

Text = namedtuple("Text", "markup")
Heading = namedtuple("Heading", "level text")
Item = namedtuple("Item", "markup")
Tag = namedtuple("Tag", "name args children line")

# A piece of rich text: a start or an end of a tag. Text in between is a plain string.
Mark = namedtuple("Mark", "name value args closing alone")


class DocumentError(Exception):
    pass


class _Document:
    ESCAPED = {"<": "<", ">": ">", "\\": "\\", "-": "-", "=": "=", '"': '"', " ": " ", "n": "\n", "t": "\t"}
    TEXT_END = re.compile(r"<|\s*\n\s*-|[^\S\n]*\n[^\S\n]*\n|\s*\Z")
    NEWLINE = re.compile(r"[^\S\n]*\n\s*")
    SKIPPED = re.compile(r"(?:\s+|<!--.*?-->)+", re.S)

    def __init__(self, text):
        self.text = text.replace("\r\n", "\n")
        self.at = 0

    def line(self):
        return self.text.count("\n", 0, self.at) + 1

    def fail(self, what):
        raise DocumentError(f"line {self.line()}: {what}")

    def skip(self):
        found = self.SKIPPED.match(self.text, self.at)
        if found:
            self.at = found.end()

    def controls(self, closing=None):
        result = []
        while True:
            self.skip()
            if self.at >= len(self.text):
                if closing:
                    self.fail(f"<{closing}> has no end")
                return result
            end = re.compile(r"<\s*/\s*([^\s>]*)\s*>").match(self.text, self.at)
            if end:
                if end.group(1) != closing:
                    self.fail(f"</{end.group(1)}> doesn't belong here")
                self.at = end.end()
                return result
            result.append(self.control())

    def control(self):
        char = self.text[self.at]
        if char == "<":
            return self.tag()
        if char == "#":
            marks = re.compile(r"#{1,3}").match(self.text, self.at).group(0)
            self.at += len(marks)
            self.at = re.compile(r"\s*").match(self.text, self.at).end()
            end = self.text.find("\n", self.at)
            end = len(self.text) if end < 0 else end
            title, self.at = self.text[self.at:end].strip(), end
            if not title:
                self.fail("a heading without text")
            return Heading(len(marks), title)
        if char == "-":
            self.at = re.compile(r"-\s*").match(self.text, self.at).end()
            return Item(self.rich())
        return Text(self.rich())

    def rich(self):
        """Text up to the next control. A single new line is a space."""
        result = []
        first = True
        while self.at < len(self.text):
            if not first and self.TEXT_END.match(self.text, self.at):
                break
            first = False
            char = self.text[self.at]
            if char == "\\" and self.text[self.at + 1:self.at + 2] in self.ESCAPED:
                result.append(self.ESCAPED[self.text[self.at + 1]])
                self.at += 2
                continue
            newline = self.NEWLINE.match(self.text, self.at)
            if newline:
                result.append(" ")
                self.at = newline.end()
                continue
            result.append(char)
            self.at += 1
        return "".join(result)

    def tag(self):
        line = self.line()
        found = re.compile(r"<\s*([A-Za-z0-9_]+)\s*").match(self.text, self.at)
        if not found:
            self.fail("a tag without a name")
        self.at = found.end()
        name, args = found.group(1), {}
        while True:
            if self.text.startswith("/>", self.at):
                self.at += 2
                return Tag(name, args, [], line)
            if self.text.startswith(">", self.at):
                self.at += 1
                return Tag(name, args, self.controls(name), line)
            key = re.compile(r'([A-Za-z0-9]+)="').match(self.text, self.at)
            if not key:
                self.fail(f"<{name}> has something that isn't an argument")
            self.at = key.end()
            args[key.group(1)] = self.quoted()
            self.at = re.compile(r"\s*").match(self.text, self.at).end()

    def quoted(self):
        result = []
        while True:
            char = self.text[self.at:self.at + 1]
            if not char:
                self.fail("a quote without an end")
            if char == '"':
                self.at += 1
                return "".join(result)
            if char == "\\" and self.text[self.at + 1:self.at + 2] in self.ESCAPED:
                char = self.ESCAPED[self.text[self.at + 1]]
                self.at += 1
            result.append(char)
            self.at += 1


def parse_document(text):
    """The controls of a guidebook text. Everything the game would refuse is a DocumentError."""
    return _Document(text.removeprefix("\ufeff")).controls()


def walk(nodes):
    """Every control, with what is inside."""
    for node in nodes:
        yield node
        if isinstance(node, Tag):
            yield from walk(node.children)


# Rich text

_VALUE = r'(?:"(?P<{0}text>(?:\\.|[^"\\])*)"|(?P<{0}word>#?[A-Za-z0-9.+-]+))'
_MARK = re.compile(r"\[\s*(?P<end>/)?\s*(?P<name>[A-Za-z][A-Za-z0-9]*)(?:\s*=\s*" + _VALUE.format("v") +
                   r')?(?P<args>(?:\s+[A-Za-z][A-Za-z0-9]*\s*=\s*(?:"(?:\\.|[^"\\])*"|#?[A-Za-z0-9.+-]+))*)\s*(?P<alone>/)?\s*\]')
_ARG = re.compile(r"\s+(?P<key>[A-Za-z][A-Za-z0-9]*)\s*=\s*" + _VALUE.format("a"))


def _unescape(text):
    return re.sub(r"\\(.)", r"\1", text)


def parse_rich(markup):
    """(pieces, problems): strings and Marks. What isn't a proper tag stays text and is a problem."""
    pieces, text, problems = [], [], []
    at = 0
    while at < len(markup):
        char = markup[at]
        if char == "\\" and markup[at + 1:at + 2] in ("\\", "[", "]", "/"):
            text.append(markup[at + 1])
            at += 2
            continue
        if char == "[":
            found = _MARK.match(markup, at)
            if found:
                if text:
                    pieces.append("".join(text))
                    text = []
                value = found["vword"] if found["vtext"] is None else _unescape(found["vtext"])
                args = {arg["key"]: arg["aword"] if arg["atext"] is None else _unescape(arg["atext"])
                        for arg in _ARG.finditer(found["args"])}
                pieces.append(Mark(found["name"], value, args, bool(found["end"]), bool(found["alone"])))
                at = found.end()
                continue
            problems.append(f"not a tag: {markup[at:at + 30]!r}")
        text.append(char)
        at += 1
    if text:
        pieces.append("".join(text))
    return pieces, problems


# Escaping


def escape_html(text):
    """Text for HTML. New lines become <br>, so that an empty line can't end the HTML in the Markdown page."""
    return re.sub(r"\s*\n\s*", "<br>", html.escape(str(text), quote=True).strip("\n"))


def escape_markdown(text):
    """Text for a heading in Markdown."""
    text = re.sub(r"\s+", " ", str(text))
    text = re.sub(r"([\\`*_{}\[\]()#+\-.!|~^$:=\"'/@%,;?])", r"\\\1", text)
    return text.replace("&", "&amp;").replace("<", "&lt;").replace(">", "&gt;")


def frontmatter(text):
    """Text as a YAML string on one line."""
    text = re.sub(r"[\x00-\x1f\x7f\u2028\u2029]+", " ", str(text)).strip()
    return '"' + text.replace("\\", "\\\\").replace('"', '\\"') + '"'
