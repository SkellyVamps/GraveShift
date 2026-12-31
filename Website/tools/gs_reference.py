# SPDX-License-Identifier: AGPL-3.0-or-later
"""The pages under "Reference": game modes, jobs, changelog and credits.

    write_reference(guide, website, report)     # after guide.render(), and before the picture credits are saved

Everything on them comes from the game's files. `report(kind, text)` gets what is wrong in those; kind is error or warning.
"""

import html
import json
import re
from datetime import datetime, timedelta, timezone
from zoneinfo import ZoneInfo, ZoneInfoNotFoundError

from gs_markup import escape_html, escape_markdown, frontmatter
from gs_prototypes import flag, num, parse_yaml, seq
from gs_sprites import slugify

BASE = "/GraveShift"
REPOSITORY = "https://github.com/SkellyVamps/GraveShift"
FILES = f"{REPOSITORY}/blob/master"
MODES_CODE = "Content.Goobstation.Server/_GraveShift/Discord/Commands/ClerkGameModes.cs"
CHANGELOG = "Resources/Changelog/GraveShift.yml"
OWNER = "SkellyVamps"

# Name in the menu -> file name, in the order of the menu.
PAGES = {"Jobs": "jobs", "Game modes": "game-modes", "Changelog": "changelog", "Credits and licences": "credits"}


def page(title, description, *blocks):
    """A page from its parts, with an empty line between them. It has no edit link, because it is made automatically."""
    head = f"---\ntitle: {frontmatter(title)}\ndescription: {frontmatter(description)}\neditUrl: false\n---"
    return "\n\n".join([head, *(block for block in blocks if block)]) + "\n"


def sidebar():
    return [{"label": label, "link": f"/reference/{name}/"} for label, name in PAGES.items()]


# Game modes

MODES_INTRO = """\
Every round has a game mode. It decides which trouble waits for the crew: hidden enemies, an attack from outside, or just \
a long shift with things breaking down.

This page explains all modes the game has. Some are rare or only meant for special occasions, and you often won't know which \
one is running. That's half the fun.

**Antagonists** are the players who work against the crew. **Players** says how many should be ready when the round starts."""

# Parts of the texts that only matter to the staff who choose a mode, and what stays without them.
STAFF_PARTS = {
    "Small crews, new players and rounds where staff run their own story.": "Small crews and new players.",
    "Learning the game, roleplay, building, and events that staff run by hand.": "Learning the game, roleplay and building.",
}
STAFF = re.compile(r"(?<!heads of )(?<!command )\bstaff\b|\badmins?\b", re.IGNORECASE)


def without_staff(text):
    """The text without sentences for staff. The heads of staff are crew and stay."""
    for old, new in STAFF_PARTS.items():
        text = text.replace(old, new)
    return "\n".join(" ".join(sentence for sentence in re.split(r"(?<=[.!?]) ", line) if not STAFF.search(sentence))
                     for line in text.splitlines())


def players_text(least, most):
    if least and most:
        return f"at least {least} and at most {most}"
    if least:
        return f"at least {least}"
    return f"any number up to {most}" if most else "any number"


def least_players(protos, mode):
    """Like PlayersNeeded in ClerkServerCommandSystem.cs."""
    needed = num(mode.get("minPlayers"))
    for rule in seq(mode.get("rules")):
        rule = protos.component(rule, "GameRule")
        if rule and flag(rule.get("cancelPresetOnTooFewPlayers"), True):
            needed = max(needed, num(rule.get("minPlayers")))
    return int(needed)


def mode_kinds(code, report):
    """id -> kind, from the lists in ClerkGameModes.cs. What is in neither list is mixed."""
    kinds = {}
    for kind in ("Threat", "Calm"):
        found = re.search(rf"\] {kind} =\s*\[([^\]]*)\]", code)
        if not found:
            report("error", f"{MODES_CODE} has no list {kind}")
            continue
        kinds.update(dict.fromkeys(re.findall(r'"(\w+)"', found[1]), kind))
    return kinds


def about_mode(text):
    """The lines "**What happens:** ..." as paragraphs."""
    paragraphs = []
    for line in filter(None, map(str.strip, text.splitlines())):
        label = re.fullmatch(r"\*\*(.+?):\*\* ?(.*)", line)
        paragraphs.append(f"**{escape_markdown(label[1])}:** {escape_markdown(label[2])}" if label else escape_markdown(line))
    return paragraphs


