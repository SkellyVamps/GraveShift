// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.StatusEffects;
using Content.Goobstation.Shared.Wraith.Events;
using Content.Goobstation.Shared.Xenobiology.Components;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Alert;
using Content.Shared.Damage.Systems;
using Content.Shared.Heretic;
using Content.Shared.Rejuvenate;
using Content.Shared.StatusEffectNew;
using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.StatusEffects;

/// <summary>
/// Pins how the timed effects behaved in the old status effect system: how long they last, what a second use does,
/// who is immune, and what happens to a component the target already had.
/// </summary>
[TestFixture]
public sealed class TimedStatusEffectTest : GameTest
{
    private const string Prefix = "GraveShiftStatusEffect";
    private static readonly EntProtoId Human = "MobHuman";
    private static readonly ProtoId<AlertPrototype> CorporealAlert = "Corporeal";

    /// <summary>Effects that every entity with a receiver can get, and the component each one gives.</summary>
    private static readonly (string Effect, string Component)[] OpenEffects =
    [
        ("Jitter", "Jittering"),
        ("Stasis", "InsideStasis"),
        ("BlurryVision", "BlurryVision"),
        ("Centered", "TileMovement"),
        ("MansusGraspAffected", "MansusGraspAffected"),
        ("Realignment", "Realignment"),
        ("BlockProtectiveBladeShoot", "BlockProtectiveBladeShoot"),
        ("DragonPower", "DragonPowerBuff"),
        ("LossOfSurprise", "NinjutsuLossOfSurprise"),
        ("DemonsBlood", "DemonsBlood"),
        ("DemonsKiss", "DemonsKiss"),
        ("PressureImmunity", "PressureImmunity"),
        ("SpawnSpiderEggs", "SpawnSpiderEggs"),
        ("SpawnSlimes", "SpawnSlimes"),
        ("SpawnEmp", "SpawnEmp"),
        ("SpawnSmoke", "SpawnSmoke"),
        ("SpawnGravityWell", "SpawnGravityWell"),
        ("SpawnFlash", "SpawnFlash"),
        ("ExpelGas", "ExpelGas"),
        ("ScrambleDna", "ScrambleDnaEffect"),
        ("ScrambleLocation", "ScrambleLocationEffect"),
        ("ActivateArtifact", "ActivateArtifactEffect"),
        ("EntropicDegen", "CosmicEntropyDebuff"),
        ("EntropicDegenNonCultist", "CosmicEntropyNonCultist"),
    ];

    /// <summary>Effects that an entity has to name in its receiver, and the component each one gives.</summary>
    private static readonly (string Effect, string Component)[] AllowListEffects =
    [
        ("Electrocution", "Electrocuted"),
        ("Stutter", "StutteringAccent"),
        ("Corporeal", "Corporeal"),
        ("Pacified", "Pacified"),
        ("Vulgarity", "VulgarAccent"),
        ("Dementia", "DementiaAccent"),
    ];

    /// <summary>Effects whose key had no prototype, or that no mob allowed: they never did anything.</summary>
    private static readonly string[] InertEffects =
    [
        "Stun", "KnockedDown", "Drunk", "Adrenaline", "Drowsiness", "RadiationProtection", "SeeingRainbows", "StaminaModifier",
    ];

    private static readonly (string Effect, string Component)[] AllEffects = [.. OpenEffects, .. AllowListEffects];

    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _status = default!;
    [SidedDependency(Side.Server)] private readonly AlertsSystem _alerts = default!;
    [SidedDependency(Side.Server)] private readonly SharedGodmodeSystem _godmode = default!;
    [SidedDependency(Side.Server)] private readonly MetaDataSystem _meta = default!;

    private static EntProtoId Id(string effect) => Prefix + effect;

    private bool Has(EntityUid uid, string component)
    {
        return SEntMan.HasComponent(uid, SEntMan.ComponentFactory.GetRegistration(component).Type);
    }

