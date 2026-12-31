# SPDX-License-Identifier: AGPL-3.0-or-later
"""Tests without the files of the game: python3 -m unittest discover -s Website/tools/tests"""

import re
import sys
import tempfile
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from gs_controls import Controls  # noqa: E402
from gs_csharp import CSharp  # noqa: E402
from gs_effects import Effects, seconds  # noqa: E402
from gs_guide import Page, make_pages, number, tree  # noqa: E402
from gs_locale import Locale  # noqa: E402
from gs_markup import (DocumentError, Heading, Item, Mark, Tag, Text, escape_markdown, frontmatter,  # noqa: E402
                       parse_document, parse_rich)
from gs_prototypes import Prototypes, parse_yaml  # noqa: E402
from gs_rich import Keys, RichText, color_class, only_head  # noqa: E402
from gs_sprites import Sprites  # noqa: E402


def prototypes(text):
    return Prototypes(None, raw=[("test.yml", parse_yaml(text))])


def locale(text=""):
    return Locale([("test.ftl", text)])


class NoSprites:
    def entity(self, *args):
        return None

    specifier = entity


def renderer(link=lambda target: None, protos="[]", texts=""):
    """(RichText, Controls, problems) without pictures."""
    problems, words = [], locale(texts)

    def report(kind, text):
        problems.append((kind, text))

    keys = Keys(parse_yaml("- {function: SwapHands, key: Q, mod1: Shift}"), words)
    rich = RichText(keys, NoSprites(), link, lambda *args: "42", report, lambda picture: "")
    controls = Controls(prototypes(protos), words, NoSprites(), rich, report, lambda picture: "", lambda kind, ident: None)
    controls.page = Page("Test", "test", "Test page")
    return rich, controls, problems


class DocumentTest(unittest.TestCase):
    def test_headings_lists_and_text(self):
        nodes = parse_document("<Document>\n# One\nSome text\nin two lines\n\nNext\n- a\n- b\n\n### Three\n</Document>")
        self.assertEqual(nodes[0].children, [Heading(1, "One"), Text("Some text in two lines"), Text("Next"), Item("a"), Item("b"),
                                             Heading(3, "Three")])

    def test_escapes(self):
        self.assertEqual(parse_document(r"1 \< 2 \> 0 \- a\\b \[x\]"), [Text("1 < 2 > 0 - a\\b \\[x\\]")])

    def test_comments_are_skipped(self):
        self.assertEqual(parse_document("<!-- a\n<Box> --> text"), [Text("text")])

    def test_arguments(self):
        node = parse_document('<Box A="1 \\" 2" B=""><X/>t</Box>')[0]
        self.assertEqual((node.name, node.args), ("Box", {"A": '1 " 2', "B": ""}))
        self.assertEqual([type(child) for child in node.children], [Tag, Text])

    def test_errors(self):
        for text in ("<Box>", "<Box></Row>", '<Box A="1>', "<Box A=1/>", "</Box>"):
            with self.subTest(text), self.assertRaises(DocumentError):
                parse_document(text)