def game_modes(protos, texts, code, report):
    kinds, modes = mode_kinds(code, report), dict(protos.all("gamePreset"))
    names = {ident: texts.get(mode.get("name")) for ident, mode in modes.items()}
    blocks = [MODES_INTRO]
    for kind in ("Mixed", "Threat", "Calm"):
        inside = sorted((ident for ident in modes if kinds.get(ident, "Mixed") == kind),
                        key=lambda ident: (names[ident].casefold(), ident.casefold()))
        if inside:
            blocks.append(f"## {escape_markdown(texts.get('clerk-staff-modes-list', kind=kind, list=1, lists=1))}")
        for ident in inside:
            # Several modes share a name. The game puts the id behind it, too.
            shared = list(names.values()).count(names[ident]) > 1
            short = without_staff(texts.maybe(modes[ident].get("description")) or "")
            about = texts.maybe(f"clerk-mode-about-{ident.lower()}")
            if not about:
                report("warning", f"no explanation of the game mode {ident}")
            most = modes[ident].get("maxPlayers")
            blocks += [
                f"### {escape_markdown(names[ident] + (f' ({ident})' if shared else ''))}",
                f"*{escape_markdown(short.replace('*', ''))}*" if short else "",
                *about_mode(without_staff(about or "")),
                f"**Players:** {players_text(least_players(protos, modes[ident]), int(num(most)))}",
            ]
    return page("Game modes", "Every game mode of The Grave Yard Shift: what happens, which antagonists there are and how many players it needs.",
                *blocks)


# Jobs

JOBS_INTRO = f"""\
These are all jobs you can pick in the lobby, with what you need for them and what you are good at when you start.

- **Standing points** and **Exam:** what you must have earned and passed before, see [Standing points and exams]({BASE}/standing/). \
If too few qualified players want a job when a round starts, it is \
[open to everyone]({BASE}/standing/#you-may-get-the-job-without-the-points) for that round.
- **Skills:** what your character has learned. Everything else is normal or a bit clumsy, see [Skills]({BASE}/skills/).

Small stations may lack some of the jobs. The job list in the lobby tells you when the next station doesn't have one."""

# What the pages about standing call a department, if that isn't its name in the job list.
COUNTERS = {"Silicon": "Synthetics"}


