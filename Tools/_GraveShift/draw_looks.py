#!/usr/bin/env python3
# SPDX-License-Identifier: AGPL-3.0-or-later
"""Draws the recorded looks of every species as pictures, without the game, and compares two sets of records.

It reads the files that SpeciesLooksTest writes (Content.IntegrationTests/Tests/_GraveShift/Body/Looks/Records/Species) and needs
Python with Pillow and numpy. The game doesn't have to be built.

Pictures of the looks in this working copy, all of them or only some species:

    python3 -I Tools/_GraveShift/draw_looks.py --out FOLDER
    python3 -I Tools/_GraveShift/draw_looks.py --out FOLDER --species Human Vox

Before and after a change. BEFORE is the commit before it. The second line is only needed when old pictures were changed too:

    git archive BEFORE Content.IntegrationTests/Tests/_GraveShift/Body/Looks/Records | tar -x -C OLD
    git archive BEFORE Resources/Textures | tar -x -C OLD                                      (more than 200 MB)
    python3 -I Tools/_GraveShift/draw_looks.py --out FOLDER [--old-textures OLD/Resources/Textures] \\
        --old-records OLD/Content.IntegrationTests/Tests/_GraveShift/Body/Looks/Records/Species

What it writes:

    SPECIES.png       Every look from four sides: front, back, right, left. Equal pictures are drawn once. A comparison shows only
                      the looks that differ, as before, after, and the differing pixels in pink, and only species that have any
                      (--all draws every look).
    _all.png          Each species bare and dressed up. Not made by a comparison.
    _report.txt       Every difference and everything that could not be drawn. Long lists are printed only in part.
    _written.txt      The names of the files it wrote. The next run into this folder deletes exactly these first. A folder with
                      something else in it, but without this list, is refused.

It ends with 0 when nothing differs, 1 when something does and 2 when it could not do its work.

A comparison looks at the pixels and at the text. "Same picture" is a look whose text changed without changing a pixel, for example a
layer that is hidden by another. A new place that shows nothing is no difference, just as in the test.

What the pictures can't show:
- An animation is drawn as its first frame, or the first one that isn't empty (an eye that blinks). When picture files were
  changed, only that frame is compared.
- Light: what glows is drawn a second time in the dark. The colour and shape of light are not drawn.
- Shaders: glow, clothes bent to the shape of a body, and stencils without an effect are drawn. Any other is named in the report.
- Size: height and width don't change the drawn creature in the game today, only its hitbox, so they are compared as text. When a
  record says "whole sprite: scale", that is drawn.
- What a creature gets by chance (parts of a kobold), and on severed limbs the markings with "colours not compared". The markings
  of a severed limb are recorded in alphabetical order, so they may lie over each other in another order than in the game.
"""
import argparse
import json
import re
import sys
from collections import Counter, defaultdict
from functools import lru_cache
from pathlib import Path

import numpy as np
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parents[2]
RECORDS = ROOT / "Content.IntegrationTests/Tests/_GraveShift/Body/Looks/Records/Species"
TEXTURES = ROOT / "Resources/Textures"
WRITTEN = "_written.txt"

TITLE = re.compile(r"^== (.*?)(?: \(compared with: (.*)\))?$")
LAYER = re.compile(r"^(?P<name>.*?): (?P<path>\S.*?\.rsi) (?P<state>[^,]*)(?P<rest>.*)$")
OVER = re.compile(r"^(.*) \[over (.*)\]$")
SEVERED = re.compile(r"^severed with the (.*): (.*)$")
LIMB = re.compile(r"^(?:Left|Right)?(?:Arm|Hand|Leg|Foot|Head|Groin|Chest|Torso)")
OTHER_PICTURE = " (ANOTHER PICTURE than on the body, probably a fault)"
EMPTY = ": empty"
DRESSED = "dressed up: one marking of each category"
NO_LOOKS = {"size, width x height", "can't be worn or attached"}

