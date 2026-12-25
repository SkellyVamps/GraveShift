// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Roles;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// Checks the skill files under Resources/Prototypes/_GraveShift/Skills. This is the test to run after editing
/// them, see Docs/editing-job-skills.md.
/// </summary>
[TestOf(typeof(CrewSkillJobsPrototype))]
public sealed class CrewSkillDataTest : GameTest
{
    private static readonly ProtoId<CrewSkillEffectPrototype> PanelTime = "PanelTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> WireCutBolt = "WireCutBolt";
    private static readonly ProtoId<CrewSkillEffectPrototype> WirePulseBolt = "WirePulseBolt";

    [SidedDependency(Side.Server)] private ILocalizationManager _loc = default!;

    private CrewSkillJobsPrototype Data => SProtoMan.Index(CrewSkillMath.JobsId);

    [Test]
    [RunOnSide(Side.Server)]
    [Description("Every job of the game has exactly one entry, and jobs with a body of their own are unaffected.")]
    public void EveryJobHasOneEntry()
    {
        var entries = Data.Jobs;
        var jobs = SProtoMan.EnumeratePrototypes<JobPrototype>()
            .Where(job => !Pair.IsTestPrototype(job)) // Jobs other tests declare for themselves are not the game's.
            .ToList();
        Assert.That(jobs, Is.Not.Empty);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(jobs.Select(job => job.ID).Except(entries.Select(entry => entry.Job.Id)), Is.Empty,
                "These jobs have no entry in job_skills.yml.");
            Assert.That(entries.Select(entry => entry.Job.Id).Except(jobs.Select(job => job.ID)), Is.Empty,
                "job_skills.yml names jobs that do not exist.");
            Assert.That(entries.GroupBy(entry => entry.Job).Where(group => group.Count() > 1).Select(group => group.Key.Id), Is.Empty,
                "These jobs are listed more than once in job_skills.yml.");

            foreach (var job in jobs.Where(job => job.JobEntity != null))
            {
                Assert.That(entries.FirstOrDefault(entry => entry.Job == job.ID)?.Unaffected, Is.True,
                    $"{job.ID} has a body of its own (a cyborg, an AI), so its entry must say unaffected: true.");
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The lists of a job name known skills, each once.")]
    public void EntriesAreConsistent()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var entry in Data.Jobs)
            {
                var listed = entry.Expert.Concat(entry.Skilled).Concat(entry.Familiar).ToList();

                Assert.That(listed, Is.Unique, $"{entry.Job} lists a skill twice.");
                Assert.That(listed.Where(skill => !SProtoMan.HasIndex(skill)), Is.Empty, $"{entry.Job} lists an unknown skill.");
                Assert.That(entry.ExtraLessons, Is.Not.Negative, $"{entry.Job} takes lessons away.");

                if (entry.Unaffected)
                {
                    Assert.That(listed, Is.Empty, $"{entry.Job} is unaffected and still lists skills.");
                    Assert.That(entry.Crew, Is.False, $"{entry.Job} is unaffected and still counts as crew.");
                }
            }

            Assert.That(Data.IgnoredAntagRoles.Where(role => !SProtoMan.HasIndex(role)), Is.Empty, "An ignored antagonist role does not exist.");
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("A few rows of the agreed job table, one for each kind of line.")]
    public void AgreedLevels()
    {
        using (Assert.EnterMultipleScope())
        {
            AssertRow("Captain", expert: [], skilled: ["Marksmanship"], unfamiliar: ["Compounding", "ScalpelWork", "LabWork"]);
            AssertRow("ChiefEngineer", ["Workmanship", "StationSystems"], ["Wirecraft"], ["Marksmanship", "Compounding", "ScalpelWork", "LabWork"]);
            AssertRow("Chemist", ["Compounding"], [], ["Marksmanship", "Helm", "Wirecraft", "StationSystems", "LabWork"]);
            AssertRow("Passenger", [], [], ["Marksmanship", "Helm", "Wirecraft", "StationSystems", "Compounding", "ScalpelWork", "LabWork"]);
            AssertRow("Visitor", [], [], []);
            AssertRow("ERTEngineer", ["Workmanship", "StationSystems"], ["Wirecraft", "Marksmanship"], []);
            AssertRow("NanotrasenCareerTrainer", [], SProtoMan.EnumeratePrototypes<CrewSkillPrototype>().Select(skill => skill.ID).ToArray(), []);

            string[] extra = ["Passenger", "ServiceWorker"];
            Assert.That(Data.Jobs.Where(entry => entry.ExtraLessons > 0).Select(entry => entry.Job.Id), Is.EquivalentTo(extra));
            Assert.That(Data.Jobs.Where(entry => entry.TeachesFromBooks).Select(entry => entry.Job.Id).Single(), Is.EqualTo("Librarian"));
        }
    }