class Jobs:
    def __init__(self, protos, texts, sprites, link, report):
        self.protos, self.texts, self.sprites, self.link, self.report = protos, texts, sprites, link, report
        self.rules = protos.get("meritRules", "Default") or {}
        self.gates = {gate["job"]: gate for gate in seq(self.rules.get("gates"))}
        self.skills = {entry["job"]: entry for entry in seq((protos.get("crewSkillJobs", "Default") or {}).get("jobs"))}
        self.heads = self.rules.get("heads") or {}
        self.departments = {ident: proto for ident, proto in protos.all("department") if not flag(proto.get("editorHidden"))}
        self.stations = self.count_stations()
        for job in [*self.gates, *self.skills, *self.heads]:
            if not protos.exists("job", job):
                report("error", f"the rules name the job {job}, which doesn't exist")

    def name(self, job):
        return self.texts.get(self.protos.get("job", job).get("name"))

    def department(self, ident):
        """The name of a department, as the text about standing points has it."""
        return COUNTERS.get(ident) or self.texts.get((self.departments.get(ident) or {}).get("name", ident))

    def count_stations(self):
        """job -> names of the stations that have it."""
        stations = {}
        for _, station in self.protos.all("gameMap"):
            for part in (station.get("stations") or {}).values():
                for component in seq(part.get("components")):
                    if component.get("type") == "StationJobs":
                        for job in component.get("availableJobs") or {}:
                            stations.setdefault(job, set()).add(station.get("mapName", ""))
        return stations

    def groups(self):
        """department -> its jobs, in the order of the lobby. Each job stands in one department only: the heads in the one they
        lead, others of Command there, and the rest where the game counts them first."""
        order = sorted(self.departments, key=lambda ident: (-num(self.departments[ident].get("weight")), ident))
        weights = (self.protos.get("jobWeight", "Default") or {}).get("weights") or {}
        groups = {ident: [] for ident in order}
        for job, proto in self.protos.all("job"):
            homes = [ident for ident in order if job in seq(self.departments[ident].get("roles"))]
            if not homes or not flag(proto.get("setPreference"), True):
                continue
            home = next((ident for ident in homes if flag(self.departments[ident].get("primary"), True)), homes[0])
            if "Command" in homes:
                home = self.heads.get(job, "Command")
            groups[home].append(job)
        for ident, jobs in groups.items():
            roles = seq(self.departments[ident].get("roles"))
            jobs.sort(key=lambda job: (-num(weights.get(job)), roles.index(job)))
        return {ident: jobs for ident, jobs in groups.items() if jobs}

    # One job

    def needs(self, job):
        """What a player needs for a job: (label, text)."""
        gate = self.gates.get(job)
        if not gate:
            return [("Needs", "nothing, it is open to everyone")]
        # The rules list the main department first.
        points = ", ".join(f"{self.department(ident)} {int(num(count))}" for ident, count in gate["points"].items())
        if not gate.get("exam"):
            return [("Standing points", points)]
        exam = self.protos.get("meritExam", gate["exam"])
        if exam is None:
            self.report("error", f"{job} needs the exam {gate['exam']}, which doesn't exist")
            exam = {}
        return [("Standing points", points), ("Exam", exam.get("name", gate["exam"]))]

    def character(self, job):
        """What the character must be like."""
        result = []
        for rule in seq(self.protos.get("job", job).get("requirements")):
            kind, inverted = rule.get("!type"), flag(rule.get("inverted"))
            if kind == "AgeRequirement":
                result.append(f"your character is {'at most' if inverted else 'at least'} {rule['requiredAge']} years old")
            elif kind == "SpeciesRequirement":
                species = [self.protos.get("species", ident) or {"name": ident} for ident in seq(rule["species"])]
                if inverted:
                    # No need to forbid what nobody can choose.
                    species = [proto for proto in species if flag(proto.get("roundStart"))]
                names = [self.texts.get(proto["name"]) for proto in species]
                if not names:
                    continue
                result.append(f"your character is {'not ' if inverted else ''}{self.texts.join_or(map(self.with_article, names))}")
            else:
                self.report("error", f"no text for the {kind} of the job {job}")
        return result

    @staticmethod
    def with_article(word):
        return f"{'an' if word[:1].lower() in 'aeiou' else 'a'} {word}"

    def skill_text(self, job):
        entry = self.skills.get(job)
        if entry is None:
            self.report("error", f"the job {job} has no skills in job_skills.yml")
            return ""
        if flag(entry.get("unaffected")):
            return "this job doesn't use skills"

        def names(level):
            return self.texts.join_and(self.texts.get(self.protos.get("crewSkill", ident).get("name")) for ident in seq(entry.get(level)))

        parts = [f"{word} {names(level)}" for level, word in
                 (("expert", "expert in"), ("skilled", "skilled in"), ("familiar", "familiar with")) if entry.get(level)]
        if entry.get("base"):
            parts.append(f"at least {self.texts.get('crew-skill-level-' + entry['base'])} in everything else")
        text = "; ".join(parts) or "nothing special"
        lessons = int(num(entry.get("extraLessons")))
        if lessons:
            text += f". Can take {lessons} more {'lesson' if lessons == 1 else 'lessons'} in a round than others"
        if flag(entry.get("teachesFromBooks")):
            text += ". Can teach any skill from its handbook"
        return text

    def where(self, job):
        """A remark about jobs that many stations don't have."""
        stations, usual = self.stations.get(job, set()), max(map(len, self.stations.values()), default=0)
        if not usual or len(stations) * 3 > usual * 2:
            return ""
        if not stations:
            movable = any(job in seq(self.departments.get(ident, {}).get("roles")) for ident in seq(self.rules.get("assignable")))
            return ("no station has a place for it when a round starts"
                    + (". You can only be moved to it during a round" if movable else ""))
        if len(stations) == 1:
            return f"only on the station {next(iter(stations))}"
        return "not on every station"

    def job(self, job):
        proto = self.protos.get("job", job)
        icon = (self.protos.get("jobIcon", proto.get("icon")) or {}).get("icon")
        picture = self.sprites.specifier(icon, f"job-{job}")
        if picture is None:
            self.report("error", f"no icon for the job {job}")
        image = (f'<img class="gs-tex" src="{BASE}/generated/sprites/{picture.file}" alt="" width="{round(picture.width * 4)}" '
                 f'height="{round(picture.height * 4)}" loading="lazy"> ') if picture else ""
        facts = [*self.needs(job),
                 ("Only if", self.texts.join_and(self.character(job))),
                 ("Skills", self.skill_text(job)),
                 ("Where", self.where(job)),
                 ("Answers to", self.texts.get(proto.get("supervisors", "job-supervisors-nobody")).rstrip("."))]
        lines = [f"- **{label}:** {escape_markdown(text)}" for label, text in facts if text]
        guides = [link for link in map(self.guide, seq(proto.get("guides"))) if link]
        if guides:
            lines.append(f"- **In the guidebook:** {', '.join(guides)}")
        return [f"### {escape_markdown(self.name(job))}", image + escape_markdown(self.texts.get(proto.get("description"))), "\n".join(lines)]

    def linked_list(self, links):
        """Ready links as a sentence. The words between them come from the game's texts and are escaped."""
        text = escape_markdown(self.texts.join_and(chr(0xE000 + place) for place in range(len(links))))
        return re.sub("[\ue000-\uf8ff]", lambda found: links[ord(found[0]) - 0xE000], text)

    def tables(self):
        """The rows of the tables on our own pages about standing points and skills (src/components/JobTable.astro)."""
        standing, skills = [], []
        for job in (job for jobs in self.groups().values() for job in jobs):
            if job in self.gates:
                needs = dict(self.needs(job))
                standing.append({"job": self.name(job), "points": needs["Standing points"], "exam": needs.get("Exam", ""),
                                 "character": self.character(job)})
            entry = self.skills.get(job) or {}
            row = {level: ", ".join(self.texts.get((self.protos.get("crewSkill", ident) or {}).get("name", ident))
                                    for ident in seq(entry.get(level))) for level in ("expert", "skilled", "familiar")}
            if any(row.values()):
                skills.append({"job": self.name(job), **row})
        return {"standing": standing, "skills": skills}

    def guide(self, ident):
        found = self.link(ident)
        if not found:
            self.report("warning", f"a job has the unknown guidebook entry {ident}")
            return None
        title, address = found
        # The procedures of a job or department have the same name as its other page.
        if ident.endswith("SOP") and "Procedure" not in title:
            title += " (procedures)"
        return f"[{escape_markdown(title)}]({address})"

    def page(self):
        blocks, groups = [JOBS_INTRO], self.groups()
        for ident, jobs in groups.items():
            proto = self.departments[ident]
            blocks += [f"## {escape_markdown(self.texts.get(proto.get('name')))}", escape_markdown(self.texts.get(proto.get("description")))]
            if ident in COUNTERS:
                blocks.append(f"The standing points of this department are called {COUNTERS[ident]}.")
            if ident == "Command":
                heads = [f"[{escape_markdown(self.name(job))}](#{slugify(self.name(job))})" for job in self.heads]
                blocks.append(f"The heads of the departments belong to Command too: {self.linked_list(heads)}.")
            for job in jobs:
                blocks += self.job(job)
        return page("Jobs", "All jobs of The Grave Yard Shift by department: what they do, which standing points and exams they need and "
                            "which skills they start with.", *blocks)