class RichTextTest(unittest.TestCase):
    def html(self, markup, **options):
        rich, _, self.problems = renderer(**options)
        return rich.html(markup)

    def test_marks(self):
        pieces, problems = parse_rich('a[color=#ff0000]b[/color][textlink="x \\" y" link="Z"/]')
        self.assertEqual(problems, [])
        self.assertEqual(pieces[1], Mark("color", "#ff0000", {}, False, False))
        self.assertEqual(pieces[4], Mark("textlink", 'x " y', {"link": "Z"}, False, True))

    def test_simple(self):
        self.assertEqual(self.html("[bold]a[/bold] [italic]b[/italic] [color=red]c[/color]"),
                         '<strong>a</strong> <em>b</em> <span class="gs-c-red">c</span>')

    def test_text_cannot_break_the_page(self):
        self.assertEqual(self.html('<script>\\[bold\\] & "x"\n\n# no'), "&lt;script&gt;[bold] &amp; &quot;x&quot;<br># no")
        self.assertEqual(self.html('[textlink="<b>" link="A"/]', link=lambda t: '/x"><b>'), '<a href="/x&quot;&gt;&lt;b&gt;">&lt;b&gt;</a>')

    def test_overlapping_tags(self):
        self.assertEqual(self.html("[bold]a[italic]b[/bold]c[/italic]"), "<strong>a<em>b</em></strong><em>c</em>")

    def test_missing_ends_and_starts(self):
        self.assertEqual(self.html("[bold]a"), "<strong>a</strong>")
        self.assertEqual(self.html("a[/bold]"), "a")
        self.assertEqual(self.problems, [("warning", "[/bold] without a start")])

    def test_links(self):
        self.assertEqual(self.html('[textlink="Jobs" link="Jobs"]', link={"Jobs": "/j/"}.get), '<a href="/j/">Jobs</a>')
        self.assertEqual(self.html('[textlink="Jobs" link="Nowhere"]'), "Jobs")

    def test_keys(self):
        self.assertEqual(self.html('[keybind="SwapHands"/]'), '<kbd class="gs-key" title="Swap Hands">Shift+Q</kbd>')

    def test_heading_in_text(self):
        self.assertEqual(only_head("[bold][head=2]Hi[/head][/bold]"), 2)
        self.assertIsNone(only_head("[head=2]Hi[/head] there"))

    def test_colors(self):
        self.assertEqual([color_class(c) for c in ("#ff0000", "#999999", "#00ff00", "#5b97bc")], ["red", "gray", "green", "blue"])

    def test_escaping_for_markdown(self):
        self.assertEqual(escape_markdown("*a* <b> [c](d)"), r"\*a\* &lt;b&gt; \[c\]\(d\)")
        self.assertEqual(frontmatter('a: "b"\nc'), '"a: \\"b\\" c"')


class ControlsTest(unittest.TestCase):
    def document(self, text, **options):
        _, controls, self.problems = renderer(**options)
        return controls.document(parse_document(text))

    def test_first_heading_is_the_title(self):
        self.assertEqual(self.document("# Test Page\ntext\n\n## Test page"), "<p>text</p>\n\n## Test page\n")

    def test_headings_skip_no_level(self):
        text = self.document("### a\n### b\n<Box># c\n### d\n</Box>\n## e\n### f")
        self.assertEqual(re.findall(r"^#+ \w", text, re.M), ["## a", "## b", "## c", "### d", "### e", "#### f"])

    def test_table_and_box(self):
        text = self.document('<Table Columns="2"><Box>a</Box><Box Orientation="Vertical">b</Box><Box>c</Box></Table>')
        self.assertEqual(text.count("<tr>"), 2)
        self.assertIn('<td><div class="gs-row"><p>a</p></div></td><td><div class="gs-col"><p>b</p></div></td></tr>', text)

    def test_long_words_in_a_table_can_break(self):
        text = self.document('<Table Columns="1"><Box>Damage/Destruction</Box></Table>')
        self.assertIn("Damage/<wbr>Destruction", text)

    def test_heading_in_box_stays_markdown(self):
        self.assertEqual(self.document("<Box># Hi\nyou</Box>"), '<div class="gs-row">\n\n## Hi\n\n<p>you</p>\n\n</div>\n')

    def test_no_picture_gives_the_name(self):
        text = self.document('<GuideEntityEmbed Entity="Thing"/>', protos="- {type: entity, id: Thing, name: <thing>}")
        self.assertEqual(text, '<figure class="gs-embed"><figcaption>&lt;thing&gt;</figcaption></figure>\n')

    def test_problems_are_reported(self):
        self.document('<GuideEntityEmbed Entity="Nothing"/><Strange/><GuideReagentEmbed Reagent="No"/>')
        self.assertEqual(self.problems, [("error", "no entity Nothing"), ("error", "unknown tag <Strange>"), ("error", "no reagent No")])

    def test_texts_of_the_game_cannot_break_the_page(self):
        keys = ("guidebook-microwave-ingredients-header", "guidebook-microwave-cook-time-header", "guidebook-microwave-cook-time",
                "research-console-prereqs-list-start", "research-console-unlocks-list-start", "research-console-cost",
                "research-console-tier-discipline-info", "guidebook-plant-produce", "guidebook-plant-grinding", "guidebook-plant-mutates-to",
                "guidebook-plant-mutates-from", "guidebook-plant-grown", "guidebook-plant-growth-stage", "bad")
        text = self.document(
            '<GuideMicrowaveEmbed Recipe="R"/><GuideTechDisciplineEmbed Discipline="D"/><GuidePlantListEmbed/>',
            texts="\n".join(f"{key} = <script>{number}</script>" for number, key in enumerate(keys)), protos="""
- {type: entity, id: A, name: bad, components: [{type: PlantData, name: bad, productPrototypes: [B], mutationPrototypes: [B, A]},
    {type: PlantChemicals, chemicals: {Water: {}}}]}
- {type: entity, id: B, name: bad}
- {type: reagent, id: Water, name: bad}
- {type: microwaveMealRecipe, id: R, result: B, solids: {B: 1}, reagents: {Water: 1}}
- {type: techDiscipline, id: D, name: bad, color: red}
- {type: technology, id: T, name: bad, discipline: D, technologyPrerequisites: [T], genericUnlocks: [{unlockDescription: bad}]}
""")
        self.assertEqual([problem for problem in self.problems if problem[0] == "error"], [])
        self.assertNotIn("<script", text)
        self.assertEqual({int(found) for found in re.findall(r"&lt;script&gt;(\d+)&lt;/script&gt;", text)}, set(range(len(keys))))

    def test_ids_are_unique(self):
        page = Page("A", "a", "A")
        self.assertEqual((page.show("reagent", "Iron"), page.show("reagent", "Iron")), (' id="reagent-iron"', ""))