    private void AssertRow(string job, string[] expert, string[] skilled, string[] unfamiliar)
    {
        var entry = Data.Jobs.Single(row => row.Job.Id == job);
        var levels = SProtoMan.EnumeratePrototypes<CrewSkillPrototype>()
            .ToDictionary(skill => skill.ID, skill => CrewSkillMath.StartingLevel(entry, skill));

        Assert.That(At(CrewSkillLevel.Expert), Is.EquivalentTo(expert), $"{job}, Expert");
        Assert.That(At(CrewSkillLevel.Skilled), Is.EquivalentTo(skilled), $"{job}, Skilled");
        Assert.That(At(CrewSkillLevel.Unfamiliar), Is.EquivalentTo(unfamiliar), $"{job}, Unfamiliar");
        return;

        IEnumerable<string> At(CrewSkillLevel level) => levels.Where(pair => pair.Value == level).Select(pair => pair.Key);
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("There are eleven skills and no job starts an everyday skill below Familiar. Every text exists.")]
    public void SkillsAndTexts()
    {
        var skills = CrewSkillMath.Ordered(SProtoMan);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(skills, Has.Count.EqualTo(11));
            Assert.That(skills.Count(skill => skill.Everyday), Is.EqualTo(4));

            foreach (var skill in skills)
            {
                Assert.That(_loc.HasString(skill.Name), $"{skill.ID} has no name.");
                Assert.That(_loc.HasString(skill.Description), $"{skill.ID} has no description.");
                if (skill.Notice is { } notice)
                {
                    Assert.That(_loc.HasString(notice), $"{skill.ID} has no notice text.");
                    Assert.That(_loc.GetString(notice), Does.EndWith("A handbook or a trained colleague can teach you."), $"{skill.ID} does not name the remedy.");
                }

                if (!skill.Everyday)
                    continue;

                foreach (var entry in Data.Jobs)
                {
                    Assert.That(CrewSkillMath.StartingLevel(entry, skill), Is.AtLeast(CrewSkillLevel.Familiar), $"{entry.Job}, {skill.ID}");
                }
            }

            foreach (var level in Enum.GetValues<CrewSkillLevel>())
            {
                Assert.That(_loc.HasString($"crew-skill-level-{level}"), $"The level {level} has no name.");
            }

            CrewSkillPenalty[] explained = [CrewSkillPenalty.QuietRound, CrewSkillPenalty.NoSpecialist, CrewSkillPenalty.SwitchedOff];
            foreach (var penalty in explained)
            {
                Assert.That(_loc.HasString($"crew-skills-window-penalty-{penalty}"), $"The window cannot explain {penalty}.");
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The effects: a specialist skill with a penalty can tell the player, everyday skills have none, no number goes past its limits, and better levels are never worse.")]
    public void EffectsAreSane()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var effect in SProtoMan.EnumeratePrototypes<CrewSkillEffectPrototype>())
            {
                var skill = SProtoMan.Index(effect.Skill);
                var today = CrewSkillMath.Today(effect);
                var unfamiliar = CrewSkillMath.Listed(effect, CrewSkillLevel.Unfamiliar);
                Assert.That(_loc.HasString(effect.Name), $"{effect.ID} has no name.");

                if (skill.Everyday)
                    Assert.That(unfamiliar, Is.EqualTo(today), $"{effect.ID}: an everyday skill has a penalty.");
                else if (!unfamiliar.Equals(today))
                    Assert.That(skill.Notice, Is.Not.Null, $"{effect.ID} has a penalty and {skill.ID} no text to tell the player.");

                foreach (var level in Enum.GetValues<CrewSkillLevel>())
                {
                    var listed = CrewSkillMath.Listed(effect, level);
                    Assert.That(CrewSkillMath.Factor(effect, level, true, 1f), Is.EqualTo(listed).Within(0.0001f),
                        $"{effect.ID} at {level} is past the limit of its kind.");
                    Assert.That(CrewSkillMath.Factor(effect, level, true, 0f), Is.EqualTo(today), $"{effect.ID} at {level} with strength 0.");

                    if (level != CrewSkillLevel.Unfamiliar && effect.Kind == CrewSkillEffectKind.Time)
                        Assert.That(listed, Is.AtMost(CrewSkillMath.Listed(effect, level - 1)), $"{effect.ID}: {level} is slower than the level below.");
                }
            }
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The owner's numbers, and what strength, limits and a lifted penalty make of them.")]
    public void AgreedNumbers()
    {
        using (Assert.EnterMultipleScope())
        {
            AssertNumbers("GunSpread", 1.3f, 1f, 1f, 1f);
            AssertNumbers("ShuttleHandling", 0.75f, 1f, 1.1f, 1.2f);
            AssertNumbers("MechSpeed", 0.85f, 1f, 1.05f, 1.1f);
            AssertNumbers("SurgerySpeed", 1f, 1.25f, 1.5f, 2f);
            AssertNumbers("WireCutBolt", 0.6f, 0f, 0f, 0f);
            AssertNumbers("WireCutBlast", 0.1f, 0f, 0f, 0f);
            AssertNumbers("WireCutEmag", 0.01f, 0f, 0f, 0f);
            AssertNumbers("WirePulseBolt", 1f, 0f, 0f, 0f);
            AssertNumbers("SystemsTime", 1.25f, 1f, 0.85f, 0.75f);
            AssertNumbers("PillWaste", 0.1f, 0f, 0f, 0f);
            AssertNumbers("GrinderTime", 1f, 1f, 0.85f, 0.7f);
            AssertNumbers("KitchenTime", 1f, 1f, 0.85f, 0.7f);
            AssertNumbers("HarvestExtra", 0f, 0f, 0.2f, 0.4f);
            AssertNumbers("ArtifactPoints", 1f, 1f, 1.05f, 1.1f);

            var panel = SProtoMan.Index(PanelTime);
            Assert.That(CrewSkillMath.Factor(panel, CrewSkillLevel.Unfamiliar, true, 0.5f), Is.EqualTo(1.125f).Within(0.0001f));
            Assert.That(CrewSkillMath.Factor(panel, CrewSkillLevel.Unfamiliar, false, 1f), Is.EqualTo(1f), "A lifted penalty still counts.");
            Assert.That(CrewSkillMath.Factor(panel, CrewSkillLevel.Expert, false, 1f), Is.EqualTo(0.65f).Within(0.0001f), "A lifted penalty took a bonus away.");
            Assert.That(CrewSkillMath.Factor(panel, CrewSkillLevel.Expert, true, 50f), Is.EqualTo(CrewSkillMath.MinTime), "Skill cut more than half of the time.");

            // "Always" stays always at any strength above 0; the rolled chances are scaled.
            var pulse = SProtoMan.Index(WirePulseBolt);
            var cut = SProtoMan.Index(WireCutBolt);
            Assert.That(CrewSkillMath.Factor(pulse, CrewSkillLevel.Unfamiliar, true, 0.1f), Is.EqualTo(1f));
            Assert.That(CrewSkillMath.Factor(cut, CrewSkillLevel.Unfamiliar, true, 0.5f), Is.EqualTo(0.3f).Within(0.0001f));
            Assert.That(CrewSkillMath.Factor(cut, CrewSkillLevel.Unfamiliar, true, 5f), Is.EqualTo(1f));
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("A trained colleague beside the worker helps with timed work on engine machines, by hand on chemicals and in the lab, and with nothing else.")]
    public void ApprenticeWork()
    {
        var helped = SProtoMan.EnumeratePrototypes<CrewSkillEffectPrototype>().Where(effect => effect.Apprentices).ToList();
        string[] agreed = ["SystemsTime", "HandMixTime", "LabTime"];
        Assert.That(helped.Select(effect => effect.ID), Is.EquivalentTo(agreed));
        Assert.That(helped.Select(effect => effect.Kind), Has.All.EqualTo(CrewSkillEffectKind.Time));
    }

    private void AssertNumbers(string id, params float[] numbers)
    {
        var effect = SProtoMan.Index<CrewSkillEffectPrototype>(id);
        foreach (var level in Enum.GetValues<CrewSkillLevel>())
        {
            Assert.That(CrewSkillMath.Factor(effect, level, true, 1f), Is.EqualTo(numbers[(int) level]).Within(0.0001f), $"{id} at {level}");
        }
    }
}