# Changelog

CHANGE_WORDS = {"Add": "New", "Tweak": "Changed", "Fix": "Fixed", "Remove": "Removed"}


def local_day(time):
    """The day in the time zone of the server (US Eastern) from "2026-12-22T12:00:00.0000000+00:00"."""
    found = re.fullmatch(r"(\d{4}-\d\d-\d\dT\d\d:\d\d:\d\d)(?:\.\d+)?(Z|[+-]\d\d:\d\d)?", str(time).strip())
    if not found:
        raise ValueError(f"unknown time {time}")
    moment = datetime.fromisoformat(found[1] + ("+00:00" if found[2] in (None, "Z") else found[2]))
    try:
        zone = ZoneInfo("America/New_York")
    except ZoneInfoNotFoundError:  # Windows has no time zone data for Python.
        zone = timezone(timedelta(hours=-5))
    return moment.astimezone(zone).date()


def changelog(data, report):
    days = {}
    # The number rises with every entry, so it also sorts those of the same time.
    entries = sorted(seq(data.get("Entries")), key=lambda entry: num(entry.get("id")), reverse=True)
    for entry in sorted(entries, key=lambda entry: entry.get("time", ""), reverse=True):
        author = entry.get("author")
        by = f" ({escape_markdown(author)})" if author and author != OWNER else ""
        try:
            lines = days.setdefault(local_day(entry.get("time")), [])
        except ValueError as error:
            report("error", f"{CHANGELOG}, entry {entry.get('id')}: {error}")
            continue
        for change in seq(entry.get("changes")):
            if change.get("type") not in CHANGE_WORDS:
                report("error", f"{CHANGELOG}, entry {entry.get('id')}: unknown type {change.get('type')}")
            lines.append(f"- **{CHANGE_WORDS.get(change.get('type'), 'Changed')}:** {escape_markdown(change.get('message', ''))}{by}")
    blocks = [f"## {day:%B} {day.day}, {day.year}\n\n" + "\n".join(lines) for day, lines in days.items()]
    return page("Changelog", "What is new on The Grave Yard Shift, the newest changes first.",
                "What we changed in the game, the newest first. A change is on the server after its next update. You find the same list in "
                "the game under **Changelog**, together with older changes from Space Station 14 and Goob Station.", *blocks)


