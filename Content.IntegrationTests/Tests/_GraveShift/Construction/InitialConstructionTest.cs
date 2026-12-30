// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using Content.Goobstation.Common.DoAfter;
using Content.Goobstation.Shared.Factory;
using Content.IntegrationTests.Tests.Helpers;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server._GraveShift.Construction;
using Content.Server.Construction;
using Content.Shared.Construction.Prototypes;
using Content.Shared.Storage.EntitySystems;
using Content.Shared.Tag;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Construction;

/// <summary>
/// The first step of crafting and building: taking the materials, the wait, and what comes after it.
/// </summary>
[TestOf(typeof(ConstructionSystem))]
public sealed class InitialConstructionTest : InteractionTest
{
    private const string Grenade = "ModularGrenadeRecipe";
    private const string GrenadeItem = "ModularGrenade";
    private const string Builder = "GraveShiftTestConstructor";
    private static readonly ProtoId<TagPrototype> InstantDoAfters = "InstantDoAfters";

    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  parent: Constructor
  id: {Builder}
  components:
  - type: Constructor
    construction: Girder
";

    private InitialConstructionListenerSystem Ended => SEntMan.System<InitialConstructionListenerSystem>();

    private NetCoordinates OtherCoords => new(TargetCoords.NetEntity, TargetCoords.Position + new Vector2(-1f, 1f));

    private async Task Listen(EntityUid uid)
    {
        await Server.WaitPost(() =>
        {
            SEntMan.EnsureComponent<TestListenerComponent>(uid);
            Ended.Clear(uid);
        });
    }

    private async Task<bool> StartItem(string recipe = Grenade)
    {
        var started = false;
        await Server.WaitPost(() => started = SConstruction.TryStartItemConstruction(recipe, SPlayer));
        return started;
    }

    /// <summary>
    /// Asks for a girder like the client does for a construction ghost.
    /// </summary>
    private async Task<bool> StartGirder(int ack, NetCoordinates coords, EntityUid? user = null)
    {
        var started = false;
        await Server.WaitPost(() => started = SConstruction.TryStartStructureConstruction(user ?? SPlayer,
            Girder,
            SEntMan.GetCoordinates(coords),
            Angle.Zero,
            ack,
            ServerSession));
        return started;
    }

    [Test]
    public async Task InterruptedCraftingReturnsMaterials()
    {
        await PlaceInHands(Steel, 5);
        await Listen(SPlayer);

        Assert.That(await StartItem(), Is.True);
        await RunTicks(1);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        Assert.That(Ended.Count(SPlayer), Is.Zero, "The end was announced before the work was over.");
        Assert.That(SComp<InitialConstructionComponent>(SPlayer).Builds, Has.Count.EqualTo(1));

        await CancelDoAfters();
        await RunTicks(5);

        Assert.That(Ended.GetEvents(SPlayer).Select(e => e.Built), Is.EqualTo(new EntityUid?[] { null }));
        Assert.That(SComp<InitialConstructionComponent>(SPlayer).Builds, Is.Empty);
        Assert.That(await FindEntity(GrenadeItem, shouldSucceed: false), Is.EqualTo(default(EntityUid)));

        // All of the steel is there again and nothing keeps the player from another try.
        await CraftItem(Grenade);
        await FindEntity(GrenadeItem);
    }

