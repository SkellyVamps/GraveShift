// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.MartialArts;
using Content.Goobstation.Common.Weapons.DelayedKnockdown;
using Content.Goobstation.Shared.MartialArts.Components;
using Content.Goobstation.Shared.MartialArts.Events;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Gravity;
using Content.Shared._Goobstation.Heretic.Components;
using Content.Shared._Goobstation.Wizard.Mutate;
using Content.Shared._Goobstation.Wizard.Spellblade;
using Content.Shared._Shitcode.Heretic.Components;
using Content.Shared._Shitcode.Weapons.Misc;
using Content.Shared.Actions.Components;
using Content.Shared.Damage.Components;
using Content.Shared.Gravity;
using Content.Shared.Heretic;
using Content.Shared.StatusEffectNew;
using Content.Shared.StepTrigger.Systems;
using Content.Shared.Stunnable;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.UnitTesting.Pool;

namespace Content.IntegrationTests.Tests._GraveShift.StatusEffects;

/// <summary>
/// What each protection against stuns stops, and what it leaves alone.
/// </summary>
[TestFixture, TestOf(typeof(SharedStunSystem))]
public sealed class StunProtectionTest : GameTest
{
    public enum Protection
    {
        None,
        Hulk,
        Rustbringer,
        Realignment,
        Shield,
        WeakShield,
        RustCharge,
    }

    private const string Human = "MobHuman";
    private const string Rust = "PlatingRust";
    private const string Plating = "Plating";
    private const string Soap = "Soap";
    private const string DelayedKnockdownWeapon = "BlueshieldMace";

    private static readonly EntProtoId Muted = "StatusEffectMuted";
    private static readonly EntProtoId ForcedSleep = "StatusEffectForcedSleeping";
    private static readonly ProtoId<ComboPrototype> DirtyKill = "DirtyKill";
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [SidedDependency(Side.Server)] private readonly SharedStunSystem _stun = default!;
    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _status = default!;
    [SidedDependency(Side.Server)] private readonly GravitySystem _gravity = default!;

    /// <summary>
    /// Nobody can be knocked down while weightless, so without gravity every protection would seem to work.
    /// </summary>
    private async Task<TestMapData> CreateMapWithGravity(string tile = Plating)
    {
        var map = await Pair.CreateTestMap(true, tile);
        await Server.WaitPost(() => _gravity.EnableGravity(map.Grid, SEntMan.EnsureComponent<GravityComponent>(map.Grid)));
        return map;
    }

    private EntityUid Spawn(EntityCoordinates coordinates, Protection protection)
    {
        var mob = SSpawnAtPosition(Human, coordinates);
        Protect(mob, protection);
        return mob;
    }

    private void Protect(EntityUid mob, Protection protection)
    {
        switch (protection)
        {
            case Protection.Hulk:
                SEntMan.EnsureComponent<HulkComponent>(mob);
                break;
            case Protection.Rustbringer:
                SEntMan.EnsureComponent<RustbringerComponent>(mob);
                break;
            case Protection.Realignment:
                SEntMan.EnsureComponent<RealignmentComponent>(mob);
                break;
            case Protection.Shield:
                SEntMan.EnsureComponent<ShieldedComponent>(mob);
                break;
            case Protection.WeakShield:
                SEntMan.EnsureComponent<ShieldedComponent>(mob).AntiStun = false;
                break;
            case Protection.RustCharge:
                SEntMan.EnsureComponent<RustChargeComponent>(mob);
                break;
        }
    }

    private bool IsStunned(EntityUid mob)
    {
        return _status.HasStatusEffect(mob, SharedStunSystem.StunId);
    }