PIXELS_PER_METRE = 32
SMALLEST_CANVAS = 64
BACKGROUND = (70, 70, 80)
DARKNESS = 0.03
MOST_SHOWN = 6
# Bent clothes are drawn through the layer that says "bends". These stencils only say where others may draw.
DRAWN_SHADERS = {"unshaded", "DisplacedDraw", "DisplacedDrawUnshaded"}
GLOWING = re.compile(r", shader \w*unshaded\b", re.IGNORECASE)
STENCILS = {"StencilClear", "StencilMask"}


class RecordError(Exception):
    pass


# Reading the records

def name_of(line):
    name = line.split(": ")[0]
    return line if name == "unnamed" else name


def apply(base, changes, where, ordered=True):
    """The layers of a look that was written down as what differs from another one."""
    now = list(base)
    for kind in "-~+":
        for line in changes:
            if not line.startswith(kind + " "):
                continue
            text, over = line[2:], None
            if kind == "+":
                match = OVER.match(text)
                if not match:
                    raise RecordError(f"{where}: no [over ...] in: {line}")
                text, over = match.groups()
            names = [name_of(x) for x in now]
            known = {"-": text in now, "~": name_of(text) in names, "+": not ordered or over in names or over == "nothing"}
            if not known[kind]:
                raise RecordError(f"{where}: the layer is not in the other look: {line}")
            if kind == "-":
                now.remove(text)
            elif kind == "~":
                now[names.index(name_of(text))] = text
            elif ordered:
                now.insert(0 if over == "nothing" else names.index(over) + 1, text)
            else:
                now.append(text)
    return now


def read_looks(path):
    """Every heading of a record with its complete list of layers, from the back to the front."""
    blocks = []
    for number, line in enumerate(path.read_text(encoding="utf-8-sig").splitlines(), 1):
        match = TITLE.match(line)
        if match:
            blocks.append((number, match[1], match[2], []))
        elif line and blocks:
            blocks[-1][3].append(line)
    if not blocks:
        raise RecordError(f"{path}: no looks in this file")

    looks, titles, seen = {}, {}, Counter()
    losses, loss = defaultdict(list), ""
    for number, title, base, lines in blocks:
        where = f"{path.name}, line {number}"
        if base is None:
            now, key = lines, title
            if match := SEVERED.match(title):
                # The same limb may be called differently later, and comes off several times.
                limb = LIMB.match(match[2])
                key = f"severed {limb[0] if limb else match[2]}, {loss}"
                now = [f"called: {match[2]}"] + lines
        else:
            key = f"{title} (compared with: {base})"
            changes = [] if lines == ["no difference"] else lines
            ordered = True
            if title.startswith("without "):
                loss = key
                losses[title[len("without "):]].append(base)
            if base == "before":
                # Written in the same order as the losses.
                limb = title.split(" back again")[0]
                if not losses[limb]:
                    raise RecordError(f"{where}: nobody lost this limb before")
                other = looks[titles[losses[limb].pop(0)]]
                now = [x for x in other if limb != "groin" or name_of(x) != "Tail"]
            elif base == "seen in the game":
                # Written down in alphabetical order, so the place of a new layer is not known.
                now, ordered = looks[titles[DRESSED]], False
            elif base in titles:
                now = looks[titles[base]]
            else:
                raise RecordError(f"{where}: compared with an unknown look: {base}")
            now = apply(now, changes, where, ordered)
        seen[key] += 1
        if seen[key] > 1:
            key += f" ({seen[key]})"
        looks[key] = now
        titles.setdefault(title, key)
    return looks


# Drawing

def to_linear(colour):
    return np.where(colour <= 0.04045, colour / 12.92, ((colour + 0.055) / 1.055) ** 2.4)


def to_picture(colour):
    colour = np.where(colour <= 0.0031308, colour * 12.92, np.maximum(colour, 0) ** (1 / 2.4) * 1.055 - 0.055)
    return np.rint(np.clip(colour, 0, 1) * 255).astype(np.uint8)


