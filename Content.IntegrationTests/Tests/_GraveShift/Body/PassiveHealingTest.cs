// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Threading.Tasks;
using Content.Goobstation.Shared.Wraith.Revenant;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Mobs;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The slow healing by oneself pauses for 5 seconds after damage.
/// </summary>
[TestOf(typeof(PassiveDamageSystem))]
public sealed class PassiveHealingTest : GameTest
{
    // Only the server counts the damage.
    public override PoolSettings PoolSettings => new() { Connected = false };

    private static readonly ProtoId<RandomHumanoidSettingsPrototype> Conquest = "Conquest";
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(5);

    [SidedDependency(Side.Server)] private readonly DamageableSystem _damageable = default!;
    [SidedDependency(Side.Server)] private readonly WraithRevenantSystem _revenant = default!;

    private float GetBlunt(EntityUid uid)
    {
        return SEntMan.GetComponent<DamageableComponent>(uid).Damage.DamageDict.GetValueOrDefault("Blunt").Float();
    }

    [Test]
    public async Task EverySpeciesPauses()
    {
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
            {
                if (SProtoMan.Index(species.Prototype).TryComp<PassiveDamageComponent>(out var passive, SEntMan.ComponentFactory))
                    Assert.That(passive.IntervalHaltOnDamageTaken, Is.EqualTo(Pause), species.ID);
            }
        }));
    }

    [Test]
    public async Task PlayableCreaturesPause([Values("MobRatKing", "MobCosmicColossusLone", "BaseMobShadowlingAscendant", "MobBingle", "CMMobXenoBurrower", "MobHastur", "MobBingleCargo", "MobWraith")] string creature)
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.Index<EntityPrototype>(creature).TryComp<PassiveDamageComponent>(out var passive, SEntMan.ComponentFactory));
            Assert.That(passive!.IntervalHaltOnDamageTaken, Is.EqualTo(Pause));
        });
    }

    [Test]
    [Description("Conquest gets its healing from the settings of a random humanoid.")]
    public async Task ConquestPauses()
    {
        await Server.WaitAssertion(() =>
        {
            var components = SProtoMan.Index(Conquest).Components;
            Assert.That(components, Is.Not.Null);
            Assert.That(components!.TryGetComponent(SEntMan.ComponentFactory, out PassiveDamageComponent? passive));
            Assert.That(passive!.IntervalHaltOnDamageTaken, Is.EqualTo(Pause));
        });
    }

    [Test]
    public async Task HealingWaitsAfterAHit([Values("MobHuman", "MobSlimePerson", "MobVox")] string species)
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        var hurt = 0f;
        float Blunt() => GetBlunt(user);

        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAtPosition(species, map.GridCoords);
            // Only the healing by oneself may change the damage.
            SEntMan.RemoveComponent<BarotraumaComponent>(user);
            _damageable.TryChangeDamage(user, new DamageSpecifier { DamageDict = { ["Blunt"] = 10 } }, true);
            hurt = Blunt();
            Assert.That(hurt, Is.GreaterThan(0f));
        });
        await RunSeconds(4);
        await Server.WaitAssertion(() => Assert.That(Blunt(), Is.EqualTo(hurt)));
        await RunSeconds(5);
        await Server.WaitAssertion(() => Assert.That(Blunt(), Is.LessThan(hurt)));
    }

    [Test]
    [Description("A body held by a revenant decays every second. Its own decay must not count as a hit that pauses it.")]
    public async Task RevenantKeepsDecaying()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        PassiveDamageComponent passive = default!;
        var hurt = 0f;
        var decay = 0f;
        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            // Only the decay may change the damage.
            SEntMan.RemoveComponent<BarotraumaComponent>(user);
            passive = SEntMan.GetComponent<PassiveDamageComponent>(user);
            var revenant = SEntMan.AddComponent<WraithRevenantComponent>(user);
            _revenant.SetPassiveDamageValues((user, revenant), new DamageSpecifier { DamageDict = { ["Blunt"] = 1 } }, [MobState.Alive]);
            // A human's own healing, which the revenant turns into decay, works only on limbs that are hurt already.
            _damageable.TryChangeDamage(user, new DamageSpecifier { DamageDict = { ["Blunt"] = 5 } }, true);
            hurt = GetBlunt(user);
            Assert.That(hurt, Is.GreaterThan(0f));
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            decay = GetBlunt(user);
            Assert.That(decay, Is.GreaterThan(hurt), "Nothing decays.");
            Assert.That(passive.NextDamage - SGameTiming.CurTime, Is.LessThanOrEqualTo(TimeSpan.FromSeconds(1)));
        });
        await RunSeconds(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(GetBlunt(user), Is.GreaterThan(decay), "The decay stopped.");
            SEntMan.RemoveComponent<WraithRevenantComponent>(user);
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(passive.IntervalHaltOnDamageTaken, Is.EqualTo(Pause)));
    }
}
