// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._Shitmed.Damage;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Damage.Systems;
using Content.Shared.Hands.Components;
using Content.Shared.Inventory;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Components;
using Content.Shared.Weapons.Melee;
using Content.Shared.Weapons.Melee.Events;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Which limb a hit lands on, what armour does about it, and when it kills.
/// </summary>
[TestOf(typeof(DamageableSystem))]
public sealed class LimbDamageTest : LimbGameTest
{
    private static readonly EntProtoId Vest = "ClothingOuterArmorBasic";
    private static readonly EntProtoId Helmet = "ClothingHeadHelmetBasic";

    [SidedDependency(Side.Server)] private readonly InventorySystem _inventory = default!;

    private Dictionary<TargetBodyPart, float> DamagePerLimb(EntityUid body)
    {
        return AllTargets.ToDictionary(target => target, target => FindLimb(body, target) is { } limb ? Damageable.GetTotalDamage(limb).Float() : 0f);
    }

    [Test]
    [Description("The aimed limb takes the hit and no other. Armour helps only the limbs it covers.")]
    public async Task AimedLimb([Values] bool armoured)
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);
            if (armoured)
            {
                Assert.That(_inventory.TryEquip(body, SEntMan.SpawnAtPosition(Vest, Coords), "outerClothing", force: true), Is.True);
                Assert.That(_inventory.TryEquip(body, SEntMan.SpawnAtPosition(Helmet, Coords), "head", force: true), Is.True);
            }

            foreach (var aim in AllTargets)
            {
                var share = !armoured ? 1f : aim switch
                {
                    TargetBodyPart.Head => 0.7f,
                    TargetBodyPart.Chest or TargetBodyPart.Groin => 0.55f,
                    _ => 1f,
                };
                var before = DamagePerLimb(body);
                Damageable.TryChangeDamage(body, Damage("Blunt", 5), targetPart: aim, canMiss: false);
                var after = DamagePerLimb(body);
                foreach (var target in AllTargets)
                {
                    Assert.That(after[target] - before[target], Is.EqualTo(target == aim ? 5 * share : 0f).Within(0.02f), $"aimed at {aim}: {target}");
                }

                Assert.That(Damageable.GetTotalDamage(body).Float(), Is.EqualTo(after.Values.Sum()).Within(0.02f), $"aimed at {aim}: the whole body");
            }
        }));
    }

    [Test]
    [Description("Whoever stands may be hit elsewhere, but always on one limb. Whoever lies is hit where it was aimed. A lost limb passes the hit on.")]
    public async Task Misses()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            var body = SpawnMob(Human);

            TargetBodyPart[] Struck(TargetBodyPart aim)
            {
                var before = DamagePerLimb(body);
                Damageable.TryChangeDamage(body, Damage("Blunt", 1), targetPart: aim);
                var after = DamagePerLimb(body);
                Assert.That(after.Values.Sum() - before.Values.Sum(), Is.EqualTo(1f).Within(0.02f), $"aimed at {aim}");
                return AllTargets.Where(target => after[target] > before[target]).ToArray();
            }

            foreach (var aim in AllTargets)
            {
                Assert.That(Struck(aim), Has.Length.EqualTo(1), $"standing, aimed at {aim}");
            }

            Standing.Down(body);
            foreach (var aim in AllTargets)
            {
                Assert.That(Struck(aim), Is.EqualTo(new[] { aim }), $"lying, aimed at {aim}");
            }

            Assert.That(Bodies.TryDetachPart(Limb(body, TargetBodyPart.LeftHand)), Is.True);
            var struck = Struck(TargetBodyPart.LeftHand);
            Assert.That(struck, Has.Length.EqualTo(1), "aimed at a lost hand");
            Assert.That(struck, Does.Not.Contain(TargetBodyPart.LeftHand));
        }));
    }

    [Test]
    [Description("Damage to several limbs is shared out evenly among those that are left. Some kinds always go to head, chest and groin. Healing reaches the wounds wherever they are.")]
    public async Task SharedDamage()
    {
        await Prepare();
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            void Check(EntityUid body, string context, float each, TargetBodyPart where)
            {
                var damage = DamagePerLimb(body);
                foreach (var target in AllTargets)
                {
                    Assert.That(damage[target], Is.EqualTo(where.HasFlag(target) ? each : 0f).Within(0.001f), $"{context}: {target}");
                }

                Assert.That(Damageable.GetTotalDamage(body).Float(), Is.EqualTo(damage.Values.Sum()).Within(0.001f), $"{context}: the whole body");
            }

            foreach (var (where, amount, each) in new[]
                     {
                         (TargetBodyPart.All, 22f, 2f), (TargetBodyPart.Legs, 5f, 2.5f), (TargetBodyPart.Hands, 5f, 2.5f),
                         (TargetBodyPart.FullArms, 10f, 2.5f), (TargetBodyPart.Vital, 6f, 2f),
                     })
            {
                var body = SpawnMob(Human);
                Damageable.TryChangeDamage(body, Damage("Blunt", amount), ignoreResistances: true, targetPart: where);
                Check(body, $"{where}", each, where);
                SEntMan.DeleteEntity(body);
            }

            var armless = SpawnMob(Human);
            Assert.That(Bodies.TryDetachPart(Limb(armless, TargetBodyPart.LeftArm)), Is.True);
            Damageable.TryChangeDamage(armless, Damage("Blunt", 18), ignoreResistances: true, targetPart: TargetBodyPart.All);
            Check(armless, "without an arm", 2, TargetBodyPart.All & ~(TargetBodyPart.LeftArm | TargetBodyPart.LeftHand));

            foreach (var type in new[] { "Asphyxiation", "Bloodloss", "Poison", "Radiation", "Cellular" })
            {
                var body = SpawnMob(Human);
                Damageable.TryChangeDamage(body, Damage(type, 6), ignoreResistances: true, targetPart: TargetBodyPart.LeftArm, canMiss: false);
                Check(body, type, 2, TargetBodyPart.Vital);
                SEntMan.DeleteEntity(body);
            }

            foreach (var target in AllTargets)
            {
                var body = SpawnMob(Human);
                Hit(body, target, "Blunt", 11);
                Damageable.TryChangeDamage(body, Damage("Blunt", -11), ignoreResistances: true, targetPart: TargetBodyPart.All, splitDamage: SplitDamageBehavior.SplitEnsureAll);
                Check(body, $"healing after a hit on {target}", 0, TargetBodyPart.All);
                SEntMan.DeleteEntity(body);
            }

            // Six for each of the two. The leg needs only four and leaves two to the arm.
            var both = SpawnMob(Human);
            Hit(both, TargetBodyPart.LeftArm, "Blunt", 10);
            Hit(both, TargetBodyPart.RightLeg, "Blunt", 4);
            Damageable.TryChangeDamage(both, Damage("Blunt", -12), ignoreResistances: true, targetPart: TargetBodyPart.All, splitDamage: SplitDamageBehavior.SplitEnsureAll);
            Check(both, "healing two limbs", 2, TargetBodyPart.LeftArm);
        }));
    }

    [Test]
    [Description("""
        A badly hurt hand sometimes fails to strike with what it holds, a sound one never does. The chance is one in five, so
        no failure at all in 120 tries would be a one in 400 billion event.
        """)]
    public async Task HurtHandFumbles()
    {
        await Prepare();
        EntityUid body = default;
        var failures = new Dictionary<HandLocation, int> { [HandLocation.Left] = 0, [HandLocation.Right] = 0 };
        await Server.WaitAssertion(() =>
        {
            body = SpawnMob(Human);
            Hit(body, TargetBodyPart.LeftHand, "Caustic", 30);
        });

        // The outcome is fixed for each tick.
        for (var i = 0; i < 120; i++)
        {
            await Server.WaitAssertion(() =>
            {
                foreach (var side in failures.Keys.ToList())
                {
                    var hand = FindHand(body, side);
                    Assert.That(hand, Is.Not.Null, $"{side}");
                    Hands.TrySetActiveHand(body, hand);
                    var ev = new AttemptMeleeEvent(body, body, SEntMan.GetComponent<MeleeWeaponComponent>(body), false);
                    SEntMan.EventBus.RaiseLocalEvent(body, ref ev);
                    if (ev.Cancelled)
                        failures[side]++;
                }
            });
            await RunTicksSync(1);
        }

        Assert.Multiple(() =>
        {
            Assert.That(failures[HandLocation.Left], Is.InRange(1, 119), "hurt hand");
            Assert.That(failures[HandLocation.Right], Is.Zero, "sound hand");
        });
    }

    [Test]
    [Description("Losing the head means death within a minute and nobody gets up without it. Torn off, it puts its owner in critical condition at once. Put back in time, it saves its owner.")]
    public async Task HeadLost()
    {
        await Prepare();
        EntityUid torn = default, cut = default, whole = default, saved = default, head = default;
        (EntityUid Parent, string Slot) place = (default, "");
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            whole = SpawnMob(Human);
            torn = SpawnMob(Human);
            Wounds.AmputateWoundable(Limb(torn, TargetBodyPart.Chest), Limb(torn, TargetBodyPart.Head));
            Assert.That(State(torn), Is.EqualTo(MobState.Critical), "torn off");

            cut = SpawnMob(Human);
            Wounds.AmputateWoundableSafely(Limb(cut, TargetBodyPart.Chest), Limb(cut, TargetBodyPart.Head), amputateChildrenSafely: true);
            Assert.That(State(cut), Is.EqualTo(MobState.Alive), "cut off by a surgeon");
            Assert.That(Standing.IsDown(cut), Is.True, "Stands without a head.");
            Assert.That(Standing.Stand(cut), Is.False, "Got up without a head.");

            saved = SpawnMob(Human);
            head = Limb(saved, TargetBodyPart.Head);
            place = Bodies.GetParentPartAndSlotOrNull(head)!.Value;
            Wounds.AmputateWoundableSafely(place.Parent, head, amputateChildrenSafely: true);
        }));
        await RunSeconds(5);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(State(saved), Is.EqualTo(MobState.Alive));
            Assert.That(Bodies.AttachPart(place.Parent, place.Slot, head), Is.True);
            Assert.That(Standing.Stand(saved), Is.True, "Can't get up with the head back on.");
        }));
        await RunSeconds(57);
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            Assert.That(State(torn), Is.EqualTo(MobState.Dead), "torn off");
            Assert.That(State(cut), Is.EqualTo(MobState.Dead), "cut off by a surgeon");
            Assert.That(State(saved), Is.EqualTo(MobState.Alive), "Died with the head back on.");
            Assert.That(Standing.IsDown(saved), Is.False, "Fell with the head back on.");
            Assert.That(State(whole), Is.EqualTo(MobState.Alive), "The test itself kills.");
        }));
    }

    [Test]
    [Description("""
        Damage to the chest puts its owner in critical condition at 100 and kills at 200. A chest with nothing left of it
        stays where it is, but 400 of heat burn the whole body to ashes.
        """)]
    public async Task ChestDamage()
    {
        await Prepare();
        EntityUid body = default;
        await Server.WaitAssertion(() => Assert.Multiple(() =>
        {
            // Neither of these breaks bones or cuts anything off.
            foreach (var type in new[] { "Caustic", "Heat" })
            {
                body = SpawnMob(Human);
                Hit(body, TargetBodyPart.Chest, type, 95);
                Assert.That(State(body), Is.EqualTo(MobState.Alive), type);
                Hit(body, TargetBodyPart.Chest, type, 10);
                Assert.That(State(body), Is.EqualTo(MobState.Critical), type);
                Hit(body, TargetBodyPart.Chest, type, 90);
                Assert.That(State(body), Is.EqualTo(MobState.Critical), type);
                Hit(body, TargetBodyPart.Chest, type, 10);
                Assert.That(State(body), Is.EqualTo(MobState.Dead), type);
                Assert.That(Woundable(Limb(body, TargetBodyPart.Chest)).WoundableIntegrity.Float(), Is.EqualTo(395f), type);
                if (type == "Caustic")
                {
                    var limbs = LimbsOf(body);
                    Hit(body, TargetBodyPart.Chest, type, 500);
                    Assert.That(Woundable(Limb(body, TargetBodyPart.Chest)).WoundableIntegrity.Float(), Is.Zero);
                    Assert.That(LimbsOf(body), Is.EquivalentTo(limbs));
                    AssertWoundLinks(body, "chest at zero");
                }
            }

            Hit(body, TargetBodyPart.Chest, "Heat", 185);
        }));
        await RunTicksSync(3);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(body), Is.True, "Burnt before 400.");
            Hit(body, TargetBodyPart.Chest, "Heat", 20);
        });
        await RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(SEntMan.EntityExists(body), Is.False, "Not burnt at 410."));
    }

    private MobState State(EntityUid body)
    {
        return SEntMan.GetComponent<MobStateComponent>(body).CurrentState;
    }
}
