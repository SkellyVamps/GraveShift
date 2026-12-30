// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Polymorph.Systems;
using Content.Server.Store.Systems;
using Content.Shared._Goobstation.Wizard.TimeStop;
using Content.Shared.ActionBlocker;
using Content.Shared.Actions;
using Content.Shared.Actions.Components;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.Guardian;
using Content.Shared.Guardian.Components;
using Content.Shared.Inventory;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Store.Components;
using Robust.Shared.Audio.Components;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Guardian;

/// <summary>
/// The player hosts a guardian. What the client shows has to match the server at every step.
/// </summary>
[TestOf(typeof(GuardianSystem))]
public sealed class GuardianTest : InteractionTest
{
    private const string Human = "MobHuman";
    private const string Injector = "HoloparasiteInjector";

    private static readonly EntProtoId StopTime = "ActionStopTime";

    protected override string PlayerPrototype => Human;

    private SharedActionsSystem Actions => SEntMan.System<SharedActionsSystem>();
    private DamageableSystem Damage => SEntMan.System<DamageableSystem>();
    private GuardianHostComponent Host => SComp<GuardianHostComponent>(SPlayer);

    [Test]
    [Description("Each item gives one guardian to one host, and says so when it is used up.")]
    public async Task Activators(
        [Values(Injector, "HoloClownInjector", "MagicalLamp", "GuardianDeck")] string item)
    {
        await PlaceInHands(item);
        await UseInHand();
        await RunTicks(2);
        await AwaitDoAfters();

        var used = HandSys.GetActiveItem((SPlayer, Hands))!.Value;
        var guardian = await AssertLinked(loose: false);
        Assert.That(SComp<GuardianCreatorComponent>(used).Used, Is.True);
        Assert.That(CComp<GuardianCreatorComponent>(ToClientUid(used)).Used, Is.True);
        await Server.WaitAssertion(() => Assert.That(Actions.GetActions(SPlayer).Any(a => a.Owner == Host.ActionEntity), Is.True));

        // Used up.
        var other = ToServer(await SpawnTarget(Human));
        await Interact(awaitDoAfters: false);
        await RunTicks(2);
        Assert.That(ActiveDoAfters, Is.Empty, "Used twice.");
        Assert.That(SEntMan.HasComponent<GuardianHostComponent>(other), Is.False);

        // Already a host.
        await PlaceInHands(item);
        await UseInHand();
        await RunTicks(2);
        Assert.That(ActiveDoAfters, Is.Empty, "A second guardian for one host.");
        Assert.That(Host.HostedGuardian, Is.EqualTo(guardian));
    }

    [Test]
    [Description("A guardian can also be given to somebody else.")]
    public async Task InjectSomebodyElse()
    {
        var other = ToServer(await SpawnTarget(Human));
        await InteractUsing(Injector);

        Assert.That(SEntMan.HasComponent<GuardianHostComponent>(SPlayer), Is.False);
        var guardian = SComp<GuardianHostComponent>(other).HostedGuardian;
        Assert.That(guardian, Is.Not.Null);
        Assert.That(SComp<GuardianComponent>(guardian!.Value).Host, Is.EqualTo(other));
    }

    [Test]
    [Description("The host's button releases and recalls at once, without waiting for the server. The guardian can only recall itself.")]
    public async Task ReleaseAndRecall()
    {
        var guardian = await MakeHost();
        await PressButton(Host.ActionEntity!.Value, guardian, loose: true);

        // The host plays the sound itself, the server sends it to everybody else.
        var sounds = ReleaseSounds();
        Assert.That(sounds, Has.Length.EqualTo(1));
        Assert.That(SComp<AudioComponent>(sounds[0]).ExcludedEntity, Is.EqualTo(SPlayer));

        await RunSeconds(2.5f);
        await PressButton(Host.ActionEntity!.Value, guardian, loose: false);
        Assert.That(ReleaseSounds().Except(sounds), Is.Empty, "Recalling makes the sound too.");
        await RunSeconds(2.5f);
        await PressButton(Host.ActionEntity!.Value, guardian, loose: true);

        await Server.WaitPost(() => Server.PlayerMan.SetAttachedEntity(ServerSession!, guardian));
        await RunTicks(10);
        await AssertLinked(loose: true);

        EntityUid recall = default;
        await Server.WaitPost(() => recall = Actions.GetActions(guardian)
            .Single(a => SComp<MetaDataComponent>(a.Owner).EntityPrototype!.ID == "ActionSelfToggleGuardian"));
        await PressButton(recall, guardian, loose: false);
        await RunSeconds(2.5f);
        await PressButton(recall, guardian, loose: false);
        return;

        EntityUid[] ReleaseSounds()
        {
            return SEntMan.AllEntities<AudioComponent>()
                .Where(a => a.Comp.FileName == "/Audio/Effects/guardian_warn.ogg")
                .Select(a => a.Owner)
                .ToArray();
        }
    }

