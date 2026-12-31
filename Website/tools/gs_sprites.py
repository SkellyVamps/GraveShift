# SPDX-License-Identifier: AGPL-3.0-or-later
"""Draws the game's pictures (RSI folders and single textures) and remembers who made them.

    sprites = Sprites(repo, protos, output_folder)
    picture = sprites.entity("Crowbar")     # Picture(file, width, height), or None
    picture = sprites.specifier({"sprite": "Objects/Tools/crowbar.rsi", "state": "icon"}, "some-name")
    sprites.credits()                       # where every saved picture comes from, with licence and authors

A picture is the first frame, seen from the south, cut to its visible part. Width and height are for a scale of 1. There
is no picture (and a line in `sprites.failed`) when we can't be sure that it would look like the one in the game.
"""

import hashlib
import json
import re
from collections import namedtuple
from pathlib import Path

from PIL import Image, ImageChops, ImageColor

from gs_prototypes import TYPE, flag, num, parse_yaml, seq

Picture = namedtuple("Picture", "file width height")

DIRECTIONS = ["south", "north", "east", "west", "south-east", "south-west", "north-east", "north-west"]
PIXELS_PER_TILE = 32
WHITE = (255, 255, 255, 255)


class SpriteError(Exception):
    pass


def parse_color(text):
    """A colour from a prototype as (r, g, b, a)."""
    if not text:
        return WHITE
    try:
        return ImageColor.getcolor(str(text).strip().lower(), "RGBA")
    except ValueError:
        raise SpriteError(f"unknown colour {text}") from None


def vector(text, default=(0.0, 0.0)):
    if not text:
        return default
    x, _, y = str(text).partition(",")
    return float(x), float(y or x)


def direction_of(degrees):
    """The side one sees when the guidebook turns an entity by this angle."""
    return ["south", "south-east", "east", "north-east", "north", "north-west", "west", "south-west"][
        round(float(degrees or 0) / 45) % 8]


def slugify(text):
    text = re.sub(r"([a-z0-9])([A-Z])", r"\1-\2", str(text))
    text = re.sub(r"([A-Z]+)([A-Z][a-z])", r"\1-\2", text)
    return re.sub(r"[^a-z0-9]+", "-", text.lower()).strip("-")