@lru_cache(None)
def rsi(folder):
    try:
        meta = json.loads((folder / "meta.json").read_text(encoding="utf-8-sig"))
    except FileNotFoundError:
        return None
    return (meta["size"]["x"], meta["size"]["y"]), {s["name"]: s for s in meta["states"]}


@lru_cache(4096)
def picture(folder, state, direction):
    """One side of a picture, colours from 0 to 1, or nothing when there is no such picture."""
    if (about := rsi(folder)) is None or state not in about[1] or not (folder / f"{state}.png").exists():
        return None
    (w, h), info = about[0], about[1][state]
    with Image.open(folder / f"{state}.png") as file:
        sheet = file.convert("RGBA")
    sides = info.get("directions", 1)
    delays = info.get("delays") or [[1]] * sides
    side = direction if direction < sides else 0
    first, columns = sum(len(d) for d in delays[:side]), sheet.width // w
    frames = [sheet.crop((i % columns * w, i // columns * h, (i % columns + 1) * w, (i // columns + 1) * h))
              for i in range(first, first + len(delays[side]))]
    frame = next((f for f in frames if f.getchannel("A").getbbox()), frames[0])
    return np.asarray(frame, dtype=np.float32) / 255


def bend(image, by):
    """What the game's displacement shader does: every pixel is taken from where the red and green of the other picture point."""
    h, w = image.shape[:2]
    if by.shape[:2] != (h, w):
        by = by[np.arange(h) * by.shape[0] // h][:, np.arange(w) * by.shape[1] // w]
    ys, xs = np.mgrid[0:h, 0:w]
    sx = xs + np.rint(by[..., 0] * 255).astype(int) - 128
    sy = ys - np.rint(by[..., 1] * 255).astype(int) + 128
    inside = (sx >= 0) & (sx < w) & (sy >= 0) & (sy < h)
    out = image[np.clip(sy, 0, h - 1), np.clip(sx, 0, w - 1)].copy()
    out[..., 3] *= by[..., 3] * inside
    return out


@lru_cache(None)
def places(size, h, w, scale, offset):
    """For each pixel of the canvas the pixel of a picture in its middle, and whether there is one."""
    middle = np.arange(size) + 0.5 - size / 2
    xs = np.floor((middle - offset[0] * PIXELS_PER_METRE) / scale[0] + w / 2).astype(int)
    ys = np.floor((middle + offset[1] * PIXELS_PER_METRE) / scale[1] + h / 2).astype(int)
    inside = ((ys >= 0) & (ys < h))[:, None] & ((xs >= 0) & (xs < w))[None, :]
    return np.clip(ys, 0, h - 1)[:, None], np.clip(xs, 0, w - 1)[None, :], inside


def pair(text, what, usual):
    match = re.search(rf"\b{what} (-?[\d.]+)(?: x|,) (-?[\d.]+)", text)
    return (float(match[1]), float(match[2])) if match else usual


def colour_in(text):
    match = re.search(r"#([0-9A-Fa-f]{8})\b", text)
    colour = np.frombuffer(bytes.fromhex(match[1] if match else "FFFFFFFF"), np.uint8).astype(np.float32) / 255
    return np.append(to_linear(colour[:3]), colour[3])


def glows(lines):
    return any(GLOWING.search(line) for line in lines)


class Painter:
    """Draws lists of layers with the pictures of one folder, and remembers what it could not draw."""

    def __init__(self, textures):
        self.textures = textures
        self.known = {}
        self.problems = defaultdict(set)

    def layers(self, lines, species):
        layers, whole = [], ""
        for line in lines:
            line = line.removesuffix(OTHER_PICTURE)
            match = LAYER.match(line)
            if line.startswith("whole sprite: "):
                whole = line
            elif match:
                layer = match.groupdict()
                shader = re.search(r", shader ([^,]+)", layer["rest"])
                layer["shader"] = shader[1] if shader else None
                bends = re.search(r", bends ([^,]+)", layer["rest"])
                layer["bends"] = bends[1] if bends else None
                if shader and shader[1] not in DRAWN_SHADERS | STENCILS or "own shader" in layer["rest"]:
                    self.problems[f"drawn without its shader: {line}"].add(species)
                layers.append(layer)
            elif line.endswith(": colours not compared"):
                self.problems["not drawn: markings of severed limbs with colours not compared"].add(species)
            elif not line.endswith(EMPTY) and not line.startswith("called: ") and line != "over the markings:":
                self.problems[f"not drawn: {line}"].add(species)
        return layers, whole

    def size(self, looks, species):
        """The canvas that everything fits on."""
        most = SMALLEST_CANVAS
        for layers, whole in (self.layers(lines, species) for title, lines in looks.items() if title not in NO_LOOKS):
            for layer in layers:
                if about := rsi(self.textures / layer["path"]):
                    scale = max(pair(whole, "scale", (1, 1))) * max(pair(layer["rest"], "scale", (1, 1)))
                    most = max(most, max(about[0]) * scale)
        return int(-(-most // 32) * 32)

    def draw(self, lines, size, species, dark=None):
        """The four sides of a look in the light, and in the dark when asked for or when something glows."""
        dark = glows(lines) if dark is None else dark
        key = (size, dark, tuple(line for line in lines if not line.endswith(EMPTY)))
        if key not in self.known:
            layers, whole = self.layers(lines, species)
            self.known[key] = [
                np.concatenate([self.side(layers, whole, size, side, light, species) for side in range(4)], axis=1)
                for light in ([1, DARKNESS] if dark else [1])
            ]
        return self.known[key]

    def side(self, layers, whole, size, direction, light, species):
        canvas = np.empty((size, size, 3))
        canvas[:] = to_linear(np.array(BACKGROUND) / 255) * light
        if "invisible" in whole:
            return to_picture(canvas)

        bends = {layer["bends"]: layer for layer in layers if layer["bends"]}
        size_all, colour_all = pair(whole, "scale", (1, 1)), colour_in(whole)
        for layer in layers:
            if layer["bends"] or layer["shader"] in STENCILS:
                continue
            image = self.look_up(layer, direction, species)
            if image is None:
                continue
            if (by := bends.get(layer["name"])) and (shape := self.look_up(by, direction, species)) is not None:
                image = bend(image, shape)

            scale, offset = pair(layer["rest"], "scale", (1, 1)), pair(layer["rest"], "offset", (0, 0))
            ys, xs, inside = places(size, *image.shape[:2], (scale[0] * size_all[0], scale[1] * size_all[1]),
                                    (offset[0] * size_all[0], offset[1] * size_all[1]))
            image = image[ys, xs]
            colour = colour_in(layer["rest"]) * colour_all
            alpha = (image[..., 3] * colour[3] * inside)[..., None]
            lit = 1 if GLOWING.search(layer["rest"]) else light
            canvas = canvas * (1 - alpha) + to_linear(image[..., :3]) * colour[:3] * lit * alpha
        return to_picture(canvas)

    def look_up(self, layer, direction, species):
        image = picture(self.textures / layer["path"], layer["state"], direction)
        if image is None:
            self.problems[f"no such picture: {layer['path']} {layer['state']}"].add(species)
        return image


def sheet(entries, columns, zoom):
    """Puts pictures under their titles, in columns. An entry is a title and a list of rows of pictures."""
    if not entries:
        return None
    width = max(sum(p.shape[1] for p in row) for _, rows in entries for row in rows) * zoom + 8
    heights = [16 + sum(row[0].shape[0] * zoom + 2 for row in rows) for _, rows in entries]
    lines = [range(i, min(i + columns, len(entries))) for i in range(0, len(entries), columns)]
    out = Image.new("RGB", (width * min(columns, len(entries)), sum(max(heights[i] for i in line) for line in lines)), (30, 30, 34))
    top = 0
    for line in lines:
        for column, i in enumerate(line):
            title, rows = entries[i]
            box = Image.new("RGB", (width - 8, heights[i]), (30, 30, 34))
            ImageDraw.Draw(box).text((3, 2), title, fill=(230, 230, 230))
            y = 16
            for row in rows:
                strip = Image.fromarray(np.concatenate(row, axis=1))
                box.paste(strip.resize((strip.width * zoom, strip.height * zoom), Image.Resampling.NEAREST), (0, y))
                y += strip.height * zoom + 2
            out.paste(box, (column * width, top))
        top += max(heights[i] for i in line)
    return out


# Comparing

def text_differences(old, new):
    """The lines that are gone and new. A new place that shows nothing doesn't count."""
    gone, more = Counter(old) - Counter(new), Counter(new) - Counter(old)
    changes = [f"- {x}" for x in gone] + [f"+ {x}" for x in more if not x.endswith(EMPTY)]
    if not changes and [x for x in old if x in new] != [x for x in new if x in old]:
        changes = ["the same layers in another order"]
    return tuple(changes)


def compare(old, new):
    """Rows with before, after and the differing pixels, and how many differ in the light and in the dark."""
    rows, count = [], 0
    for before, after in zip(old, new, strict=True):
        differs = (before != after).any(axis=2)
        mark = np.zeros_like(after)
        mark[differs] = (255, 0, 255)
        rows.append([before, after, mark])
        count += int(differs.sum())
    return rows, count


class Folder:
    """The folder for the pictures. Deletes what an earlier run wrote there, and nothing else."""

    def __init__(self, path):
        self.path = path
        written = path / WRITTEN
        if path.exists() and not path.is_dir():
            raise RecordError(f"{path} is not a folder")
        if path.exists() and any(path.iterdir()) and not written.exists():
            raise RecordError(f"{path} has files that this tool did not write. Choose an empty or a new folder.")
        path.mkdir(parents=True, exist_ok=True)
        if written.exists():
            for name in written.read_text(encoding="utf-8").splitlines():
                if name and Path(name).name == name:
                    (path / name).unlink(missing_ok=True)
        written.write_text("", encoding="utf-8")

    def new(self, name):
        # Listed first, so that a run that was stopped can be cleaned up too.
        if (self.path / name).exists():
            raise RecordError(f"{self.path / name} was not written by this tool")
        with (self.path / WRITTEN).open("a", encoding="utf-8") as file:
            file.write(name + "\n")
        return self.path / name

    def save(self, name, image):
        if image is not None:
            image.save(self.new(f"{name}.png"), optimize=True)


def record_files(folder, species):
    if not folder.is_dir():
        raise RecordError(f"{folder} is not a folder")
    files = {f.stem: f for f in sorted(folder.glob("*.txt")) if not f.stem.startswith("_")}
    if not files:
        raise RecordError(f"{folder} has no records")
    return {name: f for name, f in files.items() if not species or name in species}


def draw_all(files, painter, out, zoom, report):
    overview = []
    for name, file in files.items():
        looks = read_looks(file)
        size = painter.size(looks, name)
        same = {}
        for title, lines in looks.items():
            if title in NO_LOOKS or not painter.layers(lines, name)[0]:
                continue
            views = painter.draw(lines, size, name)
            titles, _ = same.setdefault(b"".join(v.tobytes() for v in views), ([], views))
            titles.append(title)
            if title in (next(iter(looks)), f"{DRESSED} (compared with: {next(iter(looks))})"):
                overview.append((f"{name}: {title.split(' (compared')[0]}", [[v] for v in views]))
        out.save(name, sheet([(" = ".join(t.split(" (compared with")[0] for t in titles), [[v] for v in views])
                              for titles, views in same.values()], 3, zoom))
        painter.known.clear()
        report(f"{name}: {len(looks)} looks, {len(same)} different pictures")
    out.save("_all", sheet(overview, 4, 1))


def compare_all(old_files, files, painters, out, zoom, everything, report):
    differs = 0
    for name in sorted(old_files.keys() | files.keys()):
        if name not in files or name not in old_files:
            report(f"{name}: only in the {'old' if name in old_files else 'new'} records")
            differs += 1
            continue
        old, new = read_looks(old_files[name]), read_looks(files[name])
        size = max(painters[0].size(old, name), painters[1].size(new, name))
        entries, causes = [], defaultdict(list)
        for title in list(old) + [t for t in new if t not in old]:
            if title not in new or title not in old:
                causes[f"look only in the {'old' if title in old else 'new'} records",].append(title)
                continue
            rows, pixels = [], 0
            if title not in NO_LOOKS:
                dark = glows(old[title] + new[title])
                rows, pixels = compare(painters[0].draw(old[title], size, name, dark), painters[1].draw(new[title], size, name, dark))
            text = text_differences(old[title], new[title])
            short = title if len(title) < 120 else title[:117] + "..."
            if pixels or everything and rows:
                entries.append((f"{short}: {pixels} pixels differ", rows))
            if pixels or text:
                causes[text or ("the same text, but the picture files differ",)].append(
                    f"{title}: {f'{pixels} pixels differ' if pixels else 'same picture' if rows else 'no picture'}")
        out.save(name, sheet(entries, 1, zoom))
        count = sum(map(len, causes.values()))
        differs += count
        report(f"{name}: {count} of {len(old.keys() | new.keys())} looks differ")
        for cause, titles in causes.items():
            for line in cause:
                report(f"    {line}")
            for i, title in enumerate(titles):
                report(f"        {title}", shown=i < MOST_SHOWN)
            if len(titles) > MOST_SHOWN:
                report(f"        and {len(titles) - MOST_SHOWN} more, listed in _report.txt", written=False)
        for painter in painters:
            painter.known.clear()
    report(f"{differs} looks or species differ." if differs else "No difference.")
    return differs


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--out", type=Path, required=True, help="folder for the pictures: new, empty, or from an earlier run")
    parser.add_argument("--records", type=Path, default=RECORDS, help="records to draw (default: those of this working copy)")
    parser.add_argument("--textures", type=Path, default=TEXTURES, help="their pictures (default: those of this working copy)")
    parser.add_argument("--old-records", type=Path, help="a second set of records, to compare with")
    parser.add_argument("--old-textures", type=Path, help="pictures for the old records (default: the same as for the new)")
    parser.add_argument("--species", nargs="+", metavar="ID", help="only these species (default: all)")
    parser.add_argument("--zoom", type=int, default=2, choices=range(1, 9), help="how much larger to draw (default: 2)")
    parser.add_argument("--all", action="store_true", help="in a comparison, draw the looks without a difference too")
    args = parser.parse_args()
    if args.old_textures and not args.old_records:
        parser.error("--old-textures needs --old-records")

    try:
        for textures in (args.textures, args.old_textures or args.textures):
            if not textures.is_dir():
                raise RecordError(f"{textures} is not a folder")
        files = record_files(args.records, args.species)
        old_files = record_files(args.old_records, args.species) if args.old_records else {}
        if unknown := set(args.species or []) - files.keys() - old_files.keys():
            raise RecordError(f"no records of {', '.join(sorted(unknown))}")
        out = Folder(args.out)
        text = []

        def report(line, shown=True, written=True):
            if written:
                text.append(line)
            if shown:
                print(line, flush=True)

        painters = [Painter(args.old_textures or args.textures), Painter(args.textures)]
        differs = 0
        if args.old_records:
            differs = compare_all(old_files, files, painters, out, args.zoom, args.all, report)
        else:
            draw_all(files, painters[1], out, args.zoom, report)
        problems = defaultdict(set)
        for problem, names in [item for painter in painters for item in painter.problems.items()]:
            problems[problem] |= names
        for problem, names in sorted(problems.items()):
            report(f"{problem} ({', '.join(sorted(names))})")
        out.new("_report.txt").write_text("\n".join(text) + "\n", encoding="utf-8")
    except RecordError as error:
        print(error, file=sys.stderr)
        return 2
    return 1 if differs else 0


if __name__ == "__main__":
    sys.exit(main())