    [Test]
    public async Task OnlyOneItemAtATime()
    {
        await PlaceInHands(Steel, 10);
        await Listen(SPlayer);

        Assert.That(await StartItem(), Is.True);
        Assert.That(await StartItem(), Is.False);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));

        await AwaitDoAfters();

        Assert.That(Ended.Count(SPlayer), Is.EqualTo(1));
        Assert.That(Ended.GetEvents(SPlayer).Single().Built, Is.Not.Null);
    }

    [Test]
    public async Task SeveralStructuresAtATime()
    {
        const int first = 920001;
        const int second = 920002;

        await SetTile(Plating, OtherCoords, MapData.Grid);
        await PlaceInHands(Steel, 10);
        await Listen(SPlayer);

        Assert.That(await StartGirder(first, TargetCoords), Is.True);
        Assert.That(await StartGirder(first, TargetCoords), Is.False, "One construction ghost was built twice.");
        Assert.That(await StartGirder(second, OtherCoords), Is.True);
        Assert.That(ActiveDoAfters.Count(), Is.EqualTo(2));
        Assert.That(CTestSystem.Ghosts.ContainsKey(first), Is.False);

        await AwaitDoAfters(maxExpected: 2);

        var built = Ended.GetEvents(SPlayer).Select(e => e.Built).ToList();
        Assert.That(built, Has.Count.EqualTo(2));
        Assert.That(built, Has.None.Null);

        // The client is told which ghost became what.
        using (Assert.EnterMultipleScope())
        {
            Assert.That(CTestSystem.Ghosts.GetValueOrDefault(first), Is.EqualTo(SEntMan.GetNetEntity(built[0]!.Value)));
            Assert.That(CTestSystem.Ghosts.GetValueOrDefault(second), Is.EqualTo(SEntMan.GetNetEntity(built[1]!.Value)));

            foreach (var girder in built)
            {
                Assert.That(Meta(girder!.Value).EntityPrototype?.ID, Is.EqualTo(Girder.Id));
            }
        }
    }

    [Test]
    public async Task InterruptedGhostCanBeBuiltAgain()
    {
        const int ghost = 920003;

        await PlaceInHands(Steel, 10);
        Assert.That(await StartGirder(ghost, TargetCoords), Is.True);
        await CancelDoAfters();
        await RunTicks(5);
        Assert.That(CTestSystem.Ghosts.ContainsKey(ghost), Is.False, "An interrupted build was reported as built.");

        // The steel that was taken is on the floor, what is left of the stack is still held.
        Assert.That(await StartGirder(ghost, TargetCoords), Is.True);
        await AwaitDoAfters();
        Assert.That(CTestSystem.Ghosts.ContainsKey(ghost), Is.True);
    }

    [Test]
    public async Task DeletedBuilderReleasesGhost()
    {
        const int ghost = 920004;

        await PlaceInHands(Steel, 2);
        var other = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var coords = SEntMan.GetCoordinates(PlayerCoords);
            other = SEntMan.SpawnAtPosition(PlayerPrototype, coords);
            var steel = SEntMan.SpawnAtPosition("SheetSteel10", coords);
            Assert.That(HandSys.TryPickupAnyHand(other, steel, checkActionBlocker: false), Is.True);
        });

        Assert.That(await StartGirder(ghost, TargetCoords, other), Is.True);
        Assert.That(await StartGirder(ghost, TargetCoords), Is.False);

        await Server.WaitPost(() => SEntMan.DeleteEntity(other));
        await RunTicks(5);

        Assert.That(await StartGirder(ghost, TargetCoords), Is.True);
        await AwaitDoAfters();
    }

    [Test]
    public async Task LengthIsMultiplied()
    {
        await PlaceInHands(Steel, 5);
        Assert.That(await StartItem(), Is.True);
        var normal = ActiveDoAfters.Single().Args.Delay;
        await CancelDoAfters();
        await RunTicks(5);

        await Server.WaitPost(() => SEntMan.EnsureComponent<DoAfterDelayMultiplierComponent>(SPlayer).Multiplier = 3f);
        Assert.That(await StartItem(), Is.True);
        Assert.That(ActiveDoAfters.Single().Args.Delay.TotalSeconds, Is.EqualTo(normal.TotalSeconds * 3).Within(0.01));
        await CancelDoAfters();
    }

    /// <summary>
    /// For someone whose actions take no time the end comes before the start returns.
    /// </summary>
    [Test]
    public async Task InstantCrafting()
    {
        await Server.WaitPost(() => SEntMan.System<TagSystem>().AddTag(SPlayer, InstantDoAfters));
        await PlaceInHands(Steel, 5);
        await Listen(SPlayer);

        Assert.That(await StartItem(), Is.True);
        Assert.That(Ended.Count(SPlayer), Is.EqualTo(1));
        Assert.That(Ended.GetEvents(SPlayer).Single().Built, Is.Not.Null);
        Assert.That(SComp<InitialConstructionComponent>(SPlayer).Builds, Is.Empty);
    }

    [Test]
    public async Task ConstructorMachine()
    {
        var machine = SEntMan.GetEntity(await Spawn(Builder, PlayerCoords));
        await Listen(machine);

        // Nothing to build with.
        await StartMachine(machine);
        Assert.That(SEntMan.HasComponent<InitialConstructionComponent>(machine), Is.False);
        await RunTicks(5); // The container for the materials is closed a moment later.

        var steel = await SpawnEntity((Steel, 2), SEntMan.GetCoordinates(PlayerCoords));
        await Server.WaitPost(() =>
            Assert.That(SEntMan.System<SharedStorageSystem>().Insert(machine, steel, out _, playSound: false), Is.True));
        await StartMachine(machine);
        Assert.That(SComp<InitialConstructionComponent>(machine).Builds, Has.Count.EqualTo(1));

        await RunTicks(150);
        Assert.That(Ended.Count(machine), Is.EqualTo(1));
        var built = Ended.GetEvents(machine).Single().Built;
        Assert.That(built, Is.Not.Null);
        Assert.That(Meta(built!.Value).EntityPrototype?.ID, Is.EqualTo(Girder.Id));
    }

    private async Task StartMachine(EntityUid machine)
    {
        await Server.WaitPost(() =>
        {
            var ev = new MachineStartedEvent();
            SEntMan.EventBus.RaiseLocalEvent(machine, ref ev);
        });
    }
}
