# SPDX-License-Identifier: AGPL-3.0-or-later
"""Tests for the reference pages, without the files of the game: python3 -m unittest discover -s Website/tools/tests"""

import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from gs_locale import Locale  # noqa: E402
from gs_prototypes import Prototypes, parse_yaml  # noqa: E402
from gs_reference import Jobs, changelog, credits_page, game_modes, linked, local_day, without_staff  # noqa: E402

TEXTS = """
generic-and = and
generic-or = or
boss = the Boss.
helm = Helm
aim = Marksmanship
clerk-staff-modes-list = { $kind ->
    [Mixed] Several threats
    [Threat] One threat
   *[Calm] Calm
}
quiet = Quiet
quiet-text = Calm. Admin intervention required.
nukes = Nuclear Operatives
clerk-mode-about-quiet =
    {"**"}What happens:** Not much, * really.
    {"**"}Good for:** The heads of staff. Staff should watch it.
"""

JOBS = """
- {type: department, id: Command, name: Command, weight: 100, primary: false, roles: [Captain, Doctor, Chief]}
- {type: department, id: Medical, name: Medical, roles: [Doctor, Chief]}
- {type: department, id: Silicon, name: Silicon, weight: -20, roles: [Robot]}
- {type: department, id: Hidden, name: Hidden, editorHidden: true, roles: [Captain, Spy]}
- {type: job, id: Captain, name: Captain, description: Leads., supervisors: boss, icon: I, requirements: [
    !type:AgeRequirement {requiredAge: 21}, !type:SpeciesRequirement {inverted: true, species: [Cat, Owl]}]}
- {type: job, id: Doctor, name: Doctor, description: Heals., icon: I}
- {type: job, id: Chief, name: Chief, description: Heals more., icon: I, guides: [Medical, MedicalSOP]}
- {type: job, id: Robot, name: Robot, description: Beeps., icon: I}
- {type: job, id: Spy, name: Spy, icon: I}
- {type: job, id: Guest, name: Guest, icon: I, setPreference: false}
- {type: jobIcon, id: I, icon: {sprite: a.rsi, state: b}}
- {type: jobWeight, id: Default, weights: {Chief: 10}}
- {type: species, id: Cat, name: Cat, roundStart: false}
- {type: species, id: Owl, name: Owl, roundStart: true}
- {type: crewSkill, id: Helm, name: helm}
- {type: crewSkill, id: Aim, name: aim}
- {type: meritExam, id: Default, name: Command exam}
- type: meritRules
  id: Default
  heads: {Chief: Medical}
  assignable: [Medical]
  gates:
  - {job: Captain, exam: Default, points: {Command: 200, Silicon: 30}}
  - {job: Chief, points: {Medical: 100}}
- type: crewSkillJobs
  id: Default
  jobs:
  - {job: Captain, expert: [Aim], familiar: [Helm]}
  - {job: Doctor, skilled: [Aim, Helm], extraLessons: 1}
  - {job: Chief}
  - {job: Robot, unaffected: true}
- {type: gameMap, id: One, mapName: Big Station, stations: {A: {components: [
    {type: StationJobs, availableJobs: {Captain: [1, 1], Robot: [1, 1]}}]}}}
- {type: gameMap, id: Two, mapName: Small Station, stations: {A: {components: [{type: StationJobs, availableJobs: {Captain: [1, 1]}}]}}}
"""

MODES = """
- {type: gamePreset, id: Quiet, name: quiet, description: quiet-text, maxPlayers: 5}
- {type: gamePreset, id: Nukeops, name: nukes, minPlayers: 3, rules: [Big, Small]}
- {type: gamePreset, id: NukeLing, name: nukes, rules: []}
- {type: entity, id: Big, components: [{type: GameRule, minPlayers: 20}]}
- {type: entity, id: Small, components: [{type: GameRule, minPlayers: 90, cancelPresetOnTooFewPlayers: false}]}
"""

CODE = 'ProtoId<GamePresetPrototype>[] Threat =\n[\n"Nukeops",\n];\nProtoId<GamePresetPrototype>[] Calm =\n[\n"Quiet",\n];'


