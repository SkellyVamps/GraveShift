// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cloning;
using Content.Shared.Actions;
using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Eye.Blinking;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Goob's rule: people who are nearly blind from eye damage can close their eyes.
/// </summary>
[TestOf(typeof(EyeBlinkingSystem))]
public sealed class EyeClosingTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly BlindableSystem _blindable = default!;
    [SidedDependency(Side.Server)] private readonly CloningSystem _cloning = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobStates = default!;
    [SidedDependency(Side.Server)] private readonly SharedActionsSystem _actions = default!;

    private const string Action = "ActionToggleEyes";
    private const string Blinker = "GraveShiftEyeClosingTestBlinker";

    [TestPrototypes]
    private const string Prototypes = $"""
        - type: entity
          parent: MobHuman
          id: {Blinker}
          components:
          - type: EyeBlinking
            eyeToggleAction: {Action}
        """;

    private EntityUid[] EyeActions(EntityUid user)
    {
        return _actions.GetActions(user)
            .Where(a => SEntMan.GetComponent<MetaDataComponent>(a.Owner).EntityPrototype?.ID == Action)
            .Select(a => a.Owner)
            .ToArray();
    }

    private void SetDamage(EntityUid user, int damage)
    {
        _blindable.AdjustEyeDamage(user, damage - SEntMan.GetComponent<BlindableComponent>(user).EyeDamage);
        Assert.That(SEntMan.GetComponent<BlindableComponent>(user).EyeDamage, Is.EqualTo(damage));
    }

    private void Toggle(EntityUid user)
    {
        var ev = new ToggleEyesActionEvent { Performer = user };
        SEntMan.EventBus.RaiseLocalEvent(user, ev);
        Assert.That(ev.Handled);
    }

    [Test]
    [Description("Only from 6 damage up to full blindness, and healing opens the eyes again.")]
    public async Task OnlyWhenNearlyBlind()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            var blindable = SEntMan.GetComponent<BlindableComponent>(user);
            Assert.That(EyeActions(user), Is.Empty);

            SetDamage(user, 5);
            Assert.That(EyeActions(user), Is.Empty);

            for (var damage = 6; damage < blindable.MaxDamage; damage++)
            {
                SetDamage(user, damage);
                Assert.That(EyeActions(user), Has.Length.EqualTo(1), $"{damage} eye damage");
            }

            Assert.That(blindable.IsBlind, Is.False);
            Toggle(user);
            Assert.That(blindable.IsBlind);
            Toggle(user);
            Assert.That(blindable.IsBlind, Is.False);

            Toggle(user);
            SetDamage(user, 5);
            Assert.That(EyeActions(user), Is.Empty);
            Assert.That(blindable.IsBlind, Is.False, "Nobody is left with closed eyes they can't open.");

            SetDamage(user, 7);
            Assert.That(EyeActions(user), Has.Length.EqualTo(1));
            Assert.That(blindable.IsBlind, Is.False);

            SetDamage(user, blindable.MaxDamage);
            Assert.That(EyeActions(user), Is.Empty);
            Assert.That(blindable.IsBlind);
        });
    }

    [Test]
    [Description("Dead people have no use for the button. It comes back with them, but not if their eyes were healed meanwhile.")]
    public async Task DeathAndRevival()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            _mobStates.ChangeMobState(user, MobState.Dead);
            SetDamage(user, 7);
            Assert.That(EyeActions(user), Is.Empty);
            _mobStates.ChangeMobState(user, MobState.Critical);
            Assert.That(EyeActions(user), Has.Length.EqualTo(1));

            _mobStates.ChangeMobState(user, MobState.Dead);
            Assert.That(EyeActions(user), Is.Empty);
            SetDamage(user, 0);
            _mobStates.ChangeMobState(user, MobState.Critical);
            Assert.That(EyeActions(user), Is.Empty);
        });
    }

    [Test]
    [Description("A clone has eyes of its own, so it does not get the button of the original.")]
    public async Task ClonesDoNotInheritIt()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            SetDamage(user, 7);
            Assert.That(EyeActions(user), Has.Length.EqualTo(1));

            Assert.That(_cloning.TryCloning(user, map.MapCoords, "CloningPod", out var clone), Is.True);
            Assert.That(SEntMan.GetComponent<BlindableComponent>(clone!.Value).EyeDamage, Is.Zero);
            Assert.That(SEntMan.GetComponent<EyeBlinkingComponent>(clone.Value).EyeToggleAction, Is.Null);
            Assert.That(EyeActions(clone.Value), Is.Empty);
        });
    }

    [Test]
    [Description("Creatures that can always close their eyes keep their button, whatever happens to the eyes.")]
    public async Task OwnButtonStays()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var user = SEntMan.SpawnAtPosition(Blinker, map.GridCoords);
            // The button of such creatures comes with their first change of state.
            _mobStates.ChangeMobState(user, MobState.Critical);
            _mobStates.ChangeMobState(user, MobState.Alive);
            var button = EyeActions(user);
            Assert.That(button, Has.Length.EqualTo(1));

            foreach (var damage in new[] { 7, 0, SEntMan.GetComponent<BlindableComponent>(user).MaxDamage, 0 })
            {
                SetDamage(user, damage);
                Assert.That(EyeActions(user), Is.EqualTo(button), $"{damage} eye damage");
            }
        });
    }

    [Test]
    [Description("The closed eyes reach the player's own screen.")]
    public async Task ReachesTheClient()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            SetDamage(user, 7);
            Toggle(user);
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var uid = CEntMan.GetEntity(SEntMan.GetNetEntity(user));
            Assert.That(CEntMan.GetComponent<BlindableComponent>(uid).IsBlind);
            Assert.That(CEntMan.GetComponent<EyeBlinkingComponent>(uid).Status.HasFlag(BlinkStatus.EyesClosed));
        });
    }
}