# Credits

LICENSES = {
    "CC-BY-SA-3.0": "https://creativecommons.org/licenses/by-sa/3.0/",
    "CC-BY-SA-4.0": "https://creativecommons.org/licenses/by-sa/4.0/",
    "CC-BY-NC-SA-3.0": "https://creativecommons.org/licenses/by-nc-sa/3.0/",
    "CC-BY-NC-SA-4.0": "https://creativecommons.org/licenses/by-nc-sa/4.0/",
    "CC-BY-NC-3.0": "https://creativecommons.org/licenses/by-nc/3.0/",
    "CC-BY-NC-4.0": "https://creativecommons.org/licenses/by-nc/4.0/",
    "CC-BY-3.0": "https://creativecommons.org/licenses/by/3.0/",
    "CC-BY-4.0": "https://creativecommons.org/licenses/by/4.0/",
    "CC0-1.0": "https://creativecommons.org/publicdomain/zero/1.0/",
}

CREDITS_INTRO = f"""\
The Grave Yard Shift stands on the work of many people. This page says who made what you see on the website, and under which licence.

## The game

The Grave Yard Shift is a fork of [Goob Station](https://github.com/Goob-Station/Goob-Station), brought up to date with the official \
[Space Station 14](https://github.com/space-wizards/space-station-14). Most of the game was made by the contributors to those two \
projects. Here are [their names]({FILES}/Resources/Credits/GitHub.txt), and the game's own credits window has them too.

This is a fan project. It is not run or endorsed by the makers of Space Station 14 or by Goob Station.

## The source code

The game and this website are open source. Everything is on GitHub: [{REPOSITORY.removeprefix('https://')}]({REPOSITORY}).

The code is under the [AGPL-3.0-or-later]({FILES}/LICENSES/AGPL-3.0-or-later.txt). Some parts are under another licence as well or \
instead, such as the [MIT licence]({FILES}/LICENSES/MIT.txt). The files say so themselves.

## The guidebook text

The pages under "Guidebook" are the guidebook of the game, made into web pages automatically. The text was written by the \
contributors to Space Station 14 and Goob Station and changed by us in places. It belongs to the source code and has its licences: \
AGPL-3.0-or-later, and MIT for some pages. You find [the original files]({FILES.replace('/blob/', '/tree/')}/Resources/ServerInfo) \
in the repository, and **Edit page** on a guidebook page leads to its file.

The names and descriptions of jobs, game modes, items and chemicals on this website come from the game's files in the same way."""


def linked(text):
    """Text for HTML with its addresses as links. E-mail addresses are left out."""
    text = re.sub(r"\s*<?[\w.+-]+@[\w-]+(?:\.[\w-]+)+>?", "", re.sub(r"\s+", " ", str(text)).strip())
    result, end = [], 0
    for found in re.finditer(r"https?://[^\s<>\"']+", text):
        address = found[0].rstrip(".,;:!?)]")
        result.append(html.escape(text[end:found.start()]) + f'<a href="{html.escape(address)}">{html.escape(address)}</a>')
        end = found.start() + len(address)
    return "".join(result) + html.escape(text[end:])