    [Test]
    [Description("At the end of the leash the guardian is dragged along and stays out, also to another map.")]
    public async Task Leash([Values] bool hostMoves)
    {
        var guardian = await MakeHost();
        await Toggle();

        await Server.WaitPost(() =>
        {
            var (mover, away) = hostMoves ? (SPlayer, 20f) : (guardian, -20f);
            Transform.SetMapCoordinates(mover, MapData.MapCoords.Offset(new Vector2(away, 0f)));
        });
        await RunTicks(5);
        await AssertLinked(loose: true);
        await AssertNear();

        if (!hostMoves)
            return;

        await Server.WaitPost(() =>
        {
            MapSystem.CreateMap(out var other);
            Transform.SetMapCoordinates(SPlayer, new MapCoordinates(Vector2.Zero, other));
        });
        await RunTicks(5);
        await AssertLinked(loose: true);
        await AssertNear();
        return;

        async Task AssertNear()
        {
            await Server.WaitAssertion(() =>
            {
                var host = Transform.GetMapCoordinates(SPlayer);
                Assert.That(Transform.GetMapCoordinates(guardian).InRange(host, 5f), Is.True, "Left behind.");
            });
            await Client.WaitAssertion(() =>
            {
                var transform = CEntMan.System<SharedTransformSystem>();
                var shown = transform.GetMapCoordinates(ToClientUid(guardian));
                Assert.That(shown.InRange(Transform.GetMapCoordinates(guardian), 0.1f), Is.True, "The client shows it elsewhere.");
            });
        }
    }

    [Test]
    [Description("The client of a walking host drags the guardian along by itself, instead of showing it left behind.")]
    public async Task LeashIsPredicted()
    {
        await AddGravity();
        for (var x = -15; x < 0; x++)
        {
            await SetTile(Plating, SEntMan.GetNetCoordinates(MapData.GridCoords.Offset(new Vector2(x, 0f))), MapData.Grid);
        }

        var guardian = await MakeHost();
        await Toggle();
        var clientGuardian = ToClientUid(guardian);
        var transform = CEntMan.System<SharedTransformSystem>();
        var start = Transform.GetWorldPosition(SPlayer).X;
        var guardianStart = Transform.GetWorldPosition(guardian).X;

        await SetMovementKey(DirectionFlag.West, BoundKeyState.Down);
        for (var tick = 0; tick < 75; tick++)
        {
            await RunTicks(1);
            var distance = (transform.GetWorldPosition(CPlayer) - transform.GetWorldPosition(clientGuardian)).Length();
            Assert.That(distance, Is.LessThan(5.01f), $"Left behind in tick {tick}.");
            Assert.That(CComp<GuardianComponent>(clientGuardian).GuardianLoose, Is.True);
        }

        await SetMovementKey(DirectionFlag.West, BoundKeyState.Up);
        await RunTicks(10);

        Assert.That(start - Transform.GetWorldPosition(SPlayer).X, Is.GreaterThan(6f), "The host did not walk past the leash.");
        Assert.That(guardianStart - Transform.GetWorldPosition(guardian).X, Is.GreaterThan(1f), "The guardian was not dragged.");
        Assert.That(transform.GetWorldPosition(clientGuardian).X, Is.EqualTo(Transform.GetWorldPosition(guardian).X).Within(0.1f));
        await AssertLinked(loose: true);
    }

    [Test]
    [Description("The host takes 65% of the damage of its guardian, once.")]
    public async Task SharedDamage()
    {
        await AddAtmosphere(); // or the vacuum hurts the host as well
        var guardian = await MakeHost();
        await Toggle();
        // The vacuum can have hurt the host once before there was air.
        var before = Blunt(SEntMan, SPlayer);
        await Server.WaitPost(() =>
            Damage.TryChangeDamage(guardian, new DamageSpecifier { DamageDict = { ["Blunt"] = 20 } }, ignoreResistances: true));
        await RunTicks(5);

        Assert.That(Blunt(SEntMan, guardian), Is.EqualTo(20f));
        Assert.That(Blunt(SEntMan, SPlayer) - before, Is.EqualTo(13f).Within(0.1f));
        Assert.That(Blunt(CEntMan, CPlayer) - before, Is.EqualTo(13f).Within(0.1f));
        return;

        float Blunt(IEntityManager entMan, EntityUid uid)
        {
            return entMan.System<DamageableSystem>().GetDamage((uid, entMan.GetComponent<DamageableComponent>(uid))).DamageDict.GetValueOrDefault("Blunt").Float();
        }
    }

