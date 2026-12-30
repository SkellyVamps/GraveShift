// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Common._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Standing;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// Surgery speed: the better of the job's own bonus and the skill, never both.
/// </summary>
[TestOf(typeof(SharedCrewSkillsSystem))]
public sealed class CrewSkillSurgeryTest : CrewSkillGameTest
{
    [SidedDependency(Side.Server)] private SharedSurgerySystem _surgery = default!;
    [SidedDependency(Side.Server)] private SharedDoAfterSystem _doAfter = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private SharedBodySystem _bodies = default!;
    [SidedDependency(Side.Server)] private StandingStateSystem _standing = default!;

    private float SpeedOf(EntityUid user)
    {
        var ev = new GetSurgeryUserSpeedEvent(SEntMan.GetComponentOrNull<SurgerySpeedModifierComponent>(user)?.SpeedModifier ?? 1f);
        SEntMan.EventBus.RaiseLocalEvent(user, ref ev);
        return ev.Speed;
    }

    [Test]
    [Description("Medical jobs keep the speed they had, the Virologist's 1.75 included. Response team medics and visitors get the speed of their skill.")]
    [TestCase("MedicalIntern", 1.25f)]
    [TestCase("Paramedic", 1.25f)]
    [TestCase("Chemist", 1.25f)]
    [TestCase("MedicalDoctor", 1.5f)]
    [TestCase("Brigmedic", 1.5f)]
    [TestCase("Virologist", 1.75f)]
    [TestCase("ChiefMedicalOfficer", 2f)]
    [TestCase("ERTMedical", 2f)]
    [TestCase("Roboticist", 1.25f)]
    [TestCase("Visitor", 1.25f)]
    [TestCase("Passenger", 1f)]
    public async Task JobSpeeds(string job, float expected)
    {
        var (_, mind) = await Join(job);
        await Server.WaitAssertion(() => Assert.That(SpeedOf(Body(mind)), Is.EqualTo(expected).Within(0.001f)));
    }

    [Test]
    [Description("A real operation: its length follows the skill, the better of skill and component counts, and only once.")]
    public async Task RealOperation()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        var (_, mind) = await Join("Passenger");
        await Look(true);

        await Server.WaitAssertion(() =>
        {
            var user = Body(mind);
            var patient = SpawnBody("MobHuman");
            var creature = SpawnBody("MobHuman");
            _standing.Down(patient);
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(creature), Is.False);

            foreach (var surgeon in new[] { user, creature })
            {
                var scalpel = SpawnBody("Scalpel");
                Assert.That(_hands.TryForcePickupAnyHand(surgeon, scalpel, false), Is.True);
                Assert.That(_hands.TrySelect(surgeon, scalpel), Is.True);
            }

            var normal = Length(user, patient);
            var creatureNormal = Length(creature, patient); // Its hands differ from the player's, whose species is random.

            using (Assert.EnterMultipleScope())
            {
                foreach (var (level, speed) in new[]
                         {
                             (CrewSkillLevel.Unfamiliar, 1f), (CrewSkillLevel.Familiar, 1.25f), (CrewSkillLevel.Skilled, 1.5f), (CrewSkillLevel.Expert, 2f),
                         })
                {
                    Skills.AdminSetLevel(mind, ScalpelWork, level, "test");
                    Assert.That(normal / Length(user, patient), Is.EqualTo(speed).Within(0.001), $"{level}");
                }

                var component = SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(user);
                component.SpeedModifier = 1.75f;
                Assert.That(normal / Length(user, patient), Is.EqualTo(2).Within(0.001), "The skill is better.");
                Skills.AdminSetLevel(mind, ScalpelWork, CrewSkillLevel.Skilled, "test");
                Assert.That(normal / Length(user, patient), Is.EqualTo(1.75).Within(0.001), "The component is better.");
                Assert.That(component.SpeedModifier, Is.EqualTo(1.75f), "The skill changed the component.");

                // A cyborg, the autodoc or an operative without a record has only the component.
                Assert.That(SpeedOf(creature), Is.EqualTo(1f));
                SEntMan.EnsureComponent<SurgerySpeedModifierComponent>(creature).SpeedModifier = 1.5f;
                Assert.That(creatureNormal / Length(creature, patient), Is.EqualTo(1.5).Within(0.001));
            }
        });
    }

    /// <summary>
    /// Starts the first cut of an operation, returns how long it would take and stops it.
    /// </summary>
    private double Length(EntityUid user, EntityUid patient)
    {
        var doAfters = SEntMan.GetComponent<DoAfterComponent>(user);
        var first = doAfters.NextId;
        var part = _bodies.GetBodyChildrenOfType(patient, BodyPartType.Head).First().Id;
        Assert.That(_surgery.TryDoSurgeryStep(patient, part, user, "SurgeryOpenIncision", "SurgeryStepOpenIncisionScalpel", out var error), Is.True, $"{error}");

        var started = doAfters.DoAfters.Values.Single(doAfter => doAfter.Index >= first);
        _doAfter.Cancel(started.Id);
        return started.Args.Delay.TotalSeconds;
    }
}