class NoSprites:
    def specifier(self, *args):
        return None


class ReferenceTest(unittest.TestCase):
    def setUp(self):
        self.problems = []
        self.texts = Locale([("test.ftl", TEXTS)])

    def report(self, kind, text):
        self.problems.append((kind, text))

    def protos(self, text):
        return Prototypes(None, raw=[("test.yml", parse_yaml(text))])

    def jobs(self, text=JOBS):
        return Jobs(self.protos(text), self.texts, NoSprites(), lambda ident: (ident[:7], f"/x/{ident}/"), self.report)


class JobsTest(ReferenceTest):
    def test_every_job_once_in_its_department(self):
        self.assertEqual(self.jobs().groups(), {"Command": ["Captain", "Doctor"], "Medical": ["Chief"], "Silicon": ["Robot"]})

    def test_needs(self):
        jobs = self.jobs()
        self.assertEqual(jobs.needs("Captain"), [("Standing points", "Command 200, Synthetics 30"), ("Exam", "Command exam")])
        self.assertEqual(jobs.needs("Chief"), [("Standing points", "Medical 100")])
        self.assertEqual(jobs.needs("Doctor"), [("Needs", "nothing, it is open to everyone")])

    def test_character_without_species_nobody_can_choose(self):
        self.assertEqual(self.jobs().character("Captain"), ["your character is at least 21 years old", "your character is not an Owl"])

    def test_unknown_requirement_is_an_error(self):
        self.jobs(JOBS.replace("AgeRequirement", "MoonRequirement")).character("Captain")
        self.assertEqual(self.problems, [("error", "no text for the MoonRequirement of the job Captain")])

    def test_skills(self):
        jobs = self.jobs()
        self.assertEqual(jobs.skill_text("Captain"), "expert in Marksmanship; familiar with Helm")
        self.assertEqual(jobs.skill_text("Doctor"), "skilled in Marksmanship and Helm. Can take 1 more lesson in a round than others")
        self.assertEqual(jobs.skill_text("Chief"), "nothing special")
        self.assertEqual(jobs.skill_text("Robot"), "this job doesn't use skills")
        jobs.skill_text("Spy")
        self.assertEqual(self.problems, [("error", "the job Spy has no skills in job_skills.yml")])

    def test_where(self):
        jobs = self.jobs()
        self.assertEqual(jobs.where("Captain"), "")
        self.assertEqual(jobs.where("Robot"), "only on the station Big Station")
        self.assertIn("moved to it", jobs.where("Doctor"))

    def test_unknown_job_in_the_rules_is_an_error(self):
        self.jobs(JOBS.replace("{job: Chief, points", "{job: Cheif, points"))
        self.assertEqual(self.problems, [("error", "the rules name the job Cheif, which doesn't exist")])

    def test_page(self):
        text = self.jobs().page()
        self.assertIn("### Captain\n\nLeads\\.\n\n- **Standing points:** Command 200\\, Synthetics 30\n- **Exam:** Command exam\n", text)
        self.assertIn("- **Answers to:** the Boss\n", text)
        self.assertIn("[Medical](/x/Medical/), [Medical \\(procedures\\)](/x/MedicalSOP/)", text)
        self.assertNotIn("Spy", text)


    def test_texts_of_the_game_cannot_break_the_page(self):
        self.texts = Locale([("test.ftl", TEXTS.replace("generic-and = and", "generic-and = <script>[x](javascript:1)</script>"))])
        text = self.jobs(JOBS.replace("heads: {Chief: Medical}", "heads: {Chief: Medical, Doctor: Medical}")).page()
        self.assertNotIn("<script", text)
        self.assertIn("Command too: [Chief](#chief) &lt;script&gt;\\[x\\]\\(javascript\\:1\\)&lt;/script&gt; [Doctor](#doctor)", text.replace("\\/", "/"))

    def test_tables_for_our_own_pages(self):
        tables = self.jobs().tables()
        self.assertEqual(tables["standing"], [
            {"job": "Captain", "points": "Command 200, Synthetics 30", "exam": "Command exam",
             "character": ["your character is at least 21 years old", "your character is not an Owl"]},
            {"job": "Chief", "points": "Medical 100", "exam": "", "character": []}])
        self.assertEqual(tables["skills"], [{"job": "Captain", "expert": "Marksmanship", "skilled": "", "familiar": "Helm"},
                                            {"job": "Doctor", "expert": "", "skilled": "Marksmanship, Helm", "familiar": ""}])