    [Description("A host whose guardian is deleted keeps neither the link nor the button.")]
    [TestCase(false, false)]
    [TestCase(true, false)]
    [TestCase(true, true)]
    public async Task GuardianDeleted(bool loose, bool played)
    {
        var guardian = await MakeHost();
        var button = Host.ActionEntity;
        if (loose)
            await Toggle();

        if (played)
        {
            await Server.WaitPost(() =>
            {
                var minds = SEntMan.System<SharedMindSystem>();
                minds.TransferTo(minds.CreateMind(ServerSession!.UserId), guardian);
            });
            await RunTicks(5);
            Assert.That(ServerSession!.AttachedEntity, Is.EqualTo(guardian));
            await AssertLinked(loose: true);
        }

        await Server.WaitPost(() =>
        {
            SEntMan.DeleteEntity(guardian);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, SPlayer); // to compare the client below
        });
        await RunTicks(5);

        Assert.That(Host.HostedGuardian, Is.Null);
        Assert.That(Host.ActionEntity, Is.Null);
        Assert.That(SEntMan.EntityExists(button), Is.False);
        Assert.That(CComp<GuardianHostComponent>(CPlayer).HostedGuardian, Is.Null);
        Assert.That(CComp<GuardianHostComponent>(CPlayer).ActionEntity, Is.Null);
    }

    [Test]
    [Description("When the host dies, the guardian goes with it and drops what it carried.")]
    public async Task HostDies()
    {
        var guardian = await MakeHost("HoloClownInjector");
        await Toggle();
        EntityUid held = default, horn = default;
        await Server.WaitAssertion(() =>
        {
            held = SSpawnAtPosition("Crowbar", SComp<TransformComponent>(guardian).Coordinates);
            Assert.That(HandSys.TryPickupAnyHand(guardian, held, checkActionBlocker: false), Is.True);
            Assert.That(SEntMan.System<InventorySystem>().TryGetSlotEntity(guardian, "pocket1", out var worn), Is.True);
            horn = worn!.Value;

            SEntMan.System<MobStateSystem>().ChangeMobState(SPlayer, MobState.Dead);
        });
        await RunTicks(5);

        await Server.WaitAssertion(() =>
        {
            Assert.That(SEntMan.EntityExists(guardian), Is.False);
            Assert.That(SEntMan.HasComponent<GuardianHostComponent>(SPlayer), Is.False);
            foreach (var item in new[] { held, horn })
            {
                Assert.That(SEntMan.EntityExists(item), Is.True, "An item was deleted with the guardian.");
                Assert.That(SEntMan.System<SharedContainerSystem>().IsEntityInContainer(item), Is.False);
            }
        });
        Assert.That(CEntMan.HasComponent<GuardianHostComponent>(CPlayer), Is.False);
    }

    [Test]
    [Description("A host who becomes a monkey and turns back keeps the guardian.")]
    public async Task FollowsNewBody([Values] bool loose)
    {
        var guardian = await MakeHost();
        if (loose)
            await Toggle();

        var human = SPlayer;
        await Server.WaitPost(() => SPlayer = SEntMan.System<PolymorphSystem>().PolymorphEntity(human, "Monkey")!.Value);
        await RunTicks(5);
        CPlayer = ToClientUid(SPlayer);
        Assert.That(await AssertLinked(loose), Is.EqualTo(guardian));
        Assert.That(SComp<GuardianHostComponent>(human).HostedGuardian, Is.Null);
        Assert.That(SComp<TransformComponent>(guardian).MapID, Is.EqualTo(MapId), "Banished with the old body.");

        await Server.WaitPost(() => SEntMan.System<PolymorphSystem>().Revert(SPlayer));
        await RunTicks(5);
        SPlayer = human;
        CPlayer = ToClientUid(SPlayer);
        Assert.That(await AssertLinked(loose), Is.EqualTo(guardian));
        Assert.That(SComp<TransformComponent>(guardian).MapID, Is.EqualTo(MapId));
    }

    [Test]
    [Description("A guardian cannot attack its host, and the time stop of its host does not freeze it.")]
    public async Task SparesHostAndIgnoresHostsTimeStop()
    {
        var guardian = await MakeHost();
        await Toggle();
        var stranger = ToServer(await SpawnTarget(Human));

        await Server.WaitAssertion(() =>
        {
            var blocker = SEntMan.System<ActionBlockerSystem>();
            Assert.That(blocker.CanAttack(guardian, SPlayer), Is.False);
            Assert.That(blocker.CanAttack(guardian, stranger), Is.True);

            Actions.AddAction(SPlayer, StopTime);
            SSpawnAtPosition("Chronofield", SComp<TransformComponent>(SPlayer).Coordinates);
        });
        await RunTicks(10);

        foreach (var (uid, frozen) in new[] { (stranger, true), (SPlayer, false), (guardian, false) })
        {
            Assert.That(SEntMan.HasComponent<FrozenComponent>(uid), Is.EqualTo(frozen), SToPrettyString(uid));
            Assert.That(CEntMan.HasComponent<FrozenComponent>(ToClientUid(uid)), Is.EqualTo(frozen), SToPrettyString(uid));
        }
    }

    [Test]
    [Description("The spellbook sells the magical lamp and the tarot deck for 2 points each, with the same guardian inside.")]
    public async Task Spellbook()
    {
        await Server.WaitAssertion(() =>
        {
            var book = SSpawnAtPosition("WizardsGrimoire", MapData.GridCoords);
            var listings = SEntMan.System<StoreSystem>()
                .GetAvailableListings(SPlayer, book, SComp<StoreComponent>(book))
                .ToDictionary(listing => listing.ID);

            foreach (var id in new[] { "SpellbookMagicalLamp", "SpellbookGuardianDeck" })
            {
                Assert.That(listings, Does.ContainKey(id));
                Assert.That(listings[id].Cost["WizCoin"].Int(), Is.EqualTo(2));
                var product = SSpawnAtPosition(listings[id].ProductEntity, MapData.GridCoords);
                Assert.That(SComp<GuardianCreatorComponent>(product).GuardianProto?.Id, Is.EqualTo("MobIfritGuardian"));
            }
        });
    }

    private async Task<EntityUid> MakeHost(string injector = Injector)
    {
        await Server.WaitPost(() =>
        {
            // Without the five seconds of waiting.
            var item = SSpawnAtPosition(injector, SComp<TransformComponent>(SPlayer).Coordinates);
            SComp<GuardianCreatorComponent>(item).InjectionDelay = 0f;
            HandSys.TryPickup(SPlayer, item, Hands!.ActiveHandId, false, false, false, Hands);
        });
        await RunTicks(5);
        await UseInHand();
        await RunTicks(5);
        await DeleteHeldEntity();
        return await AssertLinked(loose: false);
    }

    private async Task Toggle()
    {
        await Server.WaitPost(() => SEntMan.System<GuardianSystem>().ToggleGuardian((SPlayer, Host)));
        await RunTicks(5);
        await AssertLinked(SComp<GuardianComponent>(Host.HostedGuardian!.Value).GuardianLoose);
    }

    private async Task PressButton(EntityUid action, EntityUid guardian, bool loose)
    {
        await Client.WaitAssertion(() =>
        {
            var uid = ToClientUid(action);
            CEntMan.System<Content.Client.Actions.ActionsSystem>().TriggerAction((uid, CComp<ActionComponent>(uid)));
            Assert.That(CComp<GuardianComponent>(ToClientUid(guardian)).GuardianLoose, Is.EqualTo(loose), "Not predicted.");
        });
        await RunTicks(10);
        await AssertLinked(loose);
    }

    private async Task<EntityUid> AssertLinked(bool loose)
    {
        var guardian = Host.HostedGuardian;
        Assert.That(guardian, Is.Not.Null, "No guardian.");
        await Server.WaitAssertion(() => Check(SEntMan, SPlayer, guardian!.Value));
        await Client.WaitAssertion(() => Check(CEntMan, CPlayer, ToClientUid(guardian!.Value)));
        return guardian!.Value;

        void Check(IEntityManager entMan, EntityUid hostUid, EntityUid guardianUid)
        {
            var host = entMan.GetComponent<GuardianHostComponent>(hostUid);
            var comp = entMan.GetComponent<GuardianComponent>(guardianUid);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(host.HostedGuardian, Is.EqualTo(guardianUid));
                Assert.That(comp.Host, Is.EqualTo(hostUid));
                Assert.That(comp.GuardianLoose, Is.EqualTo(loose));
                Assert.That(host.GuardianContainer.ContainedEntity, Is.EqualTo(loose ? null : (EntityUid?) guardianUid));
            }
        }
    }
}
