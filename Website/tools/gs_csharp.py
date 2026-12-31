# SPDX-License-Identifier: AGPL-3.0-or-later
"""Looks up values that are only written in the C# code: what a component has when its prototype says nothing.

    code = CSharp(repo)
    code.value(protos, "SolarPanel", "SolarPanel", "MaxSupply")     # a number, or None if we can't tell
"""

import ast
import re
from pathlib import Path

from gs_prototypes import num, seq

FOLDERS = ("Content.Shared", "Content.Server", "Content.Client", "Content.Goobstation.Common",
           "Content.Goobstation.Shared", "Content.Goobstation.Server", "Content.Goobstation.Maths", "Content.Common")

MEMBER = (r"(?P<attributes>(?:[ \t]*\[[^\n]*\][ \t]*\n?|[ \t]*//[^\n]*\n)*)[ \t]*(?:\[[^\n]*\][ \t]*)?"
          r"public (?:static |const |readonly |virtual |required )*[\w<>?.\[\], ]+? {0}\b[ \t]*(?:\{{(?P<accessors>[^;]*;[^}}]*)\}})?"
          r"[ \t]*(?:=>?[ \t]*(?P<value>[^;]+))?")


class CSharp:
    def __init__(self, repo):
        self.repo = Path(repo)
        self._files = None
        self._sources = {}

    def source(self, name):
        """The code of the file with this class, or an empty text."""
        if self._files is None:
            self._files = {}
            for folder in FOLDERS:
                for path in sorted((self.repo / folder).rglob("*.cs")):
                    self._files.setdefault(path.stem, path)
        if name not in self._sources:
            path = self._files.get(name)
            self._sources[name] = path.read_text(encoding="utf-8-sig") if path else ""
        return self._sources[name]

    def member(self, cls, name):
        """(name of the field in a prototype, C# expression) of a public member, or None."""
        found = re.search(MEMBER.format(re.escape(name)), self.source(cls))
        if not found:
            base = re.search(rf"class {re.escape(cls)}\s*:\s*(\w+Component)\b", self.source(cls))
            return self.member(base.group(1), name) if base else None
        named = re.search(r'DataField\("(\w+)"', found["attributes"] or "")
        return named.group(1) if named else name[0].lower() + name[1:], (found["value"] or "").strip()

    def constant(self, cls, name, depth=0):
        found = self.member(cls, name)
        return self.number(found[1], cls, depth + 1) if found and found[1] else None

    def number(self, expression, cls, depth=0):
        """The value of a simple calculation with numbers and constants of other classes."""
        if depth > 6 or not expression:
            return None
        failed = []

        def replace(match):
            owner, _, member = match.group(0).rpartition(".")
            value = self.constant(owner.split(".")[-1] or cls, member, depth)
            if value is None:
                failed.append(match.group(0))
            return repr(value)

        text = re.sub(r"\b(\d[\d_]*(?:\.\d+)?(?:[eE][+-]?\d+)?)[fdm]?\b", lambda m: m.group(1).replace("_", ""), expression)
        text = re.sub(r"\((?:float|int|double)\)", "", text)
        text = re.sub(r"(?<![\w.])[A-Za-z_][\w.]*", replace, text)
        if failed:
            return None
        try:
            return _calculate(ast.parse(text.strip(), mode="eval").body)
        except (SyntaxError, ValueError, ZeroDivisionError):
            return None

    def value(self, protos, entity, component, name):
        """A number the guidebook shows with [protodata], from the prototype or else from the code."""
        data = protos.component(entity, component)
        if data is None:
            return None
        if component == "TimerTrigger" and name in ("ShortestDelayOption", "LongestDelayOption"):
            options = [num(option) for option in seq(data.get("delayOptions"))]
            return (min if name.startswith("Short") else max)(options) if options else None

        cls = component + "Component"
        found = self.member(cls, name)
        if not found:
            return None
        field, expression = found
        if isinstance(data.get(field), str) and data[field]:
            return num(data[field])

        # "Air.Volume": the volume of a gas mixture that is a field of its own.
        mixture = re.fullmatch(r"(\w+)\.Volume", expression)
        if mixture:
            inner = self.member(cls, mixture.group(1))
            if not inner:
                return None
            written = data.get(inner[0])
            if isinstance(written, dict) and written.get("volume"):
                return num(written["volume"])
            default = re.search(r"Volume\s*=\s*([\w.]+)|\(\s*([\d.]+)f?\s*\)", inner[1])
            return self.number(default.group(1) or default.group(2), cls) if default else None
        return self.number(expression, cls)


def _calculate(node):
    if isinstance(node, ast.Constant) and isinstance(node.value, (int, float)):
        return float(node.value)
    if isinstance(node, ast.UnaryOp) and isinstance(node.op, ast.USub):
        return -_calculate(node.operand)
    if isinstance(node, ast.BinOp):
        left, right = _calculate(node.left), _calculate(node.right)
        if isinstance(node.op, ast.Add):
            return left + right
        if isinstance(node.op, ast.Sub):
            return left - right
        if isinstance(node.op, ast.Mult):
            return left * right
        if isinstance(node.op, ast.Div):
            return left / right
    raise ValueError("not a simple calculation")