def picture_tables(credits, report):
    """The pictures by licence and by the folder they come from, one folded table for each licence."""
    sources = {}
    for entry in credits:
        for source in entry["sources"]:
            sources.setdefault(source["path"], (source, []))[1].append(entry["file"].removesuffix(".png"))
    licenses = {}
    for path, (source, files) in sorted(sources.items(), key=lambda item: item[0].casefold()):
        if not source["license"] or not source["copyright"]:
            report("warning", f"no licence or author for the picture {path}")
        address = f"{FILES.replace('/blob/', '/tree/')}/Resources/Textures/{path}".replace(" ", "%20")
        author = linked(source["copyright"] or "not known")
        if source.get("source"):
            author += f"<br>{linked(source['source'])}"
        licenses.setdefault(source["license"] or "Unknown licence", []).append(
            f'<tr><td><a href="{html.escape(address)}">{escape_html(path).replace("/", "/<wbr>")}</a></td><td>{escape_html(", ".join(files))}</td><td>{author}</td></tr>')

    blocks = []
    for license, rows in sorted(licenses.items(), key=lambda item: (-len(item[1]), item[0])):
        if license not in LICENSES:
            report("warning", f"no address for the licence {license}")
        name = f'<a href="{LICENSES[license]}">{license}</a>' if license in LICENSES else escape_html(license)
        blocks.append(
            f'<details class="gs-credits" data-pagefind-ignore>\n<summary>{escape_html(license)}: {len(rows)} '
            f'{"source" if len(rows) == 1 else "sources"}</summary>\n<p>Licence: {name}</p>\n<table class="gs-table" tabindex="0">\n'
            "<thead><tr><th>From the game's files</th><th>Pictures on this website</th><th>Who made it</th></tr></thead>\n<tbody>\n"
            + "\n".join(rows) + "\n</tbody>\n</table>\n</details>")
    return blocks, len(sources)


def credits_page(credits, report):
    tables, count = picture_tables(credits, report)
    return page(
        "Credits and licences", "Who made the text, pictures and code of The Grave Yard Shift website, and under which licences.",
        CREDITS_INTRO,
        "## The website",
        "\n".join([
            f"- **Logo and website design:** made for The Grave Yard Shift. The logo is under [CC-BY-SA-4.0]({LICENSES['CC-BY-SA-4.0']}).",
            "- **Fonts:** [Big Shoulders](https://github.com/xotypeco/big_shoulders) and "
            "[Atkinson Hyperlegible Next](https://github.com/googlefonts/atkinson-hyperlegible-next), both by their project authors, under "
            "the [SIL Open Font License 1.1](https://openfontlicense.org).",
            "- **Made with:** [Astro](https://astro.build) and [Starlight](https://starlight.astro.build), both under the MIT licence.",
        ]),
        "## The pictures",
        f"The {len(credits):,} pictures of things, creatures and jobs on this website come from {count:,} folders and files of the game. For the "
        "website they were cut out of their sheets, and some were put together from several layers or coloured like in the game.",
        "The lists below say where each one comes from, who made it and under which licence. The words about the makers are theirs, taken from "
        "the game's files. If a licence has **NC** in its name, the picture must not be used to make money.",
        *tables,
        "Is something wrong or missing here? Please tell us on [Discord](https://discord.gg/G83hjqjx3x).")


# Everything together

def write_reference(guide, website, report):
    """Writes the four pages and the menu for them. The icons of the jobs join the pictures of the guidebook."""
    def link(ident):
        found = guide.pages.get(ident)
        return found and (found.title, f"{BASE}/guide/{found.slug}/")

    repo, known = guide.repo, len(guide.texts.errors)
    jobs = Jobs(guide.protos, guide.texts, guide.sprites, link, report)
    pages = {
        "game-modes": game_modes(guide.protos, guide.texts, (repo / MODES_CODE).read_text(encoding="utf-8-sig"), report),
        "jobs": jobs.page(),
        "changelog": changelog(parse_yaml((repo / CHANGELOG).read_text(encoding="utf-8-sig")), report),
    }
    pages["credits"] = credits_page(guide.sprites.credits(), report)
    for error in guide.texts.errors[known:]:
        report("error", error)
    folder = website / "src/content/docs/reference"
    for name, text in pages.items():
        (folder / f"{name}.md").write_text(text, encoding="utf-8", newline="\n")
    (website / "src/generated/reference-sidebar.json").write_text(json.dumps(sidebar(), indent=1) + "\n", encoding="utf-8")
    (website / "src/generated/job-tables.json").write_text(json.dumps(jobs.tables(), ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    return pages