    [Test]
    [Description("Each protection stops stuns, knockdowns or both, and nothing else.")]
    [TestCase(Protection.None, Plating, false, false)]
    [TestCase(Protection.Hulk, Plating, true, true)]
    [TestCase(Protection.Rustbringer, Rust, true, true)]
    [TestCase(Protection.Rustbringer, Plating, false, false)]
    [TestCase(Protection.Realignment, Plating, true, true)]
    [TestCase(Protection.Shield, Plating, true, false)]
    [TestCase(Protection.WeakShield, Plating, false, false)]
    [TestCase(Protection.RustCharge, Plating, false, true)]
    public async Task Protects(Protection protection, string tile, bool stopsStun, bool stopsKnockdown)
    {
        var map = await CreateMapWithGravity(tile);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                var mob = Spawn(map.GridCoords, protection);
                Assert.That(_stun.TryUpdateStunDuration(mob, Second * 5), Is.EqualTo(!stopsStun), "Stun");
                Assert.That(IsStunned(mob), Is.EqualTo(!stopsStun), "Stun");

                mob = Spawn(map.GridCoords, protection);
                Assert.That(_stun.TryUpdateParalyzeDuration(mob, Second * 5), Is.EqualTo(!stopsStun), "Paralysis");
                Assert.That(IsStunned(mob), Is.EqualTo(!stopsStun), "Paralysis");
                if (stopsStun)
                    Assert.That(SEntMan.HasComponent<KnockedDownComponent>(mob), Is.False, "Paralysis that was stopped still knocks down.");

                mob = Spawn(map.GridCoords, protection);
                Assert.That(_stun.TryKnockdown(mob, Second * 5), Is.EqualTo(!stopsKnockdown), "Knockdown");
                Assert.That(SEntMan.HasComponent<KnockedDownComponent>(mob), Is.EqualTo(!stopsKnockdown), "Knockdown");

                // Nobody can lie down in the middle of a charge.
                mob = Spawn(map.GridCoords, protection);
                Assert.That(_stun.TryKnockdown(mob, null, autoStand: false, drop: false),
                    Is.EqualTo(protection != Protection.RustCharge),
                    "Lying down on purpose");

                mob = Spawn(map.GridCoords, protection);
                Assert.That(_status.TryUpdateStatusEffectDuration(mob, Muted, Second * 5), Is.True, "Another effect");
                Assert.That(_status.TryUpdateStatusEffectDuration(mob, ForcedSleep, Second * 5), Is.True, "Forced sleep");
            }
        });
    }

    [Test]
    [Description("Protections against stuns alone do not keep anyone from slipping, and running over soap makes no hulk roar.")]
    [TestCase(Protection.None, true)]
    [TestCase(Protection.Shield, true)]
    [TestCase(Protection.Hulk, false)]
    [TestCase(Protection.Realignment, false)]
    public async Task Slips(Protection protection, bool slips)
    {
        var map = await CreateMapWithGravity();

        await Server.WaitAssertion(() =>
        {
            var mob = Spawn(map.GridCoords, protection);
            var soap = SSpawnAtPosition(Soap, map.GridCoords);

            // What happens when someone runs over it.
            var attempt = new StepTriggerAttemptEvent { Source = soap, Tripper = mob };
            SEntMan.EventBus.RaiseLocalEvent(soap, ref attempt);
            if (attempt.Continue && !attempt.Cancelled)
            {
                var step = new StepTriggeredOffEvent(soap, mob);
                SEntMan.EventBus.RaiseLocalEvent(soap, ref step);
            }

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.HasComponent<KnockedDownComponent>(mob), Is.EqualTo(slips));
                Assert.That(IsStunned(mob), Is.EqualTo(protection == Protection.None));
            }

            if (protection != Protection.Hulk)
                return;

            var hulk = SEntMan.GetComponent<HulkComponent>(mob);
            Assert.That(hulk.NextRoar, Is.EqualTo(TimeSpan.Zero), "Roared at a piece of soap.");
            Assert.That(_stun.TryUpdateStunDuration(mob, Second), Is.False);
            Assert.That(hulk.NextRoar, Is.GreaterThan(TimeSpan.Zero), "Did not roar at a stun.");
        });
    }

    [Test]
    [Description("The shield does not stop the knockdown that follows a hit with the blueshield's baton.")]
    [TestCase(Protection.None, true)]
    [TestCase(Protection.Shield, true)]
    [TestCase(Protection.Hulk, false)]
    public async Task DelayedKnockdown(Protection protection, bool falls)
    {
        var map = await CreateMapWithGravity();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = Spawn(map.GridCoords, protection);
            var weapon = SSpawnAtPosition(DelayedKnockdownWeapon, map.GridCoords);
            SEntMan.EventBus.RaiseLocalEvent(weapon,
                new StaminaDamageMeleeHitEvent([(mob, SEntMan.GetComponent<StaminaComponent>(mob))], null));

            Assert.That(SEntMan.HasComponent<DelayedKnockdownComponent>(mob), Is.EqualTo(falls));
            if (falls)
                SEntMan.GetComponent<DelayedKnockdownComponent>(mob).Time = 0f;
        });

        await RunTicksSync(2);
        await Server.WaitAssertion(() => Assert.That(SEntMan.HasComponent<KnockedDownComponent>(mob), Is.EqualTo(falls)));
    }

    [Test]
    [Description("Whoever becomes immune while stunned stays stunned, but no longer than before.")]
    public async Task RunningStunIsNotProlonged()
    {
        var map = await CreateMapWithGravity();

        await Server.WaitAssertion(() =>
        {
            var mob = Spawn(map.GridCoords, Protection.None);
            Assert.That(_stun.TryUpdateStunDuration(mob, Second * 5), Is.True);
            Assert.That(_stun.TryUpdateStunDuration(mob, Second * 6), Is.True, "Without a protection it can be prolonged.");
            var end = End(mob);

            Protect(mob, Protection.Shield);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_stun.TryUpdateStunDuration(mob, Second * 10), Is.False);
                Assert.That(_stun.TryAddStunDuration(mob, Second * 10), Is.False);
                Assert.That(IsStunned(mob), Is.True);
                Assert.That(End(mob), Is.EqualTo(end));
            }
        });

        TimeSpan? End(EntityUid mob)
        {
            Assert.That(_status.TryGetTime(mob, SharedStunSystem.StunId, out var time), Is.True);
            return time.EndEffectTime;
        }
    }

    [Test]
    [Description("A knockdown that Rust Charge stops does not turn into a stun.")]
    public async Task ChargeIsNotStunnedInstead()
    {
        var map = await CreateMapWithGravity();

        await Server.WaitAssertion(() =>
        {
            var mob = Spawn(map.GridCoords, Protection.RustCharge);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(_stun.KnockdownOrStun(mob, Second * 5), Is.False);
                Assert.That(IsStunned(mob), Is.False);
            }
        });
    }

    [Test]
    [Description("Realignment ends a stun and a knockdown, and keeps new ones away while it lasts.")]
    public async Task RealignmentShakesStunsOff()
    {
        var map = await CreateMapWithGravity();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = Spawn(map.GridCoords, Protection.None);
            Assert.That(_stun.TryUpdateParalyzeDuration(mob, Second * 20), Is.True);
            Assert.That(IsStunned(mob), Is.True);

            // Any action will do. The real one also asks for a heretic with a magic item.
            var action = SSpawnAtPosition("ActionThankDriver", map.GridCoords);
            var ev = new EventHereticRealignment
            {
                Performer = mob,
                Action = (action, SEntMan.GetComponent<ActionComponent>(action)),
            };
            SEntMan.EventBus.RaiseLocalEvent(mob, ev, true);
            Assert.That(ev.Handled, Is.True, "Realignment did not run.");
        });

        await RunTicksSync(5);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(IsStunned(mob), Is.False);
                Assert.That(SEntMan.HasComponent<StunnedComponent>(mob), Is.False);
                Assert.That(SEntMan.HasComponent<KnockedDownComponent>(mob), Is.False);
                Assert.That(_stun.TryUpdateParalyzeDuration(mob, Second * 5), Is.False, "Paralysed again.");
                Assert.That(_stun.TryKnockdown(mob, Second * 5), Is.False, "Knocked down again.");
            }
        });
    }

    [Test]
    [Description("Dirty Kill stuns someone who is knocked down, for its own time but no longer than the knockdown lasts.")]
    [TestCase(3)]
    [TestCase(30)]
    [TestCase(0)]
    public async Task DirtyKillStuns(int knockdown)
    {
        var map = await CreateMapWithGravity();

        await Server.WaitAssertion(() =>
        {
            var ninja = Spawn(map.GridCoords, Protection.None);
            var target = Spawn(map.GridCoords, Protection.None);
            SEntMan.EnsureComponent<MartialArtsKnowledgeComponent>(ninja).MartialArtsForm = MartialArtsForms.Ninjutsu;
            var combo = SEntMan.EnsureComponent<CanPerformComboComponent>(ninja);
            combo.CurrentTarget = target;
            combo.BeingPerformed = DirtyKill;

            var left = TimeSpan.Zero;
            if (knockdown > 0)
            {
                Assert.That(_stun.TryKnockdown(target, Second * knockdown), Is.True);
                left = SEntMan.GetComponent<KnockedDownComponent>(target).NextUpdate - SGameTiming.CurTime;
                Assert.That(left, Is.GreaterThan(TimeSpan.Zero));
            }

            SEntMan.EventBus.RaiseLocalEvent(ninja, new DirtyKillPerformedEvent());

            Assert.That(IsStunned(target), Is.EqualTo(knockdown > 0));
            if (knockdown == 0)
                return;

            var most = SProtoMan.Index(DirtyKill).ParalyzeTime;
            Assert.That(_status.TryGetTime(target, SharedStunSystem.StunId, out var time), Is.True);
            Assert.That(time.EndEffectTime - SGameTiming.CurTime, Is.EqualTo(left < most ? left : most));
        });
    }
}