class GameModesTest(ReferenceTest):
    def test_page(self):
        text = game_modes(self.protos(MODES), self.texts, CODE, self.report)
        order = [text.index(heading) for heading in ("## Several threats", "### Nuclear Operatives \\(NukeLing\\)", "## One threat",
                                                     "### Nuclear Operatives \\(Nukeops\\)", "## Calm", "### Quiet\n")]
        self.assertEqual(order, sorted(order))
        self.assertIn("**What happens:** Not much\\, \\* really\\.\n\n**Good for:** The heads of staff\\.\n\n"
                      "**Players:** any number up to 5", text)
        self.assertIn("**Players:** at least 20", text)
        self.assertIn("*Calm\\.*\n", text)
        self.assertEqual({kind for kind, _ in self.problems}, {"warning"})

    def test_changed_code_is_an_error(self):
        game_modes(self.protos(MODES), self.texts, "", self.report)
        self.assertEqual([kind for kind, _ in self.problems].count("error"), 2)

    def test_words_for_staff(self):
        self.assertEqual(without_staff("Good for the command staff. Staff should watch. Admins too.\nHeads of staff."),
                         "Good for the command staff.\nHeads of staff.")


class ChangelogTest(ReferenceTest):
    def test_newest_first_and_days(self):
        text = changelog(parse_yaml("""
Entries:
- {author: SkellyVamps, id: 1, time: '2026-12-22T12:00:00.0000000+00:00', changes: [{type: Add, message: old}]}
- {author: Someone, id: 2, time: '2026-12-29T03:00:00.0000000+00:00', changes: [{type: Fix, message: "<b> & *"}]}
- {author: SkellyVamps, id: 3, time: '2026-12-28T20:00:00.0000000+00:00', changes: [{type: Oops, message: third}]}
"""), self.report)
        self.assertEqual(text.partition("**Changelog**")[2].partition("## ")[2],
                         "December 28, 2026\n\n- **Fixed:** &lt;b&gt; &amp; \\* (Someone)\n- **Changed:** third\n\n"
                         "## December 22, 2026\n\n- **New:** old\n")
        self.assertEqual(self.problems, [("error", "Resources/Changelog/GraveShift.yml, entry 3: unknown type Oops")])

    def test_day_is_that_of_the_server(self):
        self.assertEqual(str(local_day("2026-12-29T04:59:00.0000000+00:00")), "2026-12-28")
        self.assertEqual(str(local_day("2026-12-29T05:00:00Z")), "2026-12-29")
        with self.assertRaises(ValueError):
            local_day("yesterday")


class CreditsTest(ReferenceTest):
    def test_links_and_mail_addresses(self):
        self.assertEqual(linked("by <a.b@mail.example.com> & co, https://a.b/c?x=1&y=2, more"),
                         'by &amp; co, <a href="https://a.b/c?x=1&amp;y=2">https://a.b/c?x=1&amp;y=2</a>, more')

    def test_every_source_with_its_pictures(self):
        def source(path, license="CC0-1.0", author="Me"):
            return {"path": path, "license": license, "copyright": author}

        text = credits_page([{"file": "a.png", "sources": [source("x.rsi"), source("y y.rsi", "Odd", "")]},
                             {"file": "b.png", "sources": [source("x.rsi")]}], self.report)
        self.assertIn("The 2 pictures", text)
        self.assertIn("come from 2 folders", text)
        self.assertIn("<td>a, b</td><td>Me</td>", text)
        self.assertIn("/y%20y.rsi", text)
        self.assertIn("<summary>CC0-1.0: 1 source</summary>", text)
        self.assertEqual(self.problems, [("warning", "no licence or author for the picture y y.rsi"), ("warning", "no address for the licence Odd")])


if __name__ == "__main__":
    unittest.main()
