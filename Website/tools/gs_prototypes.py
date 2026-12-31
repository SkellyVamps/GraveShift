# SPDX-License-Identifier: AGPL-3.0-or-later
"""Loads the game's prototypes (Resources/Prototypes) the way the engine does.

Everything stays plain data: mappings are dicts, sequences are lists and every scalar is a string, exactly as written.
`!type:Foo` becomes the key "!type" with the value "Foo". Use `num`, `flag` and `seq` to read values.

    protos = Prototypes(repo)
    protos.get("entity", "Crowbar")            # fields with everything the parents add, or None
    protos.component("Crowbar", "Sprite")      # one component of an entity, or None
    protos.all("reagent")                      # every prototype of a kind that isn't abstract: (id, fields)
"""

import os
from multiprocessing import Pool
from pathlib import Path

import yaml

TYPE = "!type"
VARIANTS = "CreateVariants"

# Prototypes in these folders add to prototypes that are written elsewhere (Content.Shared/Entry/EntryPoint.cs).
PARTIAL_FOLDERS = ("_GraveShift/Partial/",)

# Fields that are never taken from a parent ([NeverPushInheritance]).
NEVER_INHERITED = {"id", "type", "parent", "abstract"}
NEVER_INHERITED_BY_KIND = {"entity": {"categories"}}

# Fields that are added to what the parent has instead of replacing it ([AlwaysPushInheritance]). Entity components are
# handled separately.
ADDED_TO_PARENT = {
    "latheRecipePack": {"recipes"},
    "startingGear": {"equipment", "inhand", "storage"},
    "loadoutGroup": {"loadouts"},
    "markingsGroup": {"limits", "appearances"},
    "emoteSounds": {"sounds"},
    "job": {"special"},
}

ADDED_TO_PARENT_COMPONENT = {
    "Destructible": {"thresholds"},
    "Fixtures": {"fixtures"},
    "Solution": {"solution"},
    "VisualOrgan": {"data"},
    "VisualOrganMarkings": {"markingData", "hideableLayers", "layers"},
    "ActionGrant": {"actions"},
}


class PrototypeError(Exception):
    pass


def num(value, default=0.0):
    """A number from a YAML scalar."""
    if value is None or value == "":
        return default
    return float(value)


def flag(value, default=False):
    if value is None or value == "":
        return default
    return str(value).strip().lower() == "true"


def seq(value):
    """A list, also when the YAML has a single value or nothing."""
    if value is None or value == "":
        return []
    return value if isinstance(value, list) else [value]


def tidy(number):
    """12.0 -> "12", 0.25 -> "0.25"."""
    text = f"{float(number):.4f}".rstrip("0").rstrip(".")
    return "0" if text in ("-0", "") else text


def convert(node):
    """A composed YAML node as plain data."""
    if node is None:
        return None

    tag = node.tag or ""
    kind = tag[len("!type:"):] if tag.startswith("!type:") else None
    if kind is None and tag.startswith("!"):
        raise PrototypeError(f"line {node.start_mark.line + 1}: the tag {tag} is not supported")

    if node.id == "scalar":
        if not node.style and node.value in ("null", "~"):
            return ""
        return {TYPE: kind} if kind and not node.value else node.value

    if node.id == "sequence":
        return [convert(child) for child in node.value]

    result = {TYPE: kind} if kind else {}
    for key, value in node.value:
        result[key.value if key.id == "scalar" else str(convert(key))] = convert(value)
    return result


def parse_yaml(text):
    """The first document of a YAML text as plain data."""
    if "\t" in text:
        text = text.replace("\t", "  ")  # The game's own parser allows tabs as spaces, this one does not.
    return convert(yaml.compose(text, Loader=getattr(yaml, "CBaseLoader", yaml.BaseLoader)))


def _read(path):
    try:
        with open(path, encoding="utf-8-sig") as file:
            return path, parse_yaml(file.read()) or [], None
    except (yaml.YAMLError, PrototypeError) as error:
        return path, [], str(error).replace("\n", " ")


def _pick_variant(value, index):
    """Replaces every `!type:CreateVariants` in the data by the value for one variant."""
    if isinstance(value, list):
        return [_pick_variant(item, index) for item in value]
    if not isinstance(value, dict):
        return value
    if value.get(TYPE) == VARIANTS:
        choices = next((v for k, v in value.items() if k != TYPE and isinstance(v, list)), [])
        if index >= len(choices):
            raise PrototypeError("a CreateVariants list is too short")
        return _pick_variant(choices[index], index)
    return {key: _pick_variant(item, index) for key, item in value.items()}


def expand_variants(proto):
    """One prototype per variant; most prototypes are returned as they are."""
    ident = proto.get("id")
    if not isinstance(ident, dict):
        return [proto]
    ids = next((v for k, v in ident.items() if k != TYPE and isinstance(v, list)), [])
    if ident.get(TYPE) != VARIANTS or not ids:
        raise PrototypeError("a prototype has no usable id")
    return [_pick_variant(proto, index) for index in range(len(ids))]


def merge_partial(existing, extra, registry=False):
    """Adds a partial prototype to the one it belongs to (CombineMapNode and CombineSeqNode of the engine)."""
    if isinstance(existing, dict) and isinstance(extra, dict):
        for key, value in extra.items():
            old = existing.get(key)
            if isinstance(old, (dict, list)) or isinstance(value, list) and old not in (None, ""):
                existing[key] = merge_partial(old, value, key == "components")
            elif value not in (None, ""):
                existing[key] = value
        return existing

    if isinstance(extra, (list, str)) and isinstance(existing, (list, str)):
        result = seq(existing)
        for item in seq(extra):
            if registry and isinstance(item, dict):
                same = next((c for c in result if isinstance(c, dict) and c.get("type") == item.get("type")), None)
                if same is not None:
                    merge_partial(same, item)
                    continue
            result.append(item)
        return result

    return extra