class Sprites:
    def __init__(self, repo, protos, output):
        self.textures = Path(repo) / "Resources" / "Textures"
        self.protos = protos
        self.output = Path(output)
        self.failed = {}
        self._meta = {}
        self._sheets = {}
        self._entities = {}
        self._names = {}
        self._saved = {}
        self._attributions = {}

    # Files

    def _path(self, path):
        text = str(path).replace("\\", "/")
        return text.removeprefix("/").removeprefix("Textures/").rstrip("/")

    def _load(self, relative):
        if relative not in self._sheets:
            file = self.textures / relative
            if not file.is_file():
                raise SpriteError(f"{relative} doesn't exist")
            with Image.open(file) as image:
                self._sheets[relative] = image.convert("RGBA")
        return self._sheets[relative]

    def meta(self, rsi):
        if rsi not in self._meta:
            file = self.textures / rsi / "meta.json"
            if not file.is_file():
                raise SpriteError(f"{rsi} doesn't exist")
            data = json.loads(file.read_text(encoding="utf-8-sig"))
            data["by_name"] = {state["name"]: state for state in data["states"]}
            self._meta[rsi] = data
        return self._meta[rsi]

    def has_state(self, rsi, state):
        try:
            return state in self.meta(self._path(rsi))["by_name"]
        except SpriteError:
            return False

    def frame(self, rsi, state, direction="south", last=False):
        """The first (or last) frame of a state."""
        rsi = self._path(rsi)
        meta = self.meta(rsi)
        entry = meta["by_name"].get(state)
        if entry is None:
            raise SpriteError(f"{rsi} has no state {state}")
        sheet = self._load(f"{rsi}/{state}.png")
        width, height = meta["size"]["x"], meta["size"]["y"]
        count = entry.get("directions", 1)
        wanted = DIRECTIONS.index(direction)
        if wanted >= count:
            wanted = DIRECTIONS.index(direction.split("-")[1]) if count == 4 and "-" in direction else 0
        delays = entry.get("delays") or [[1]] * count
        index = sum(len(delays[i]) for i in range(wanted)) + (len(delays[wanted]) - 1 if last else 0)
        columns = max(1, sheet.width // width)
        x, y = index % columns * width, index // columns * height
        return sheet.crop((x, y, x + width, y + height))

    def texture(self, path):
        path = self._path(path)
        rsi, dot, state = path.partition(".rsi/")
        if dot:
            return self.frame(rsi + ".rsi", state.removesuffix(".png"))
        return self._load(path)

    # Drawing

    def _layer(self, layer, base, direction):
        """(image, sources) of a sprite layer, or None if there is nothing to see."""
        if not flag(layer.get("visible"), True) or layer.get("copyToShaderParameters"):
            return None
        if layer.get("texture"):
            image, source = self.texture(layer["texture"]), self._path(layer["texture"]).partition(".rsi/")
            source = source[0] + ".rsi" if source[1] else source[0]
        elif layer.get("state"):
            rsi = layer.get("sprite") or base
            if not rsi:
                raise SpriteError("a layer without a picture folder")
            # Things that appear with an animation look like its end most of the time.
            appears = layer["state"].startswith("spawn")
            image, source = self.frame(rsi, layer["state"], direction, last=appears), self._path(rsi)
        else:
            return None

        color = parse_color(layer.get("color"))
        if color != WHITE:
            image = ImageChops.multiply(image, Image.new("RGBA", image.size, color))
        scale = vector(layer.get("scale"), (1.0, 1.0))
        if scale != (1.0, 1.0):
            size = max(1, round(image.width * abs(scale[0]))), max(1, round(image.height * abs(scale[1])))
            image = image.resize(size, Image.Resampling.NEAREST)
            if scale[0] < 0:
                image = image.transpose(Image.Transpose.FLIP_LEFT_RIGHT)
            if scale[1] < 0:
                image = image.transpose(Image.Transpose.FLIP_TOP_BOTTOM)
        turn = self._angle(layer.get("rotation"))
        if turn:
            image = image.rotate(turn, Image.Resampling.NEAREST, expand=True)
        return image, vector(layer.get("offset")), source

    @staticmethod
    def _angle(value):
        """Degrees from "90" or "1.57 rad"."""
        if not value:
            return 0.0
        text = str(value).strip()
        if text.endswith("rad"):
            return round(float(text[:-3]) * 57.29577951308232, 3)
        return float(text)

    @staticmethod
    def _stack(parts):
        """Draws images with an offset in tiles over each other, all centred on the same point."""
        boxes = []
        for image, (x, y), _ in parts:
            left = round(x * PIXELS_PER_TILE - image.width / 2)
            top = round(-y * PIXELS_PER_TILE - image.height / 2)
            boxes.append((left, top, left + image.width, top + image.height))
        left, top = min(b[0] for b in boxes), min(b[1] for b in boxes)
        size = max(b[2] for b in boxes) - left, max(b[3] for b in boxes) - top
        result = Image.new("RGBA", size, (0, 0, 0, 0))
        for (image, _, _), box in zip(parts, boxes):
            result.alpha_composite(image, (box[0] - left, box[1] - top))
        return result

    def _at_rest(self, ident):
        """map key -> whether the game shows the layer when nothing has happened to the thing: nobody opened its panel, welded or bolted
        it. Many prototypes leave these layers visible, because the game hides them as soon as the thing appears. See the
        OnAppearanceChange of WiresVisualizerSystem, WeldableVisualizerSystem, AirlockSystem and FirelockSystem. Doors have no lights
        without power."""
        parts = self.protos.components(ident)
        shown = {}
        if "Appearance" not in parts:
            return shown
        if "WiresVisuals" in parts:
            shown["enum.WiresVisualLayers.MaintenancePanel"] = flag((parts["WiresVisuals"] or {}).get("visibleWhenClosed"))
        if "Weldable" in parts:
            shown["enum.WeldableLayers.BaseWelded"] = False
        if "Airlock" in parts or "Firelock" in parts:
            shown.update({f"enum.DoorVisualLayers.{name}": False for name in ("BaseUnlit", "BaseBolted", "BaseEmergencyAccess")})
        return shown

    def layers(self, sprite, states=None, shown=None):
        """The layers of a Sprite component. By their map key, `shown` shows or hides layers, and `states` sets the state of layers and
        shows them in any case."""
        result = [dict(layer) for layer in seq(sprite.get("layers")) if isinstance(layer, dict)]
        if not result and (sprite.get("state") or sprite.get("texture")):
            result = [{key: sprite[key] for key in ("state", "texture") if sprite.get(key)}]
        for layer in result:
            for key in seq(layer.get("map")):
                if key in (shown or {}):
                    layer["visible"] = str(shown[key]).lower()
        for key, state in (states or {}).items():
            found = [layer for layer in result if key in seq(layer.get("map"))]
            if not found:
                # Like LayerMapReserve: the game adds layers that a prototype doesn't have, on top.
                result.append({"map": [key]})
                found = result[-1:]
            found[0].update(state=state, visible="true")
        return result

    def _smoothing(self, ident, base):
        """What walls, tables and the like look like without neighbours."""
        smooth = self.protos.component(ident, "IconSmooth") or {}
        result = []
        for entry in seq(smooth.get("states")):
            if not isinstance(entry, dict) or not entry.get("base"):
                continue
            kind, rsi = entry.get(TYPE), entry.get("sprite") or base
            if kind in ("CornerSpriteSmoothing", "CardinalCornerSpriteSmoothing"):
                result += [(rsi, entry["base"] + "0", side) for side in DIRECTIONS[:4]]
            elif kind in ("DiagonalSpriteSmoothing", "AltDiagonalSpriteSmoothing", "DirectionSpriteSmoothing"):
                result.append((rsi, entry["base"] + "0", "south"))
        return [(self.frame(rsi, state, side), (0.0, 0.0), self._path(rsi)) for rsi, state, side in result]

    def _is_body(self, ident):
        """Bodies are put together from limbs in the game, their Sprite component has only empty places for them."""
        parts = self.protos.components(ident)
        return "InitialBody" in parts and "HumanoidProfile" in parts

    def _body(self, ident, sprite, direction):
        """The icon of the species, or else its limbs with its usual skin colour. No clothes, no hair."""
        species = self.protos.component(ident, "HumanoidProfile").get("species", "Human")
        proto = self.protos.get("species", species) or {}
        # The icon of the species shows ears, wings and the like. Some only have the one of humans, which would be wrong.
        icon = self.protos.component(proto.get("prototype"), "Icon") or {}
        if icon.get("state") and (species == "Human" or "/Human/" not in icon.get("sprite", "")):
            return [(self.frame(icon["sprite"], icon["state"], direction), (0.0, 0.0), self._path(icon["sprite"]))]
        skin = proto.get("defaultSkinTone")
        if not skin:
            raise SpriteError("the look depends on the character")

        looks = {}
        for organ in (self.protos.component(ident, "InitialBody").get("organs") or {}).values():
            visual = self.protos.component(organ, "VisualOrgan") or {}
            data = visual.get("data")
            if isinstance(data, dict) and data.get("state"):
                color = "#000000" if visual.get("layer", "").endswith(".Eyes") else skin
                looks[visual["layer"]] = {"sprite": data.get("sprite"), "state": data["state"], "color": color}
        if len(looks) < 5:
            raise SpriteError("the body has no limbs to draw")
        parts = [self._layer(looks[key], None, direction)
                 for layer in self.layers(sprite) for key in seq(layer.get("map")) if key in looks]
        return [part for part in parts if part]

    def _computer(self, ident):
        """Computers have their states in a component of their own. The maintenance panel is closed."""
        visuals = self.protos.component(ident, "ComputerVisuals") or {}
        return {f"enum.ComputerVisualLayers.{name}": visuals[f"state{name}"]
                for name in ("Frame", "Keyboard", "Screen", "Keys") if visuals.get(f"state{name}")}

    def draw_entity(self, ident, direction="south", states=None):
        """(image, sources, (scale x, scale y)) of an entity prototype."""
        if self.protos.raw("entity", ident) is None:
            raise SpriteError("the entity doesn't exist")
        sprite = self.protos.component(ident, "Sprite") or {}
        icon = self.protos.component(ident, "Icon") or {}
        base = sprite.get("sprite")

        if self._is_body(ident):
            parts = self._body(ident, sprite, direction)
        else:
            layers = self.layers(sprite, {**self._computer(ident), **(states or {})}, self._at_rest(ident))
            parts = [part for part in (self._layer(layer, base, direction) for layer in layers) if part]
            if not self._visible(parts) and icon.get("state"):
                rsi = icon.get("sprite") or base
                if not rsi:
                    raise SpriteError("an icon without a picture folder")
                parts = [(self.frame(rsi, icon["state"], direction), (0.0, 0.0), self._path(rsi))]
            elif not self._visible(parts):
                parts = self._smoothing(ident, base)

        if not self._visible(parts):
            raise SpriteError("nothing to see without the running game")

        image = self._stack(parts)
        color = parse_color(sprite.get("color"))
        if color != WHITE:
            image = ImageChops.multiply(image, Image.new("RGBA", image.size, color))
        turn = self._angle(sprite.get("rotation"))
        if turn:
            image = image.rotate(turn, Image.Resampling.NEAREST, expand=True)
        return image, sorted({part[2] for part in parts}), vector(sprite.get("scale"), (1.0, 1.0))

    @staticmethod
    def _visible(parts):
        return any(part[0].getchannel("A").getbbox() for part in parts)

    # Saving

    def _save(self, name, image, sources, scale=(1.0, 1.0)):
        box = image.getchannel("A").getbbox()
        if box is None:
            raise SpriteError("the picture is empty")
        image = image.crop(box)
        digest = hashlib.sha256(repr(image.size).encode() + image.tobytes()).hexdigest()
        if digest not in self._saved:
            file = name = slugify(name) or "picture"
            if file in self._names:
                file = f"{name}-{digest[:8]}"
            self._names[file] = digest
            self.output.mkdir(parents=True, exist_ok=True)
            image.save(self.output / f"{file}.png")
            self._saved[digest] = {"file": f"{file}.png", "sources": set()}
        entry = self._saved[digest]
        entry["sources"].update(sources)
        return Picture(entry["file"], image.width * abs(scale[0]), image.height * abs(scale[1]))

    def _attempt(self, name, draw):
        try:
            return self._save(name, *draw())
        except SpriteError as error:
            self.failed.setdefault(name, str(error))
            return None

    def entity(self, ident, rotation=0, states=None):
        direction = direction_of(rotation)
        key = ident, direction, tuple(sorted((states or {}).items()))
        if key not in self._entities:
            suffix = "".join(f"-{state}" for state in (states or {}).values())
            name = ident + suffix + ("" if direction == "south" else f"-{direction}")
            self._entities[key] = self._attempt(name, lambda: self.draw_entity(ident, direction, states))
        return self._entities[key]

    def specifier(self, value, name):
        """A picture from a prototype field: a texture path, {sprite, state} or {entity}."""
        if isinstance(value, dict) and value.get("entity"):
            return self.entity(value["entity"])

        def draw():
            if isinstance(value, dict) and value.get("sprite") and value.get("state"):
                rsi = self._path(value["sprite"])
                return self.frame(rsi, value["state"]), [rsi]
            if isinstance(value, str) and value:
                path = self._path(value)
                return self.texture(path), [path.partition(".rsi/")[0] + ".rsi" if ".rsi/" in path else path]
            raise SpriteError("no picture")

        return self._attempt(name, draw)

    # Credits

    def source_credit(self, path):
        """Licence and authors of an RSI folder or a texture."""
        if path.endswith(".rsi"):
            meta = self.meta(path)
            return {"path": path, "license": meta.get("license", ""), "copyright": meta.get("copyright", "")}
        folder = self.textures / Path(path).parent
        if folder not in self._attributions:
            file = folder / "attributions.yml"
            self._attributions[folder] = seq(parse_yaml(file.read_text(encoding="utf-8-sig"))) if file.is_file() else []
        for entry in self._attributions[folder]:
            if Path(path).name in seq(entry.get("files")):
                return {"path": path, "license": entry.get("license", ""), "copyright": entry.get("copyright", ""),
                        "source": entry.get("source", "")}
        return {"path": path, "license": "", "copyright": ""}

    def credits(self):
        return [{"file": entry["file"], "sources": [self.source_credit(path) for path in sorted(entry["sources"])]}
                for entry in sorted(self._saved.values(), key=lambda entry: entry["file"])]


def scaled(picture, scale):
    """Width and height for the page, in whole pixels."""
    factor = num(scale, 1.0)
    return max(1, round(picture.width * factor)), max(1, round(picture.height * factor))
