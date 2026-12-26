// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Physics.Controllers;
using Content.Server.Shuttles.Components;
using Content.Server.Shuttles.Systems;
using Content.Shared.Mech.Systems;
using Content.Shared.Movement.Components;
using Content.Shared.Movement.Systems;
using Content.Shared.Shuttles.Components;
using Content.Shared.Vehicle.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Physics.Components;
using Robust.Shared.Physics.Systems;
using Robust.Shared.Timing;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// What the Helm skill does to a shuttle and to the walking speed of a mech.
/// </summary>
[TestOf(typeof(SharedCrewSkillsSystem))]
public sealed class CrewSkillHelmTest : CrewSkillGameTest
{
    private const string Mech = "MechRipleyBattery";

    // Small enough that no speed limit of the one-tile test shuttle cuts the numbers.
    private const float Thrust = 10f;
    private const float Turning = 0.1f;

    [SidedDependency(Side.Server)] private MoverController _mover = default!;
    [SidedDependency(Side.Server)] private ShuttleConsoleSystem _consoles = default!;
    [SidedDependency(Side.Server)] private SharedPhysicsSystem _physics = default!;
    [SidedDependency(Side.Server)] private SharedTransformSystem _transform = default!;
    [SidedDependency(Side.Server)] private MechSystem _mechs = default!;
    [SidedDependency(Side.Server)] private SharedContainerSystem _containers = default!;
    [SidedDependency(Side.Server)] private VehicleSystem _vehicles = default!;

    private EntityUid _shuttle;
    private EntityUid _console;

    /// <summary>
    /// Makes penalties apply although the station is nearly empty.
    /// </summary>
    private async Task ApplyPenalties()
    {
        await IgnoreSmallCrew();
        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        await Look(true);
    }

    private void SetHelm(EntityUid mind, CrewSkillLevel level)
    {
        Skills.AdminSetLevel(mind, Helm, level, "test");
    }

    #region Shuttles