def _add(child, parent):
    """What an "always push" field becomes."""
    if isinstance(child, list) and isinstance(parent, list):
        return child + parent
    if isinstance(child, dict) and isinstance(parent, dict):
        return {**parent, **child}
    return child


def inherit(child, parent, skipped=(), added=()):
    """Adds to `child` whatever only `parent` has."""
    for key, value in parent.items():
        if key in skipped:
            continue
        if key not in child:
            child[key] = value
        elif key in added:
            child[key] = _add(child[key], value)
    return child


def inherit_components(child, parent):
    """Components are matched by type; each keeps its own fields and gets the parent's others."""
    result = [dict(component) for component in child]
    known = {component.get("type"): component for component in result}
    for component in parent:
        kind = component.get("type")
        if kind in known:
            inherit(known[kind], component, added=ADDED_TO_PARENT_COMPONENT.get(kind, ()))
        else:
            result.append(component)
    return result


class Prototypes:
    def __init__(self, repo, raw=None):
        """`raw` replaces the files: a list of (file name, list of prototypes), for tests."""
        self.repo = Path(repo) if repo else None
        self.errors = []
        self._raw = {}
        self._files = {}
        self._ready = {}
        self._components = {}
        self._load(raw if raw is not None else self._read_files())

    # Loading

    def _read_files(self):
        root = self.repo / "Resources" / "Prototypes"
        paths = sorted(str(path) for path in root.rglob("*.yml") if path.is_file())
        with Pool(min(4, os.cpu_count() or 1)) as pool:
            for path, content, error in pool.imap(_read, paths, chunksize=64):
                name = Path(path).relative_to(root).as_posix()
                if error:
                    self.errors.append(f"{name}: {error}")
                yield name, content

    def _load(self, files):
        abstract = self._abstract_paths()
        partial = []
        for name, content in files:
            if not isinstance(content, list):
                self.errors.append(f"{name}: not a list of prototypes")
                continue
            for proto in content:
                try:
                    variants = expand_variants(proto)
                except PrototypeError as error:
                    self.errors.append(f"{name}: {error}")
                    continue
                for item in variants:
                    if any(name == path or name.startswith(path + "/") for path in abstract):
                        item["abstract"] = "true"
                    if name.startswith(PARTIAL_FOLDERS):
                        partial.append((name, item))
                    else:
                        self._store(name, item)

        for name, item in sorted(partial, key=lambda entry: entry[0]):
            existing = self._raw.get(item["type"], {}).get(item["id"])
            if existing is None:
                self._store(name, item)
            else:
                merge_partial(existing, item)

    def _store(self, name, item):
        kind = self._raw.setdefault(item["type"], {})
        if item["id"] in kind:
            self.errors.append(f"{name}: the {item['type']} {item['id']} exists twice")
        kind[item["id"]] = item
        self._files[item["type"], item["id"]] = name

    def _abstract_paths(self):
        """Resources/IgnoredPrototypes lists files whose prototypes count as abstract."""
        folder = self.repo / "Resources" / "IgnoredPrototypes" if self.repo else None
        found = []
        if folder and folder.is_dir():
            for path in sorted(folder.rglob("*.yml")):
                for line in seq(parse_yaml(path.read_text(encoding="utf-8-sig"))):
                    found.append(line.removeprefix("/Prototypes/").strip("/"))
        return found

    # Reading

    def file(self, kind, ident):
        """The file a prototype is written in, relative to Resources/Prototypes."""
        return self._files.get((kind, ident))

    def raw(self, kind, ident):
        """A prototype without what it gets from its parents."""
        return self._raw.get(kind, {}).get(ident)

    def get(self, kind, ident):
        """A prototype with everything it gets from its parents, or None. Don't change the result."""
        key = kind, ident
        if key in self._ready:
            return self._ready[key]
        raw = self.raw(kind, ident)
        if raw is None:
            return None

        self._ready[key] = result = dict(raw)
        skipped = NEVER_INHERITED | NEVER_INHERITED_BY_KIND.get(kind, set())
        for name in seq(raw.get("parent")):
            parent = self.get(kind, name)
            if parent is None:
                self.errors.append(f"{self.file(kind, ident)}: {kind} {ident} has the unknown parent {name}")
                continue
            if kind == "entity":
                result["components"] = inherit_components(seq(result.get("components")), seq(parent.get("components")))
            inherit(result, parent, skipped, ADDED_TO_PARENT.get(kind, ()))
        return result

    def is_abstract(self, kind, ident):
        return flag((self.raw(kind, ident) or {}).get("abstract"))

    def exists(self, kind, ident):
        """Whether the game can use it: abstract prototypes are only there to be inherited from."""
        return self.raw(kind, ident) is not None and not self.is_abstract(kind, ident)

    def ids(self, kind):
        return [ident for ident in self._raw.get(kind, {}) if not self.is_abstract(kind, ident)]

    def all(self, kind):
        for ident in self.ids(kind):
            yield ident, self.get(kind, ident)

    def components(self, ident):
        if ident not in self._components:
            proto = self.get("entity", ident) or {}
            self._components[ident] = {c.get("type"): c for c in seq(proto.get("components"))}
        return self._components[ident]

    def component(self, ident, name):
        return self.components(ident).get(name)

    def parents(self, kind, ident):
        """The prototype itself, then its parents, nearest first."""
        queue = [ident]
        while queue:
            current = queue.pop(0)
            raw = self.raw(kind, current)
            if raw is None:
                continue
            yield current
            queue.extend(seq(raw.get("parent")))
