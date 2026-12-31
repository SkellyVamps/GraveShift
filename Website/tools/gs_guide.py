# SPDX-License-Identifier: AGPL-3.0-or-later
"""The guidebook: which entries there are, their order, their links and their pages."""

import re
from pathlib import Path

from gs_controls import Controls
from gs_csharp import CSharp
from gs_locale import Locale
from gs_markup import DocumentError, Heading, Item, Text, escape_html, frontmatter, parse_document, walk
from gs_prototypes import Prototypes, num, parse_yaml, seq
from gs_rich import Keys, RichText
from gs_sprites import Sprites, slugify

BASE = "/GraveShift"
EDIT = "https://github.com/SkellyVamps/GraveShift/edit/master/Resources"
SPRITE_FOLDER = "generated/sprites"
DESCRIPTION_LENGTH = 155

# The entry with the rules the server uses if nobody changed server.rules_file. The other sets of rules in the repository
# are for other servers: their pages say so and aren't in the menu.
RULES = "DefaultRuleset"
OTHER_RULES = ("MRPRules", "NRPRuleset")


class Page:
    def __init__(self, ident, slug, title):
        self.ident, self.slug, self.title = ident, slug, title
        self.anchors = {}
        self.start()

    def start(self):
        """Before each round of drawing. `anchors` stays: the second round links to what the first one found."""
        self.headed = False
        self._given = set()

    def name_rule(self, nodes):
        """Rules only have a number as their name ("R15"). A page needs to say what it is about: add its heading."""
        first = next((node.text for node in walk(nodes) if isinstance(node, Heading)), "")
        about = re.sub(r"^(?:\w+ )?Rule \w+\s*[-:]\s*", "", first)
        if re.fullmatch(r"[A-Z]\d+", self.title) and about != first:
            self.title = f"{self.title}: {about.rstrip(".")}"

    def show(self, kind, ident):
        """The id attribute for something this page shows. Empty the second time: an id has to be unique."""
        if (kind, ident) in self._given:
            return ""
        self._given.add((kind, ident))
        self.anchors[kind, ident] = slugify(f"{kind}-{ident}")
        return f' id="{self.anchors[kind, ident]}"'