    private TimeSpan TimeLeft(EntityUid uid, string effect)
    {
        Assert.That(_status.TryGetTime(uid, Id(effect), out var time), Is.True, $"{effect} is not active.");
        Assert.That(time.EndEffectTime, Is.Not.Null);
        return time.EndEffectTime.Value - SGameTiming.CurTime;
    }

    private EntityUid SpawnTarget(EntityCoordinatesHolder map, params string[] allowed)
    {
        var uid = SSpawnAtPosition(Human, map.Coordinates);
        var receiver = SEntMan.EnsureComponent<StatusEffectReceiverComponent>(uid);
        receiver.Allowed = allowed.Select(Id).ToList();
        return uid;
    }

    private async Task<EntityCoordinatesHolder> MakeMap()
    {
        var map = await Pair.CreateTestMap();
        return new EntityCoordinatesHolder(map.GridCoords);
    }

    private sealed record EntityCoordinatesHolder(Robust.Shared.Map.EntityCoordinates Coordinates);

    [Test]
    [Description("Each effect gives its component at once, and takes it away when its time is up.")]
    public async Task GivesComponentForItsDuration([ValueSource(nameof(AllEffects))] (string Effect, string Component) data)
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, data.Effect);
            Assert.That(Has(mob, data.Component), Is.False);
            Assert.That(_status.TryUpdateStatusEffectDuration(mob, Id(data.Effect), Second), Is.True);
            Assert.That(Has(mob, data.Component), Is.True, "The component has to be there right after the call.");
        });

        await RunTicksSync(15);
        await Server.WaitAssertion(() => Assert.That(Has(mob, data.Component), Is.True, "The effect ended too early."));

        await RunTicksSync(20);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Has(mob, data.Component), Is.False, "The effect did not end.");
            Assert.That(_status.HasStatusEffect(mob, Id(data.Effect)), Is.False);
        });
    }

    [Test]
    [Description("Refreshing keeps the longest time, adding sums the times.")]
    public async Task RefreshKeepsLongestAndAddSums()
    {
        var map = await MakeMap();

        await Server.WaitAssertion(() =>
        {
            var mob = SpawnTarget(map, "Pacified");
            var id = TimedStatusEffects.Pacified;

            _status.TryUpdateStatusEffectDuration(mob, id, Second * 10);
            _status.TryUpdateStatusEffectDuration(mob, id, Second * 4);
            Assert.That(TimeLeft(mob, "Pacified"), Is.EqualTo(Second * 10), "A shorter refresh must not shorten the effect.");

            _status.TryUpdateStatusEffectDuration(mob, id, Second * 12);
            Assert.That(TimeLeft(mob, "Pacified"), Is.EqualTo(Second * 12), "A longer refresh replaces the time.");

            _status.TryAddStatusEffectDuration(mob, id, Second * 3);
            Assert.That(TimeLeft(mob, "Pacified"), Is.EqualTo(Second * 15), "Adding sums the times.");

            _status.TryRemoveTime(mob, id, Second * 5);
            Assert.That(TimeLeft(mob, "Pacified"), Is.EqualTo(Second * 10));
        });
    }

    [Test]
    [Description("A component the target already had is not reset, and stays when the effect ends.")]
    public async Task LeavesExistingComponentAlone([ValueSource(nameof(AllowListEffects))] (string Effect, string Component) data)
    {
        var map = await MakeMap();
        EntityUid mob = default;
        IComponent before = default!;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, data.Effect);
            before = SEntMan.ComponentFactory.GetComponent(data.Component);
            SEntMan.AddComponent(mob, before);
            Assert.That(_status.TryUpdateStatusEffectDuration(mob, Id(data.Effect), Second / 2), Is.True);
        });

        await RunTicksSync(25);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_status.HasStatusEffect(mob, Id(data.Effect)), Is.False);
            Assert.That(SEntMan.TryGetComponent(mob, before.GetType(), out var after), Is.True);
            Assert.That(after, Is.SameAs(before));
        });
    }

    [Test]
    [Description("If the component was taken away in the meantime, a longer refresh gives it back.")]
    public async Task LongerRefreshRestoresComponent()
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, "Corporeal");
            var type = SEntMan.ComponentFactory.GetRegistration("Corporeal").Type;

            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.Corporeal, Second / 2);
            SEntMan.RemoveComponent(mob, type);
            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.Corporeal, Second);
            Assert.That(Has(mob, "Corporeal"), Is.True);
        });

        await RunTicksSync(35);
        await Server.WaitAssertion(() => Assert.That(Has(mob, "Corporeal"), Is.False));
    }

    [Test]
    [Description("If the component was taken away in the meantime, a shorter refresh gives it back too, for the time that was left.")]
    [TestCase("Corporeal", "Corporeal")]
    [TestCase("BlurryVision", "BlurryVision")]
    public async Task ShorterRefreshRestoresComponent(string effect, string component)
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, effect);
            _status.TryUpdateStatusEffectDuration(mob, Id(effect), Second);
            SEntMan.RemoveComponent(mob, SEntMan.ComponentFactory.GetRegistration(component).Type);
            Assert.That(_status.TryUpdateStatusEffectDuration(mob, Id(effect), Second / 4), Is.True);
            Assert.That(Has(mob, component), Is.True);
            Assert.That(TimeLeft(mob, effect), Is.EqualTo(Second));
        });

        await RunTicksSync(20);
        await Server.WaitAssertion(() => Assert.That(Has(mob, component), Is.True, "The effect ended too early."));

        await RunTicksSync(15);
        await Server.WaitAssertion(() => Assert.That(Has(mob, component), Is.False));
    }

    [Test]
    [Description("A target that became immune while it had an effect does not get more of it.")]
    public async Task ImmuneTargetIsNotRefreshed()
    {
        var map = await MakeMap();

        await Server.WaitAssertion(() =>
        {
            var mob = SpawnTarget(map, "Pacified");
            var id = TimedStatusEffects.Pacified;
            _status.TryUpdateStatusEffectDuration(mob, id, Second * 5);
            SEntMan.GetComponent<StatusEffectReceiverComponent>(mob).Allowed.Clear();

            Assert.That(_status.TryUpdateStatusEffectDuration(mob, id, Second * 10), Is.False);
            Assert.That(_status.TryAddStatusEffectDuration(mob, id, Second * 10), Is.False);
            Assert.That(TimeLeft(mob, "Pacified"), Is.EqualTo(Second * 5));
        });
    }

    [Test]
    [Description("An effect that is applied again in the tick in which it ended starts anew instead of being lost.")]
    public async Task ReapplyingInTheTickItEnded([Values] bool add)
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, "Pacified");
            var id = TimedStatusEffects.Pacified;
            _status.TryUpdateStatusEffectDuration(mob, id, Second * 10);
            _status.TryRemoveStatusEffect(mob, id);

            Assert.That(add
                ? _status.TryAddStatusEffectDuration(mob, id, Second)
                : _status.TryUpdateStatusEffectDuration(mob, id, Second), Is.True);
            Assert.That(TimeLeft(mob, "Pacified"), Is.EqualTo(Second));
        });

        await RunTicksSync(15);
        await Server.WaitAssertion(() => Assert.That(Has(mob, "Pacified"), Is.True, "The new effect was lost."));

        await RunTicksSync(20);
        await Server.WaitAssertion(() => Assert.That(Has(mob, "Pacified"), Is.False));
    }

    [Test]
    [Description("The void conduit pulses as often as its pressure immunity lasts, so the immunity has no gaps.")]
    public async Task VoidConduitImmunityHasNoGaps()
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitPost(() =>
        {
            mob = SSpawnAtPosition(Human, map.Coordinates);
            SEntMan.EnsureComponent<GhoulComponent>(mob);
            SSpawnAtPosition("VoidConduit", map.Coordinates);
        });

        await AssertStaysOn(mob, "PressureImmunity", 200);
    }

    [Test]
    [Description("A slime that is about to split shakes without pauses.")]
    public async Task SplittingSlimeJittersWithoutGaps()
    {
        var map = await MakeMap();
        EntityUid slime = default;

        await Server.WaitPost(() =>
        {
            slime = SSpawnAtPosition("MobSlimeXenobioAdult", map.Coordinates);
            // Always hungry enough to shake, never enough to split.
            var comp = SEntMan.EnsureComponent<SlimeComponent>(slime);
            comp.MitosisHunger = 100000f;
            comp.JitterDifference = 200000f;
        });

        await AssertStaysOn(slime, "Jittering", 100);
    }

    /// <summary>Waits until the component appears, then checks it after every tick.</summary>
    private async Task AssertStaysOn(EntityUid uid, string component, int ticks)
    {
        var started = false;
        for (var i = 0; i < 200 && !started; i++)
        {
            await RunTicksSync(1);
            await Server.WaitPost(() => started = Has(uid, component));
        }

        Assert.That(started, Is.True, $"{component} never appeared.");

        for (var i = 0; i < ticks; i++)
        {
            await RunTicksSync(1);
            await Server.WaitAssertion(() => Assert.That(Has(uid, component), Is.True, $"{component} was gone after {i + 1} ticks."));
        }
    }

    [Test]
    [Description("Haunt flashes everyone nearby who can be flashed, whatever effects they had before, and nobody else.")]
    public async Task HauntFlashesEveryoneNearby()
    {
        var map = await MakeMap();
        EntityUid none = default;
        EntityUid timed = default;
        EntityUid other = default;
        EntityUid far = default;
        EntityUid wraith = default;

        await Server.WaitAssertion(() =>
        {
            none = SpawnTarget(map);
            timed = SpawnTarget(map);
            other = SpawnTarget(map);
            far = SSpawnAtPosition(Human, map.Coordinates.Offset(new System.Numerics.Vector2(10f, 0f)));
            wraith = SSpawnAtPosition("MobWraith", map.Coordinates);

            Assert.That(_status.TryUpdateStatusEffectDuration(timed, TimedStatusEffects.Jitter, Second * 10), Is.True);
            Assert.That(_status.TryUpdateStatusEffectDuration(other, "StatusEffectMuted", Second / 4), Is.True);
        });

        // The other effect has ended by then, which does not matter.
        await RunTicksSync(15);

        await Server.WaitAssertion(() =>
        {
            SEntMan.EventBus.RaiseLocalEvent(wraith, new HauntEvent());

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Has(wraith, "Corporeal"), Is.True, "Haunt did not run.");
                Assert.That(_status.HasStatusEffect(none, "StatusEffectFlashed"), Is.True, "Never had an effect.");
                Assert.That(_status.HasStatusEffect(timed, "StatusEffectFlashed"), Is.True, "Had a timed effect.");
                Assert.That(_status.HasStatusEffect(other, "StatusEffectFlashed"), Is.True, "Had another effect.");
                Assert.That(_status.HasStatusEffect(far, "StatusEffectFlashed"), Is.False, "Too far away.");
                Assert.That(_status.HasStatusEffect(wraith, "StatusEffectFlashed"), Is.False, "The wraith flashed itself.");
            }
        });
    }

    [Test]
    [Description("Added time keeps the start of the alert's cooldown, a longer refresh starts it anew.")]
    public async Task AlertCooldownStart()
    {
        var map = await MakeMap();
        EntityUid mob = default;
        TimeSpan start = default;

        await Server.WaitPost(() =>
        {
            mob = SpawnTarget(map, "Corporeal");
            start = SGameTiming.CurTime;
            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.Corporeal, Second * 8);
        });

        await RunTicksSync(15);

        await Server.WaitAssertion(() =>
        {
            _status.TryAddStatusEffectDuration(mob, TimedStatusEffects.Corporeal, Second * 4);
            Assert.That(Cooldown(), Is.EqualTo((start, start + Second * 12)));

            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.Corporeal, Second);
            Assert.That(Cooldown(), Is.EqualTo((start, start + Second * 12)));

            var now = SGameTiming.CurTime;
            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.Corporeal, Second * 20);
            Assert.That(Cooldown(), Is.EqualTo((now, now + Second * 20)));
        });

        (TimeSpan, TimeSpan)? Cooldown()
        {
            var key = SProtoMan.Index(CorporealAlert).AlertKey;
            Assert.That(_alerts.TryGetAlertState(mob, key, out var state), Is.True);
            return state.Cooldown;
        }
    }

    [Test]
    [Description("Without a receiver nothing gets these effects; with one, listed effects need their name in the list.")]
    public async Task ImmunityFollowsTheReceiver()
    {
        var map = await MakeMap();

        await Server.WaitAssertion(() =>
        {
            var none = SSpawnAtPosition(Human, map.Coordinates);
            SEntMan.RemoveComponent<StatusEffectReceiverComponent>(none);
            var empty = SpawnTarget(map);
            var full = SpawnTarget(map, AllowListEffects.Select(e => e.Effect).ToArray());

            using (Assert.EnterMultipleScope())
            {
                foreach (var (effect, _) in AllEffects)
                {
                    Assert.That(_status.CanAddStatusEffect(none, Id(effect)), Is.False, $"{effect} without a receiver");
                    Assert.That(_status.TryUpdateStatusEffectDuration(none, Id(effect), Second), Is.False, $"{effect} without a receiver");
                }

                foreach (var (effect, _) in OpenEffects)
                {
                    Assert.That(_status.CanAddStatusEffect(empty, Id(effect)), Is.True, $"{effect} with an empty list");
                }

                foreach (var (effect, _) in AllowListEffects)
                {
                    Assert.That(_status.CanAddStatusEffect(empty, Id(effect)), Is.False, $"{effect} with an empty list");
                    Assert.That(_status.CanAddStatusEffect(full, Id(effect)), Is.True, $"{effect} when listed");
                }

                foreach (var effect in InertEffects)
                {
                    Assert.That(_status.CanAddStatusEffect(full, Id(effect)), Is.False, $"{effect} never worked");
                }
            }
        });
    }

    [Test]
    [Description("The allowed lists of real mobs are the ones they had in the old system.")]
    [TestCase("MobHuman", "Electrocution,Pacified,Vulgarity,Dementia")]
    [TestCase("MobGondola", "Electrocution,Stutter,Pacified")]
    [TestCase("MobRevenant", "Corporeal")]
    [TestCase("MobWraith", "Corporeal")]
    [TestCase("MobLuminousPerson", "Corporeal,Electrocution")]
    [TestCase("MobStickman", "Stutter")]
    [TestCase("MobHastur", "Electrocution")]
    [TestCase("MobHereticFleshAscend", "")]
    [TestCase("MobDragon", "Electrocution,Pacified")]
    [RunOnSide(Side.Server)]
    public void MobsKeepTheirAllowedEffects(string mob, string expected)
    {
        Assert.That(SProtoMan.Index(mob).TryComp<StatusEffectReceiverComponent>(out var receiver, SEntMan.ComponentFactory), Is.True,
            $"{mob} has no receiver.");

        var names = AllowListEffects.Select(e => e.Effect).Where(e => receiver!.Allowed.Contains(Id(e)));
        Assert.That(names, Is.EquivalentTo(expected.Split(',', StringSplitOptions.RemoveEmptyEntries)));
    }

    [Test]
    [Description("No entity lists an effect that never worked: that would be a balance change.")]
    [RunOnSide(Side.Server)]
    public void NothingAllowsInertEffects()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!prototype.TryComp<StatusEffectReceiverComponent>(out var receiver, SEntMan.ComponentFactory))
                    continue;

                Assert.That(receiver.Allowed.Intersect(InertEffects.Select(Id)), Is.Empty, prototype.ID);
            }
        }
    }

    [Test]
    [Description("Rejuvenation ends every effect, and godmode keeps new ones off.")]
    public async Task RejuvenateRemovesAndGodmodeBlocks()
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, "Pacified");
            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.Pacified, Second * 60);
            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.BlurryVision, Second * 60);
            SEntMan.EventBus.RaiseLocalEvent(mob, new RejuvenateEvent());
        });

        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Has(mob, "Pacified"), Is.False);
            Assert.That(Has(mob, "BlurryVision"), Is.False);

            _godmode.EnableGodmode(mob);

            using (Assert.EnterMultipleScope())
            {
                foreach (var (effect, _) in AllEffects)
                {
                    Assert.That(_status.CanAddStatusEffect(mob, Id(effect)), Is.False, effect);
                }
            }
        });
    }

    [Test]
    [Description("The time runs on while the target is paused, for example during a polymorph.")]
    public async Task PausedTargetDoesNotSaveTimeUp()
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, "Pacified");
            _status.TryUpdateStatusEffectDuration(mob, TimedStatusEffects.Pacified, Second);
            Pause(mob, true);
        });

        await RunTicksSync(45);
        await Server.WaitPost(() => Pause(mob, false));
        await RunTicksSync(3);
        await Server.WaitAssertion(() => Assert.That(Has(mob, "Pacified"), Is.False));

        void Pause(EntityUid uid, bool paused)
        {
            _meta.SetEntityPaused(uid, paused);
            foreach (var effect in SEntMan.GetComponent<StatusEffectContainerComponent>(uid).ActiveStatusEffects!.ContainedEntities)
            {
                _meta.SetEntityPaused(effect, paused);
            }
        }
    }

    [Test]
    [Description("The client gets the component too, also when it is not networked itself, and loses it at the end.")]
    [TestCase("Corporeal", "Corporeal")]
    [TestCase("BlurryVision", "BlurryVision")]
    public async Task ClientFollowsTheServer(string effect, string component)
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, effect);
            _status.TryUpdateStatusEffectDuration(mob, Id(effect), Second * 2);
        });

        await RunTicksSync(20);
        await Client.WaitAssertion(() => Assert.That(ClientHas(), Is.True, "The client did not get the component."));

        await RunTicksSync(70);
        await Client.WaitAssertion(() => Assert.That(ClientHas(), Is.False, "The client kept the component."));

        bool ClientHas()
        {
            return CEntMan.HasComponent(ToClientUid(mob), CEntMan.ComponentFactory.GetRegistration(component).Type);
        }
    }

    [Test]
    [Description("Effects that had an alert still show it, with the time on it, and clear it when they end.")]
    [TestCase("Stasis", "Stasis")]
    [TestCase("Centered", "Centered")]
    [TestCase("DragonPower", "DragonPower")]
    [TestCase("LossOfSurprise", "LossOfSurprise")]
    [TestCase("Corporeal", "Corporeal")]
    public async Task ShowsItsAlert(string effect, string alert)
    {
        var map = await MakeMap();
        EntityUid mob = default;

        await Server.WaitAssertion(() =>
        {
            mob = SpawnTarget(map, effect);
            _status.TryUpdateStatusEffectDuration(mob, Id(effect), Second);

            var key = SProtoMan.Index<AlertPrototype>(alert).AlertKey;
            Assert.That(_alerts.TryGetAlertState(mob, key, out var state), Is.True);
            Assert.That(state.Type.Id, Is.EqualTo(alert));
            Assert.That(state.Cooldown, Is.EqualTo((SGameTiming.CurTime, SGameTiming.CurTime + Second)));
        });

        await RunTicksSync(35);
        await Server.WaitAssertion(() => Assert.That(_alerts.IsShowingAlert(mob, alert), Is.False));
    }
}
