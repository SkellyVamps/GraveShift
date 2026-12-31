# SPDX-License-Identifier: AGPL-3.0-or-later
"""Draws the controls of guidebook documents (<Box>, <GuideEntityEmbed>, <GuideReagentEmbed>...) as HTML.

Blocks are HTML without empty lines, each starting with a tag that Markdown takes as HTML, so nothing in a text of the
game can end it. Only headings are Markdown: that way they get into the table of contents.
"""

import re

from gs_effects import NO_MAXIMUM, Effects
from gs_markup import Heading, Item, Text, escape_html, escape_markdown
from gs_prototypes import TYPE, flag, num, seq, tidy
from gs_rich import color_code, only_head
from gs_sprites import scaled, slugify

DISCONNECTED = {"VoiceChatStatusCard", "VoiceChatConnectPanel", "NewsPanel", "NewsHazardStripe", "NewsSevenSegment",
                "NewsButton", "NewsOpenButton", "NewsFact"}


class Controls:
    """`page` is where we are: it has .slug, .title, .anchors (a set) and is told what is shown with page.show(kind, id)."""

    def __init__(self, protos, texts, sprites, rich, report, picture_url, reference):
        self.protos = protos
        self.texts = texts
        self.sprites = sprites
        self.rich = rich
        self.report = report
        self.picture_url = picture_url
        self.reference = reference  # (kind, id) -> address or None
        self.effects = Effects(protos, texts)
        self.page = None
        self.counts = {}
        self._reactions = self._by_product()
        self._sources = None

    # Documents

    def document(self, nodes):
        """The Markdown of a whole page."""
        return _in_steps("\n\n".join(self.blocks(nodes))) + "\n"

    def blocks(self, nodes):
        result, items = [], []

        def end_list():
            if items:
                result.append("<ul>" + "".join(f"<li>{item}</li>" for item in items) + "</ul>")
                items.clear()

        for node in nodes:
            if isinstance(node, Item):
                items.append(self.rich.html(node.markup))
                continue
            end_list()
            if isinstance(node, Heading):
                result.extend(self.heading(node.level, node.text))
            elif isinstance(node, Text):
                level = only_head(node.markup)
                if level:
                    result.extend(self.heading(level, self.rich.plain(node.markup)))
                    continue
                text = self.rich.html(node.markup)
                if text:
                    result.append(f"<p>{text}</p>")
            else:
                self.counts[node.name] = self.counts.get(node.name, 0) + 1
                result.extend(self.tag(node))
        end_list()
        return result

    def heading(self, level, text):
        if not self.page.headed and text.casefold().strip(" :!.") == self.page.title.casefold().strip(" :!."):
            self.page.headed = True
            return []  # The page has its title already.
        self.page.headed = True
        return ["#" * (level + 1) + " " + escape_markdown(text)]

    def container(self, name, attributes, blocks):
        """An element with blocks inside. Markdown headings need the empty lines around them."""
        blocks = [block for block in blocks if block]
        if any(block.startswith("#") for block in _lines(blocks)):
            return f"<{name}{attributes}>\n\n" + "\n\n".join(blocks) + f"\n\n</{name}>"
        return f"<{name}{attributes}>" + "".join(blocks) + f"</{name}>"

    def tag(self, node):
        method = getattr(self, "tag_" + node.name.lower(), None)
        if method:
            return method(node)
        if node.name in DISCONNECTED:
            self.report("left out", node.name)
            return []
        self.report("error", f"unknown tag <{node.name}>")
        return self.blocks(node.children)

    # Layout

    def tag_document(self, node):
        return self.blocks(node.children)

    def tag_box(self, node):
        blocks = self.blocks(node.children)
        if not blocks:
            return []
        vertical = node.args.get("Orientation") == "Vertical"
        return [self.container("div", f' class="{"gs-col" if vertical else "gs-row"}"', blocks)]

    def tag_colorbox(self, node):
        blocks = self.blocks(node.children)
        color = color_code(node.args.get("Color") or node.args.get("OutlineColor"))
        style = f' class="gs-colorbox" style="--gs-box:{color}"' if color else ' class="gs-box"'
        return [self.container("div", style, blocks)] if blocks else []

    def tag_table(self, node):
        columns = int(num(node.args.get("Columns")))
        if columns < 1:
            self.report("error", "<Table> without Columns")
            columns = 1
        cells = ["\n\n".join(self.blocks([child])) for child in node.children]
        rows = []
        for start in range(0, len(cells), columns):
            row = [self.container("td", "", [cell]) for cell in cells[start:start + columns]]
            rows.append("<tr>" + "".join(row) + "</tr>")
        # "Kidnapping/Hostage" may break after the slash, or wide tables don't fit.
        body = re.sub(r"(?<=[a-z])/(?=[A-Z])(?![^<>]*>)", "/<wbr>", "".join(rows))
        return ['<table class="gs-table" tabindex="0"><tbody>' + body + "</tbody></table>"]

    # Pictures

    def image(self, picture, scale, alt=""):
        width, height = scaled(picture, scale)
        return (f'<img src="{self.picture_url(picture)}" width="{width}" height="{height}" style="width:{width}px" '
                f'alt="{escape_html(alt)}" loading="lazy">')

    def figure(self, ident, caption=None, scale=2, rotation=0, states=None):
        """Picture and name of an entity. Only the name if we can't draw it."""
        if not self.protos.exists("entity", ident):
            self.report("error", f"no entity {ident}")
            return ""
        name = self.texts.entity(self.protos, ident).name
        text = name if caption is None else caption
        picture = self.sprites.entity(ident, rotation, states)
        if not picture:
            return f'<figure class="gs-embed"><figcaption>{escape_html(text or name)}</figcaption></figure>'
        below = f"<figcaption>{self.rich.html(text)}</figcaption>" if text else ""
        return f'<figure class="gs-embed">{self.image(picture, scale, "" if text else name)}{below}</figure>'

    def tag_guideentityembed(self, node):
        if not node.args.get("Entity"):
            self.report("error", "<GuideEntityEmbed> without Entity")
            return []
        figure = self.figure(node.args["Entity"], node.args.get("Caption"), num(node.args.get("Scale"), 2),
                             num(node.args.get("Rotation")))
        return [figure] if figure else []

    def tag_guideautomationslotsembed(self, node):
        found = {}
        for ident in self.protos.ids("entity"):
            if self.protos.component(ident, "AutomationSlots") is not None:
                found.setdefault(self.texts.entity(self.protos, ident).name, ident)
        figures = [self.figure(found[name]) for name in sorted(found, key=str.casefold)]
        return ['<div class="gs-row">' + "".join(figures) + "</div>"]

    # Notes instead of buttons

    def note(self, text):
        return [f'<div class="gs-note"><p>{text}</p></div>']

    def tag_commandbutton(self, node):
        if node.args.get("Command") == "options 2":
            tab = escape_html(self.texts.get(node.args.get("Text", "")))
            return self.note(f"You can change every key in the game: open the options and choose <strong>{tab}</strong>.")
        self.report("left out", f"CommandButton {node.args.get('Command')}")
        return []

    def tag_roleplaylevelnotice(self, node):
        """The game shows the level of the running round here, which a website can't know."""
        address = "/GraveShift/roleplay/"
        if node.args.get("About") == "MediumRule":
            return self.note(f'This rule only counts in rounds at <a href="{address}">medium roleplay</a>. '
                             "The lobby shows the level of each round.")
        return self.note("Rounds are at light or at medium roleplay. The lobby shows which, and a rule marked "
                         f'"MRP Only" only counts at medium. <a href="{address}">More about the two levels</a>.')

    def tag_infolinkbutton(self, node):
        self.report("left out", "InfoLinkButton")
        return []

    # Chemicals

    def _by_product(self):
        result = {}
        for ident, reaction in self.protos.all("reaction"):
            for reagent in reaction.get("products") or {}:
                result.setdefault(reagent, []).append((ident, reaction))
        return result

    def reagent(self, ident):
        """Name of a chemical, as a link if a page shows it."""
        if not self.protos.exists("reagent", ident):
            self.report("error", f"no reagent {ident}")
            return escape_html(ident)
        name, address = escape_html(self.effects.reagent(ident)), self.reference("reagent", ident)
        return f'<a href="{address}">{name}</a>' if address else name

    def amounts(self, contents):
        """`contents` is a list of (reagent, amount)."""
        return ", ".join(f"{self.reagent(ident)} [{tidy(amount)}]" for ident, amount in contents)

    def mixing(self, categories, reaction=None):
        verbs = [self.texts.get(self.protos.get("mixingCategory", c)["verbText"]) for c in categories]
        reaction = reaction or {}
        highest = num(reaction["maxTemp"]) if reaction.get("maxTemp") else NO_MAXIMUM
        return self.rich.html(self.texts.get("guidebook-reagent-recipes-mix-info", verb=self.texts.join_and(verbs),
                                             minTemp=num(reaction.get("minTemp")), maxTemp=highest,
                                             hasMax=bool(reaction.get("maxTemp"))))

    def reaction(self, reaction, category="DummyMix"):
        reactants = [(name, num((data or {}).get("amount"), 1), flag((data or {}).get("catalyst")))
                     for name, data in (reaction.get("reactants") or {}).items()]
        reactants.sort(key=lambda entry: -entry[1])
        products = [(name, num(amount)) for name, amount in (reaction.get("products") or {}).items()]
        kept = [(name, amount) for name, amount, catalyst in reactants if catalyst]
        how = self.mixing(seq(reaction.get("requiredMixerCategories")) or [category], reaction)
        text = f"{self.amounts([entry[:2] for entry in reactants])} → <em>{how}</em> → {self.amounts(products)}"
        if kept:
            text += f" ({self.amounts(kept)} left over)" if products else self.amounts(kept)
        return f'<div class="gs-recipe"><p>{text}</p></div>'

    def solution(self, ident, name):
        """What is in a solution of an entity when it is made."""
        own = self.protos.component(ident, "Solution")
        if own is None or own.get("id") != name:
            own = None
            for inner in seq((self.protos.component(ident, "SolutionManager") or {}).get("solutions")):
                found = self.protos.component(inner, "Solution") if isinstance(inner, str) else None
                if found and found.get("id") == name:
                    own = found
                    break
        return _contents((own or {}).get("solution"))

    def sources(self, reagent):
        """[(sort key, text)] of gases and entities that give a chemical."""
        if self._sources is None:
            self._sources = {}
            for ident, gas in self.protos.all("gas"):
                if gas.get("reagent"):
                    name = self.texts.get(gas["name"])
                    text = f"<strong>{escape_html(name)}</strong> (gas): " + self.mixing(["DummyCondense"])
                    self._sources.setdefault(gas["reagent"], []).append((1, ident, text))
            names = set()
            for ident in self.protos.ids("entity"):
                parts = self.protos.components(ident)
                extract = parts.get("Extractable")
                if extract is None or "BodyPart" in parts or "Pill" in parts:
                    continue
                name = self.texts.entity(self.protos, ident).name
                if name in names:
                    continue
                names.add(name)
                ways = [("DummyJuice", _contents(extract.get("juiceSolution")))]
                if extract.get("grindableSolutionName"):
                    ways.append(("DummyGrind", self.solution(ident, extract["grindableSolutionName"])))
                for way, contents in ways:
                    for made in {entry[0] for entry in contents}:
                        self._sources.setdefault(made, []).append((len(contents), ident, (name, way, contents)))
        result = []
        for count, ident, data in sorted(self._sources.get(reagent, []), key=lambda entry: entry[:2]):
            if not isinstance(data, str):
                name, way, contents = data
                data = f"<strong>{escape_html(name)}</strong>: {self.mixing([way])} → {self.amounts(contents)}"
            result.append((count, ident, data))
        return result

    def reagent_block(self, ident):
        proto = self.protos.get("reagent", ident)
        if not proto:
            self.report("error", f"no reagent {ident}")
            return ""
        texts, name = self.texts, self.effects.reagent(ident)
        color = color_code(proto.get("color")) or "#ffffff"
        parts = [f"<p><strong>{escape_html(name[:1].upper() + name[1:])}</strong></p>"]
        about = [self.rich.html(texts.get(proto["desc"]))] if proto.get("desc") else []
        if proto.get("physicalDesc"):
            about.append(self.rich.html(texts.get("guidebook-reagent-physical-description",
                                                  description=texts.get(proto["physicalDesc"]))))
        about.extend(self.contraband(proto))
        parts.append("<p>" + "<br>".join(about) + "</p>" if about else "")

        reactions = sorted(self._reactions.get(ident, []),
                           key=lambda entry: (num(entry[1].get("priority")), len(entry[1].get("products") or {})))
        recipes = [self.reaction(data) for _, data in reactions if not flag(data.get("source"))]
        if recipes:
            parts.append(_details(texts.get("guidebook-reagent-recipes-header"), "".join(recipes), True))

        groups, plants = self.effects.of_reagent(ident)
        if groups:
            inside = ""
            for group, rate, sentences in groups:
                title = texts.get("guidebook-reagent-effects-metabolism-group-rate", group=group, rate=tidy(rate))
                inside += f"<p>{self.rich.html(title)}</p>" + self._list(sentences)
            parts.append(_details(texts.get("guidebook-reagent-effects-header"), inside))
        if plants:
            title = self.rich.html(texts.get("guidebook-reagent-plant-metabolisms-rate"))
            parts.append(_details(texts.get("guidebook-reagent-plant-metabolisms-header"), f"<p>{title}</p>" + self._list(plants)))

        sources = [(len(data.get("products") or {}), key, self.reaction(data)) for key, data in reactions if flag(data.get("source"))]
        lines = sources + self.sources(ident)
        if lines:
            lines = [entry[2] for entry in sorted(lines, key=lambda entry: entry[:2])]
            inside = "<ul>" + "".join(f"<li>{line}</li>" for line in lines) + "</ul>"
            parts.append(_details(texts.get("guidebook-reagent-sources-header"), inside))
        anchor = self.page.show("reagent", ident)
        return f'<div class="gs-reagent"{anchor} style="--gs-reagent:{color}">' + "".join(parts) + "</div>"

    def _list(self, sentences):
        return "<ul>" + "".join(f"<li>{self.rich.html(text)}</li>" for text in sentences) + "</ul>"

    def contraband(self, proto):
        """What the game says about chemicals not everybody may have."""
        severity = self.protos.get("contrabandSeverity", proto.get("contrabandSeverity") or "")
        allowed = [self.texts.get("contraband-department-plural", department=self.effects.named("department", ident))
                   for ident in seq(proto.get("allowedDepartments"))]
        allowed += [self.texts.get("contraband-job-plural", job=self.effects.named("job", ident))
                    for ident in seq(proto.get("allowedJobs"))]
        if allowed:
            return [self.rich.html(self.texts.get("contraband-examine-text-Restricted-department", type="reagent",
                                                  departments=self.texts.join_and(allowed),
                                                  color=(severity or {}).get("color") or "yellow"))]
        if severity and severity.get("examineText"):
            return [self.rich.html(self.texts.get(severity["examineText"], type="reagent", color=severity.get("color") or "yellow"))]
        return []

    def tag_guidereagentembed(self, node):
        block = self.reagent_block(node.args.get("Reagent", ""))
        return [block] if block else []

    def tag_guidereagentgroupembed(self, node):
        group = node.args.get("Group")
        found = [ident for ident, proto in self.protos.all("reagent")
                 if (proto.get("group") or "Unknown") == group and not self.protos.is_abstract("reagent", ident)]
        if not found:
            self.report("error", f"no reagent has the group {group}")
        return [self.reagent_block(ident) for ident in sorted(found, key=lambda i: self.effects.reagent(i).casefold())]

    # Food

    def small(self, ident, name=None):
        """Small picture and name in one line."""
        if not self.protos.exists("entity", ident):
            self.report("error", f"no entity {ident}")
            return escape_html(ident)
        name = escape_html(name or self.texts.entity(self.protos, ident).name)
        picture = self.sprites.entity(ident)
        return (self.image(picture, 1).replace("<img ", '<img class="gs-tex" ') + " " if picture else "") + name

    def recipe_block(self, ident, recipe):
        result = recipe.get("result")
        if not self.protos.exists("entity", result or ""):
            self.report("error", f"no entity {result} of recipe {ident}")
            return ""
        shown = self.texts.entity(self.protos, result)
        picture = self.sprites.entity(result)
        parts = [f'<p>{self.image(picture, 2) if picture else ""} <strong>{escape_html(shown.name)}</strong></p>']
        if shown.desc:
            parts.append(f"<p>{escape_html(shown.desc)}</p>")

        def ordered(key):
            return sorted(((name, num(amount)) for name, amount in (recipe.get(key) or {}).items()), key=lambda e: -e[1])

        lines = []
        for reagent, amount in ordered("reagents"):
            color = color_code((self.protos.get("reagent", reagent) or {}).get("color")) or "#ffffff"
            lines.append(f'<span style="color:{color}">■</span> {self.reagent(reagent)} × {tidy(amount)}u')
        for stack, amount in ordered("stacks"):
            data = self.protos.get("stack", stack)
            if not data:
                self.report("error", f"no stack {stack}")
                continue
            lines.append(f"{self.small(data['spawn'], self.texts.get(data['name']))} × {tidy(amount)}")
        for solid, amount in ordered("solids"):
            lines.append(f"{self.small(solid)} × {tidy(amount)}")
        parts.append(f'<p>{escape_html(self.texts.get("guidebook-microwave-ingredients-header"))}:</p>')
        parts.append("<ul>" + "".join(f"<li>{line}</li>" for line in lines) + "</ul>")
        time = self.rich.html(self.texts.get("guidebook-microwave-cook-time", time=num(recipe.get("time"), 5)))
        parts.append(f'<p>{escape_html(self.texts.get("guidebook-microwave-cook-time-header"))}: {time}</p>')
        return f'<div class="gs-recipe"{self.page.show("recipe", ident)}>' + "".join(parts) + "</div>"

    def tag_guidemicrowaveembed(self, node):
        recipe = self.protos.get("microwaveMealRecipe", node.args.get("Recipe", ""))
        if not recipe:
            self.report("error", f"no recipe {node.args.get('Recipe')}")
            return []
        return [self.recipe_block(node.args["Recipe"], recipe)]

    def tag_guidemicrowavegroupembed(self, node):
        group = node.args.get("Group")
        found = [entry for entry in self.protos.all("microwaveMealRecipe") if (entry[1].get("group") or "Other") == group]
        if not found:
            self.report("error", f"no recipe has the group {group}")
        found.sort(key=lambda entry: self.texts.entity(self.protos, entry[1].get("result")).name.casefold())
        return [self.recipe_block(*entry) for entry in found]

    # Research

    def lathe_recipe(self, ident):
        recipe = self.protos.get("latheRecipe", ident)
        if not recipe:
            self.report("error", f"no recipe {ident}")
            return ident
        if recipe.get("name"):
            name = self.texts.get(recipe["name"])
            return f"{name} ({self.texts.get(recipe['subName'])})" if recipe.get("subName") else name
        if recipe.get("result"):
            return self.texts.entity(self.protos, recipe["result"]).name
        return ", ".join(self.texts.get("lathe-menu-result-reagent-display", reagent=self.effects.reagent(name), amount=num(amount))
                         for name, amount in (recipe.get("resultReagents") or {}).items())

    def tag_guidetechdisciplineembed(self, node):
        ident = node.args.get("Discipline", "")
        discipline = self.protos.get("techDiscipline", ident)
        if not discipline:
            self.report("error", f"no research branch {ident}")
            return []
        texts = self.texts
        found = [entry for entry in self.protos.all("technology")
                 if entry[1].get("discipline") == ident]
        found.sort(key=lambda entry: (num(entry[1].get("tier")), texts.get(entry[1]["name"]).casefold()))
        boxes = []
        for key, tech in found:
            name = texts.get(tech["name"])
            picture = self.sprites.specifier(tech.get("icon"), f"technology-{key}")
            tier = texts.get("research-console-tier-discipline-info", tier=tidy(num(tech.get("tier"))),
                             color=discipline["color"], discipline=texts.get(discipline["name"]))
            cost = texts.get("research-console-cost", amount=tidy(num(tech.get("cost"), 10000)))
            parts = [f'<p>{self.image(picture, 1) if picture else ""} <strong>{escape_html(name)}</strong></p>',
                     f"<p>{self.rich.html(tier)}<br>{self.rich.html(cost)}</p>"]
            needed = [texts.get(self.protos.get("technology", other)["name"]) for other in seq(tech.get("technologyPrerequisites"))]
            if needed:
                parts.append(f'<p>{escape_html(texts.get("research-console-prereqs-list-start"))}</p>' + _names(needed))
            given = [self.lathe_recipe(recipe) for recipe in seq(tech.get("recipeUnlocks"))]
            given += [texts.get(entry["unlockDescription"]) for entry in seq(tech.get("genericUnlocks")) if entry.get("unlockDescription")]
            if given:
                parts.append(f'<p>{escape_html(texts.get("research-console-unlocks-list-start"))}</p>' + _names(given))
            boxes.append(f'<div class="gs-colorbox"{self.page.show("technology", key)} style="--gs-box:{color_code(discipline["color"])}">'
                         + "".join(parts) + "</div>")
        return boxes

    # Plants

    def tag_guideplantlistembed(self, node):
        plants = [(ident, data) for ident in self.protos.ids("entity")
                  if (data := self.protos.component(ident, "PlantData")) is not None]
        name = {ident: self.texts.get(data["name"]) if data.get("name") else self.texts.entity(self.protos, ident).name
                for ident, data in plants}
        plants.sort(key=lambda entry: name[entry[0]].casefold())
        parents = {}
        for ident, data in plants:
            for child in seq(data.get("mutationPrototypes")):
                parents.setdefault(child, []).append(ident)
        for ident, _ in plants:
            self.page.show("plant", ident)
        return [self.plant_block(ident, data, name, parents.get(ident, [])) for ident, data in plants]

    def plant_block(self, ident, data, names, parents):
        texts = self.texts
        parts = [f"<p><strong>{escape_html(names[ident][:1].upper() + names[ident][1:])}</strong></p>"]
        count = int(num((self.protos.component(ident, "Plant") or {}).get("growthStages"), 6))
        stages = [(f"stage-{n}", texts.get("guidebook-plant-growth-stage", stage=n)) for n in range(1, count + 1)]
        figures = [self.figure(ident, label, states={"enum.PlantLayers.Plant": state})
                   for state, label in stages + [("harvest", texts.get("guidebook-plant-grown"))]]
        parts.append('<div class="gs-row">' + "".join(figures) + "</div>")

        def chemicals(idents):
            unique = sorted(dict.fromkeys(idents), key=lambda i: self.effects.reagent(i).casefold())
            return "<ul>" + "".join(f"<li>{self.reagent(i)}</li>" for i in unique) + "</ul>"

        for product in seq(data.get("productPrototypes")):
            columns = [("produce", self.figure(product))]
            parts_of = self.protos.components(product)
            refine, cut = parts_of.get("ToolRefinable") or {}, []
            if refine.get("qualityNeeded") == "Slicing":
                cut = [entry.get("id") if isinstance(entry, dict) else entry for entry in seq(refine.get("refineResult"))]
                cut += seq((parts_of.get("Edible") or {}).get("trash"))
            if any(cut):
                columns.append(("butchering", "".join(self.figure(i) for i in cut if i)))
            ground = [i for i in (self.protos.component(ident, "PlantChemicals") or {}).get("chemicals") or {} if i != TYPE]
            if ground:
                columns.append(("grinding", chemicals(ground)))
            juice = [entry[0] for entry in _contents((parts_of.get("Extractable") or {}).get("juiceSolution"))]
            if juice:
                columns.append(("juicing", chemicals(juice)))
            parts.append('<div class="gs-row">' + "".join(
                f'<div class="gs-col"><p><strong>{escape_html(texts.get("guidebook-plant-" + key))}</strong></p>{inside}</div>'
                for key, inside in columns) + "</div>")

        for key, others in (("mutates-from", parents), ("mutates-to", seq(data.get("mutationPrototypes")))):
            if others:
                links = ", ".join(f'<a href="#{slugify("plant-" + i)}">{escape_html(names[i])}</a>' if i in names else
                                  escape_html(texts.entity(self.protos, i).name) for i in others)
                parts.append(f'<p>{escape_html(texts.get("guidebook-plant-" + key))}: {links}</p>')
        return f'<div class="gs-box" id="{slugify("plant-" + ident)}">' + "".join(parts) + "</div>"

    # Laws

    def tag_guidelawsetlistembed(self, node):
        blocks = []
        for ident, lawset in sorted(self.protos.all("siliconLawset"), key=lambda entry: entry[0].casefold()):
            name = self.texts.get(lawset["name"]) if lawset.get("name") else ident
            laws = []
            for index, law in enumerate(seq(lawset.get("laws")), 1):
                text = self.texts.get((self.protos.get("siliconLaw", law) or {}).get("lawString", law))
                laws.append(self.rich.html(self.texts.get("laws-number-wrapper", lawnumber=index, lawstring=text)))
            blocks.append(f'<div class="gs-box"><p><strong>{escape_html(name)}</strong></p><p>' + "<br>".join(laws) + "</p></div>")
        return blocks


def _lines(blocks):
    for block in blocks:
        yield from block.split("\n")


def _in_steps(markdown):
    """The same Markdown with headings that begin at ## and never skip a level. Texts of the game choose theirs by size, but people who
    use a screen reader find their way by them."""
    above = []

    def level(found):
        while above and above[-1] >= len(found[0]):
            above.pop()
        above.append(len(found[0]))
        return "#" * (len(above) + 1)

    return re.sub(r"^#+(?= )", level, markdown, flags=re.M)


def _names(names):
    return "<ul>" + "".join(f"<li>{escape_html(name)}</li>" for name in names) + "</ul>"


def _details(title, inside, opened=False):
    return f'<details{" open" if opened else ""}><summary>{escape_html(title)}</summary>{inside}</details>'


def _contents(solution):
    """[(reagent, amount)] of a solution in a prototype."""
    reagents = (solution or {}).get("reagents") if isinstance(solution, dict) else None
    return [(entry["ReagentId"], num(entry.get("Quantity"))) for entry in seq(reagents) if entry.get("ReagentId")]