class Guide:
    """Everything together. `problems` has (kind, entry, text); kind is error, warning or left out."""

    def __init__(self, repo, pictures):
        self.repo = Path(repo)
        self.protos = Prototypes(self.repo)
        self.texts = Locale.from_repo(self.repo)
        self.sprites = Sprites(self.repo, self.protos, pictures)
        self.code = CSharp(self.repo)
        self.problems = []
        self._current = ""
        for error in self.protos.errors + self.texts.errors:
            self.report("error", error)
        self.entries = dict(self.protos.all("guideEntry"))
        self.pages = make_pages(self.entries, self.texts, self.report)
        self._loose = {}
        for ident in self.entries:
            self._loose.setdefault(re.sub(r"\s", "", ident).casefold(), ident)
        keys = parse_yaml((self.repo / "Resources/keybinds.yml").read_text(encoding="utf-8-sig"))
        self.rich = RichText(Keys(keys["binds"], self.texts), self.sprites, self.link, self.protodata, self.report,
                             lambda picture: f"{BASE}/{SPRITE_FOLDER}/{picture.file}")
        self.controls = Controls(self.protos, self.texts, self.sprites, self.rich, self.report, self.rich.picture_url,
                                 self.reference)

    def report(self, kind, text):
        entry = kind, self._current, text
        if entry not in self.problems:
            self.problems.append(entry)

    # Links

    def reference(self, kind, ident):
        """Where a page shows this chemical, recipe or plant. The page we are on comes first."""
        page = self.controls.page
        if page and (kind, ident) in page.anchors:
            return "#" + page.anchors[kind, ident]
        for other in self.pages.values():
            if (kind, ident) in other.anchors:
                return f"{BASE}/guide/{other.slug}/#{other.anchors[kind, ident]}"
        return None

    def link(self, target):
        """The address of a [textlink]: an entry, or something that is shown on a page."""
        if not target:
            self.report("warning", "[textlink] without a link")
            return None
        # Some links in the game have a space too many and lead nowhere there.
        page = self.pages.get(target) or self.pages.get(self._loose.get(re.sub(r"\s", "", target).casefold()))
        if page:
            return f"{BASE}/guide/{page.slug}/"
        address = next(filter(None, (self.reference(kind, target) for kind in ("reagent", "plant", "recipe", "technology"))), None)
        if not address:
            self.report("warning", f"link to nothing: {target}")
        return address

    def protodata(self, entity, component, member, style):
        if not self.protos.exists("entity", entity):
            self.report("error", f"no entity {entity}")
            return "(see it in the game)"
        value = self.code.value(self.protos, entity, component, member)
        if value is None:
            self.report("warning", f"no value for {component}.{member} of {entity}")
            return "(see it in the game)"
        return number(value, style)

    # Pages

    def render(self):
        """slug -> Markdown of all pages. Two rounds: links need to know what the other pages show."""
        documents = {}
        for ident, entry in self.entries.items():
            self._current = ident
            try:
                documents[ident] = parse_document((self.repo / "Resources" / entry["text"].lstrip("/")).read_text(encoding="utf-8-sig"))
            except (DocumentError, OSError, KeyError) as error:
                self.report("error", f"{entry.get('text')}: {error}")
                documents[ident] = []
            self.pages[ident].name_rule(documents[ident])
        result = {}
        before = list(self.problems)
        for _ in range(2):
            self.problems = list(before)
            self.controls.counts = {}
            for ident, nodes in documents.items():
                page = self.pages[ident]
                page.start()
                self._current, self.controls.page = ident, page
                body = self.controls.document(nodes)
                result[page.slug] = self.head(ident, nodes) + self.warning(ident) + body
        self._current = ""
        for unknown in sorted(self.controls.effects.unknown):
            self.report("error", f"no text for the effect {unknown}")
        return result

    def head(self, ident, nodes):
        page, path = self.pages[ident], self.entries[ident].get("text", "")
        return "\n".join(["---", f"title: {frontmatter(page.title)}", f"description: {frontmatter(self.describe(page, nodes))}",
                          f"editUrl: {frontmatter(EDIT + '/' + path.lstrip('/').replace(' ', '%20'))}", "---", "", ""])

    def warning(self, ident):
        if ident not in OTHER_RULES and not any(ident in seq(self.entries.get(other, {}).get("children")) for other in OTHER_RULES):
            return ""
        rules = self.pages.get(RULES)
        link = f'<a href="{BASE}/guide/{rules.slug}/">{escape_html(rules.title)}</a>' if rules else "the server rules"
        return ('<div class="gs-note"><p>These aren\'t the rules of The Grave Yard Shift. They come with the game for other '
                f"servers. Ours are here: {link}.</p></div>\n\n")

    def describe(self, page, nodes):
        """The first sentences, for search engines and previews."""
        words = ""
        for node in walk(nodes):
            if isinstance(node, (Text, Item)):
                words += " " + self.rich.plain(node.markup)
            elif isinstance(node, Heading) and words:
                break
            if len(words) > DESCRIPTION_LENGTH:
                break
        words = words.strip()
        if len(words) < 20:
            return f"{page.title}: a page of the guidebook of The Grave Yard Shift."
        if len(words) <= DESCRIPTION_LENGTH:
            return words
        return words[:DESCRIPTION_LENGTH].rsplit(" ", 1)[0].rstrip(",;:.") + "..."

    # Menu

    def sidebar(self):
        roots, children = tree(self.entries, self.texts)
        seen = set(OTHER_RULES)

        def item(ident):
            if ident in seen:
                return None
            seen.add(ident)
            page = self.pages[ident]
            link = {"label": page.title, "link": f"/guide/{page.slug}/"}
            inside = [entry for entry in map(item, children[ident]) if entry]
            if not inside:
                return link
            return {"label": page.title, "collapsed": True, "items": [{**link, "label": "Overview"}] + inside}

        return [entry for entry in map(item, roots) if entry]


def make_pages(entries, texts, report=lambda kind, text: None):
    """id -> Page. Every page has its own address, made from the id so that it stays when the title changes."""
    pages, used = {}, {}
    for ident in sorted(entries):
        slug = slugify(ident)
        if slug in used:
            report("error", f"{ident} and {used[slug]} have the same address {slug}")
            count = 2
            while f"{slug}-{count}" in used:
                count += 1
            slug = f"{slug}-{count}"
        used[slug] = ident
        name = entries[ident].get("name", ident)
        if not texts.has(name):
            report("warning", f"{ident} has no name")
        pages[ident] = Page(ident, slug, texts.get(name))
    return pages


def tree(entries, texts):
    """(roots, id -> children), in the order of the game: priority, then name. A root is nobody's child."""
    def ordered(idents):
        return sorted(dict.fromkeys(i for i in idents if i in entries),
                      key=lambda i: (num(entries[i].get("priority")), texts.get(entries[i].get("name", i)).casefold()))

    children = {ident: ordered(seq(entry.get("children"))) for ident, entry in entries.items()}
    inside = {child for idents in children.values() for child in idents}
    return ordered(ident for ident in entries if ident not in inside), children


def number(value, style=None):
    """Like the number formats N0 and P0 of C#."""
    found = re.fullmatch(r"([NPF])(\d*)", style or "")
    if not found:
        return f"{value:.7g}"
    digits = int(found[2] or 2)
    if found[1] == "P":
        return f"{value * 100:,.{digits}f}%"
    return f"{value:,.{digits}f}" if found[1] == "N" else f"{value:.{digits}f}"