class SpritesTest(unittest.TestCase):
    PROTOS = prototypes("""
- type: entity
  id: Airlock
  components:
  - {type: Airlock}
  - {type: Appearance}
  - {type: Weldable}
  - {type: WiresVisuals}
  - type: Sprite
    layers:
    - {state: closed, map: ["enum.DoorVisualLayers.Base"]}
    - {state: closed_unlit, map: ["enum.DoorVisualLayers.BaseUnlit"], visible: true}
    - {state: welded, map: ["enum.WeldableLayers.BaseWelded"]}
    - {state: bolted, map: ["enum.DoorVisualLayers.BaseBolted"]}
    - {state: emergency, map: ["enum.DoorVisualLayers.BaseEmergencyAccess"]}
    - {state: panel_open, map: ["enum.WiresVisualLayers.MaintenancePanel"]}
- type: entity
  id: Machine
  components:
  - {type: Appearance}
  - {type: WiresVisuals}
  - type: Sprite
    layers: [{state: machine}, {state: light, map: ["enum.PowerDeviceVisualLayers.Powered"]},
             {state: panel, map: ["enum.WiresVisualLayers.MaintenancePanel"]}]
- type: entity
  id: Vessel
  parent: Machine
  components:
  - {type: WiresVisuals, visibleWhenClosed: true}
- type: entity
  id: Poster
  components:
  - type: Sprite
    layers: [{state: panel, map: ["enum.WiresVisualLayers.MaintenancePanel"]}]
""")

    def drawn(self, ident, states=None):
        drawn, sprites = [], Sprites(".", self.PROTOS, ".")

        def layer(data, base, direction):
            if data.get("visible", "true") == "true":
                drawn.append(data["state"])

        sprites._layer = layer
        sprites.entity(ident, states=states)
        return drawn

    def test_doors_and_machines_are_closed(self):
        self.assertEqual(self.drawn("Airlock"), ["closed"])
        self.assertEqual(self.drawn("Machine"), ["machine", "light"])

    def test_what_the_game_shows_stays(self):
        self.assertEqual(self.drawn("Vessel"), ["machine", "light", "panel"])
        self.assertEqual(self.drawn("Poster"), ["panel"])
        self.assertEqual(self.drawn("Airlock", {"enum.WeldableLayers.BaseWelded": "welded"}), ["closed", "welded"])