    /// <summary>
    /// A shuttle of one tile with a console and the same thrust in every direction.
    /// </summary>
    private async Task MakeShuttle()
    {
        var map = await CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            _shuttle = map.Grid.Owner;
            _console = SSpawnAtPosition("ComputerShuttle", map.GridCoords);

            var shuttle = SEntMan.GetComponent<ShuttleComponent>(_shuttle);
            Array.Fill(shuttle.LinearThrust, Thrust);
            shuttle.AngularThrust = Turning;
        });
    }

    /// <summary>
    /// Puts someone at the console of the shuttle. Must run on the server thread.
    /// </summary>
    private void Seat(EntityUid body)
    {
        _transform.SetCoordinates(body, SEntMan.GetComponent<TransformComponent>(_console).Coordinates);
        SEntMan.EnsureComponent<PilotComponent>(body);
        _consoles.AddPilot(_console, body, SEntMan.GetComponent<ShuttleConsoleComponent>(_console));
        Assert.That(SEntMan.GetComponent<PilotComponent>(body).Console, Is.EqualTo(_console), "Nobody sits at the console.");
    }

    /// <summary>
    /// What the shuttle does with the buttons these pilots hold, for one step of the game. Must run on the server thread.
    /// </summary>
    private (Vector2 Force, float Torque) Steer(Vector2 velocity, float spin, params (EntityUid Body, ShuttleButtons Buttons)[] pilots)
    {
        var physics = SEntMan.GetComponent<PhysicsComponent>(_shuttle);
        _physics.ResetDynamics(_shuttle, physics);
        _physics.SetLinearVelocity(_shuttle, velocity, body: physics);
        _physics.SetAngularVelocity(_shuttle, spin, body: physics);

        foreach (var (body, buttons) in pilots)
        {
            var pilot = SEntMan.GetComponent<PilotComponent>(body);
            pilot.HeldButtons = buttons;
            pilot.LastInputTick = GameTick.Zero; // Or a second step in the same tick adds to the first.
        }

        _mover.UpdateBeforeSolve(false, 1f / 60f);
        var result = (physics.Force, physics.Torque);

        foreach (var (body, _) in pilots)
        {
            SEntMan.GetComponent<PilotComponent>(body).HeldButtons = ShuttleButtons.None;
        }

        _physics.ResetDynamics(_shuttle, physics);
        return result;
    }

    /// <summary>
    /// The thrust forward as a share of the normal thrust.
    /// </summary>
    private float Forward(params (EntityUid Body, ShuttleButtons Buttons)[] pilots)
    {
        return Steer(Vector2.Zero, 0f, pilots).Force.Length() / Thrust;
    }

    private void AssertHandling(EntityUid body, float expected, string what)
    {
        Assert.That(Forward((body, ShuttleButtons.StrafeUp)), Is.EqualTo(expected).Within(0.001f), $"{what}: thrust");

        var turning = Steer(Vector2.Zero, 0f, (body, ShuttleButtons.RotateRight)).Torque;
        Assert.That(turning, Is.EqualTo(-Turning * expected).Within(0.0001f), $"{what}: turning");

        var (force, torque) = Steer(new Vector2(10f, 0f), 1f, (body, ShuttleButtons.Brake));
        Assert.That(force.X, Is.EqualTo(-Thrust * ShuttleComponent.BrakeCoefficient * expected).Within(0.01f), $"{what}: braking");
        Assert.That(torque, Is.EqualTo(-Turning * ShuttleComponent.BrakeCoefficient * expected).Within(0.0001f), $"{what}: braking a turn");
    }

    [Test]
    [Description("Thrust, turning and braking follow the level of the pilot, and are normal without a penalty or without skills.")]
    public async Task ShuttleHandling()
    {
        await ApplyPenalties();
        var (_, mind) = await Join("Visitor");
        await MakeShuttle();

        await Server.WaitAssertion(() =>
        {
            var pilot = Body(mind);
            Seat(pilot);

            using (Assert.EnterMultipleScope())
            {
                foreach (var (level, expected) in new[]
                         {
                             (CrewSkillLevel.Unfamiliar, 0.75f),
                             (CrewSkillLevel.Familiar, 1f),
                             (CrewSkillLevel.Skilled, 1.1f),
                             (CrewSkillLevel.Expert, 1.2f),
                         })
                {
                    SetHelm(mind, level);
                    AssertHandling(pilot, expected, $"{level}");
                }

                var stranger = SpawnBody("MobHuman");
                Seat(stranger);
                AssertHandling(stranger, 1f, "someone without skills");
            }

            SetHelm(mind, CrewSkillLevel.Unfamiliar);
        });

        await OverrideCVar(Side.Server, CrewSkillCVars.Penalties, false);
        await Server.WaitAssertion(() => AssertHandling(Body(mind), 1f, "penalties switched off"));
    }

    [Test]
    [Description("Two pilots average, each with their own skill. Someone who only looks at the console has no effect.")]
    public async Task TwoPilots()
    {
        await ApplyPenalties();
        var (_, novice) = await Join("Visitor");
        var (_, expert) = await Join("Visitor");
        await MakeShuttle();

        await Server.WaitAssertion(() =>
        {
            SetHelm(novice, CrewSkillLevel.Unfamiliar);
            SetHelm(expert, CrewSkillLevel.Expert);
            var (weak, strong) = (Body(novice), Body(expert));
            Seat(weak);
            Seat(strong);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Forward((weak, ShuttleButtons.StrafeUp), (strong, ShuttleButtons.StrafeUp)), Is.EqualTo(0.975f).Within(0.001f), "both");
                Assert.That(Forward((weak, ShuttleButtons.None), (strong, ShuttleButtons.StrafeUp)), Is.EqualTo(1.2f).Within(0.001f), "the expert alone");
                Assert.That(Forward((weak, ShuttleButtons.StrafeUp), (strong, ShuttleButtons.None)), Is.EqualTo(0.75f).Within(0.001f), "the novice alone");
                Assert.That(Forward((weak, ShuttleButtons.None), (strong, ShuttleButtons.None)), Is.Zero, "nobody steers");

                // One turns and one flies ahead: each number is that pilot's own.
                var (force, torque) = Steer(Vector2.Zero, 0f, (weak, ShuttleButtons.RotateRight), (strong, ShuttleButtons.StrafeUp));
                Assert.That(force.Length(), Is.EqualTo(Thrust * 1.2f).Within(0.01f));
                Assert.That(torque, Is.EqualTo(-Turning * 0.75f).Within(0.0001f));
            }
        });
    }

    [Test]
    [Description("A pilot is told about the penalty when they steer, not when they look at the console, and only while it applies.")]
    public async Task ShuttlePenaltyIsExplained()
    {
        await ApplyPenalties();
        var (_, mind) = await Join("Visitor");
        await MakeShuttle();

        await Server.WaitAssertion(() =>
        {
            var pilot = Body(mind);
            var record = SEntMan.GetComponent<CrewSkillRecordComponent>(mind);
            Seat(pilot);

            Forward((pilot, ShuttleButtons.StrafeUp));
            Assert.That(record.NextNotice, Is.Empty, "Told although Familiar.");

            SetHelm(mind, CrewSkillLevel.Unfamiliar);
            Forward((pilot, ShuttleButtons.None));
            Assert.That(record.NextNotice, Is.Empty, "Told without steering.");

            Forward((pilot, ShuttleButtons.StrafeUp));
            Assert.That(record.NextNotice.Keys.Select(skill => skill.Id), Is.EquivalentTo(new[] { Helm }));
        });
    }

    #endregion

    #region Mechs

    /// <summary>
    /// The walking speed of a mech as a share of its normal speed. Must run on the server thread.
    /// </summary>
    private void AssertSpeed(EntityUid mech, float expected, string what)
    {
        var speed = SEntMan.GetComponent<MovementSpeedModifierComponent>(mech);
        Assert.That(speed.WalkSpeedModifier, Is.EqualTo(expected).Within(0.001f), what);
        Assert.That(speed.SprintSpeedModifier, Is.EqualTo(expected).Within(0.001f), what);
    }

    private IReadOnlyList<EntityUid> InCockpit(EntityUid mech)
    {
        return _containers.GetContainer(mech, "mech-pilot-slot").ContainedEntities;
    }

    private void Enter(EntityUid mech, EntityUid body)
    {
        Assert.That(_vehicles.TryEnter(mech, body), Is.True, "Could not get into the mech.");
        Assert.That(InCockpit(mech), Is.EqualTo(new[] { body }));
    }

    [Test]
    [Description("A mech walks at the speed its pilot's skill gives, follows a change while they sit in it, and is normal again when they climb out or are teleported.")]
    public async Task MechSpeed()
    {
        await ApplyPenalties();
        var (_, mind) = await Join("Visitor");
        var mech = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            var pilot = Body(mind);
            mech = SpawnBody(Mech);

            using (Assert.EnterMultipleScope())
            {
                AssertSpeed(mech, 1f, "empty");

                // Entering and leaving at each level.
                foreach (var (level, expected) in new[]
                         {
                             (CrewSkillLevel.Unfamiliar, 0.85f),
                             (CrewSkillLevel.Familiar, 1f),
                             (CrewSkillLevel.Skilled, 1.05f),
                             (CrewSkillLevel.Expert, 1.1f),
                         })
                {
                    SetHelm(mind, level);
                    AssertSpeed(mech, 1f, $"{level} outside");
                    Enter(mech, pilot);
                    AssertSpeed(mech, expected, $"{level} inside");
                    Assert.That(_vehicles.TryExit(mech), Is.True);
                    AssertSpeed(mech, 1f, $"{level} climbed out");
                }

                // Learning while seated.
                SetHelm(mind, CrewSkillLevel.Unfamiliar);
                Enter(mech, pilot);
                AssertSpeed(mech, 0.85f, "before the lesson");
                SetHelm(mind, CrewSkillLevel.Familiar);
                AssertSpeed(mech, 1f, "after the first lesson");
                SetHelm(mind, CrewSkillLevel.Skilled);
                AssertSpeed(mech, 1.05f, "after the second lesson");

                // Moving the pilot takes them out without the mech's own eject.
                _transform.SetCoordinates(pilot, SEntMan.GetComponent<TransformComponent>(mech).Coordinates.Offset(new Vector2(1f, 0f)));
                Assert.That(InCockpit(mech), Is.Empty);
                Assert.That(_mechs.TryGetMech(pilot, out _), Is.False);
                AssertSpeed(mech, 1f, "teleported away");

                // Their skills no longer matter to it.
                SetHelm(mind, CrewSkillLevel.Expert);
                AssertSpeed(mech, 1f, "a change after leaving");

                var stranger = SpawnBody("MobHuman");
                Enter(mech, stranger);
                AssertSpeed(mech, 1f, "someone without skills");
                Assert.That(_vehicles.TryExit(mech), Is.True);
            }

            SetHelm(mind, CrewSkillLevel.Unfamiliar);
            Enter(mech, pilot);
            AssertSpeed(mech, 0.85f, "before the penalty is off");
        });

        await OverrideCVar(Side.Server, CrewSkillCVars.Penalties, false);
        await Server.WaitAssertion(() => AssertSpeed(mech, 1f, "penalties switched off"));
    }

    [Test]
    [Description("A pilot is told about the penalty when they get into a mech, and not when there is none.")]
    public async Task MechPenaltyIsExplained()
    {
        await ApplyPenalties();
        var (_, mind) = await Join("Visitor");

        await Server.WaitAssertion(() =>
        {
            var pilot = Body(mind);
            var mech = SpawnBody(Mech);
            var record = SEntMan.GetComponent<CrewSkillRecordComponent>(mind);

            Enter(mech, pilot);
            Assert.That(_vehicles.TryExit(mech), Is.True);
            Assert.That(record.NextNotice, Is.Empty, "Told although Familiar.");

            SetHelm(mind, CrewSkillLevel.Unfamiliar);
            Assert.That(record.NextNotice, Is.Empty, "Told outside a mech.");
            Enter(mech, pilot);
            Assert.That(record.NextNotice.Keys.Select(skill => skill.Id), Is.EquivalentTo(new[] { Helm }));
        });
    }

    [Test]
    [Description("The pilot's own client has the same walking speed as the server, also when it works it out itself.")]
    public async Task MechClientAgrees()
    {
        await ApplyPenalties();
        var mind = await JoinAs(ServerSession!, "Visitor");
        var mech = EntityUid.Invalid;

        await Server.WaitAssertion(() =>
        {
            mech = SpawnBody(Mech);
            Enter(mech, Body(mind));
        });

        foreach (var (level, expected) in new[] { (CrewSkillLevel.Expert, 1.1f), (CrewSkillLevel.Unfamiliar, 0.85f) })
        {
            await Server.WaitAssertion(() =>
            {
                SetHelm(mind, level);
                AssertSpeed(mech, expected, $"{level} on the server");
            });
            await RunTicksSync(10);

            await Client.WaitAssertion(() =>
            {
                var uid = CEntMan.GetEntity(SEntMan.GetNetEntity(mech));
                var speed = CEntMan.GetComponent<MovementSpeedModifierComponent>(uid);
                Assert.That(speed.SprintSpeedModifier, Is.EqualTo(expected).Within(0.001f), $"The client was sent something else at {level}.");

                CEntMan.System<MovementSpeedModifierSystem>().RefreshMovementSpeedModifiers(uid);
                Assert.That(speed.WalkSpeedModifier, Is.EqualTo(expected).Within(0.001f), $"The client disagrees at {level}.");
                Assert.That(speed.SprintSpeedModifier, Is.EqualTo(expected).Within(0.001f), $"The client disagrees at {level}.");
            });
        }
    }

    #endregion
}