class PrototypesTest(unittest.TestCase):
    def setUp(self):
        self.protos = prototypes("""
- type: entity
  abstract: true
  id: A
  name: a
  components:
  - {type: Sprite, state: a, color: red}
  - {type: OnlyA}
- type: entity
  id: B
  description: b
  components:
  - {type: Sprite, state: b, sprite: b.rsi}
- type: entity
  parent: [A, B]
  id: C
  components:
  - {type: Sprite, scale: 2}
  - type: Trigger
    effect: !type:Boom {size: 3}
""")

    def test_first_parent_wins(self):
        self.assertEqual(self.protos.errors, [])
        sprite = self.protos.component("C", "Sprite")
        self.assertEqual({k: sprite[k] for k in ("state", "color", "sprite", "scale")},
                         {"state": "a", "color": "red", "sprite": "b.rsi", "scale": "2"})
        self.assertEqual((self.protos.get("entity", "C")["name"], self.protos.get("entity", "C")["description"]), ("a", "b"))
        self.assertIn("OnlyA", self.protos.components("C"))

    def test_abstract(self):
        self.assertEqual(self.protos.ids("entity"), ["B", "C"])
        self.assertTrue(self.protos.is_abstract("entity", "A"))
        self.assertFalse(self.protos.is_abstract("entity", "C"))

    def test_type_tags(self):
        self.assertEqual(self.protos.component("C", "Trigger")["effect"], {"!type": "Boom", "size": "3"})


class LocaleTest(unittest.TestCase):
    def test_choices(self):
        texts = locale("a = { $n ->\n    [1] one\n   *[other] { $n } things\n}\nb = { a } and { $x }\n")
        self.assertEqual((texts.get("a", n=1), texts.get("a", n=3)), ("one", "3 things"))
        self.assertEqual(texts.get("nothing"), "nothing")


class EffectsTest(unittest.TestCase):
    def test_damage_of_a_group_is_shared(self):
        effects = Effects(prototypes("- {type: damageGroup, id: Brute, name: x, damageTypes: [Blunt, Slash, Piercing]}"), locale())
        self.assertEqual(effects.damage({"groups": {"Brute": "-1"}, "types": {"Heat": "2"}}),
                         {"Heat": 2, "Blunt": -0.33, "Slash": -0.33, "Piercing": -0.34})

    def test_unknown_effects_are_noticed(self):
        effects = Effects(prototypes("[]"), locale())
        self.assertIsNone(effects.effect({"!type": "SomethingNew"}))
        self.assertEqual(effects.unknown, {"SomethingNew"})

    def test_times(self):
        self.assertEqual([seconds("2.5"), seconds("3s"), seconds("2m"), seconds(None, 4)], [2.5, 3, 120, 4])


class CodeTest(unittest.TestCase):
    def test_defaults(self):
        with tempfile.TemporaryDirectory() as folder:
            path = Path(folder) / "Content.Shared"
            path.mkdir()
            (path / "Limits.cs").write_text("public static class Limits {\n public const float Base = 1_000f;\n}")
            (path / "PumpComponent.cs").write_text(
                "public sealed partial class PumpComponent : Component\n{\n    [DataField(\"top\"), GuidebookData]\n"
                "    public float Max = Limits.Base * 2 + 1;\n    [DataField]\n    public float Odd = Compute();\n}")
            code = CSharp(folder)
            protos = prototypes("- {type: entity, id: P, components: [{type: Pump}]}\n"
                                "- {type: entity, id: Q, components: [{type: Pump, top: 7}]}")
            self.assertEqual([code.value(protos, "P", "Pump", "Max"), code.value(protos, "Q", "Pump", "Max")], [2001, 7])
            self.assertIsNone(code.value(protos, "P", "Pump", "Odd"))

    def test_formats(self):
        self.assertEqual([number(1234.5, "N0"), number(0.15, "P0"), number(293.15)], ["1,234", "15%", "293.15"])


class GuideTest(unittest.TestCase):
    ENTRIES = {"A": {"name": "z", "children": ["Same", "B"]}, "C": {"name": "b", "children": ["Same"]},
               "B": {"name": "b", "priority": "-1"}, "Same": {"name": "a"}}

    def test_roots_and_order(self):
        roots, children = tree(self.ENTRIES, locale())
        self.assertEqual((roots, children["A"]), (["C", "A"], ["B", "Same"]))

    def test_addresses(self):
        problems = []
        pages = make_pages({"SpaceLaw": {}, "Space Law": {}, "Other": {}}, locale(), lambda *problem: problems.append(problem))
        self.assertEqual(len({page.slug for page in pages.values()}), 3)
        self.assertEqual([kind for kind, _ in problems].count("error"), 1)
        self.assertTrue(all(re.fullmatch(r"[a-z0-9-]+", page.slug) for page in pages.values()))


if __name__ == "__main__":
    unittest.main()
