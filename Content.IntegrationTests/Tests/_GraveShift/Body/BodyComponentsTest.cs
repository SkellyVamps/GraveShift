// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Body.Components;
using Content.Shared.Body;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Robust.Shared.Console;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Everything with a body also has what Goob's limbs and wounds need to know about it.
/// </summary>
[TestOf(typeof(SurgicalBodyComponent))]
public sealed class BodyComponentsTest : GameTest
{
    private static readonly EntProtoId Human = "MobHuman";

    [SidedDependency(Side.Server)] private readonly SharedBodySystem _bodies = default!;
    [SidedDependency(Side.Server)] private readonly IConsoleHost _console = default!;

    public override PoolSettings PoolSettings => new() { Connected = true };

    [Test]
    [Description("If this fails, add '- type: SurgicalBody' next to '- type: Body', or take it away.")]
    public async Task EveryPrototypeNamesBoth()
    {
        await Server.WaitAssertion(() =>
        {
            var prototypes = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(prototype => !Pair.IsTestPrototype(prototype))
                .ToList();
            var bodies = prototypes.Where(prototype => prototype.HasComp<BodyComponent>(SEntMan.ComponentFactory)).Select(prototype => prototype.ID);
            var surgical = prototypes.Where(prototype => prototype.HasComp<SurgicalBodyComponent>(SEntMan.ComponentFactory)).Select(prototype => prototype.ID).ToList();
            Assert.That(surgical, Is.Not.Empty);
            Assert.That(surgical, Is.EquivalentTo(bodies));
        });
    }

    [Test]
    [Description("A body given to something in the game, for example by an admin, brings the other component along and takes it away again.")]
    public async Task BodiesMadeInTheGameHaveBoth()
    {
        var map = await Pair.CreateTestMap();
        EntityUid entity = default;
        await Server.WaitAssertion(() =>
        {
            entity = SEntMan.SpawnAtPosition(null, map.GridCoords);
            SEntMan.AddComponent<BodyComponent>(entity);
            Assert.That(SEntMan.HasComponent<SurgicalBodyComponent>(entity), Is.True);
        });
        await AssertOnClient(entity, true);

        await Server.WaitAssertion(() =>
        {
            SEntMan.RemoveComponent<BodyComponent>(entity);
            Assert.That(SEntMan.HasComponent<SurgicalBodyComponent>(entity), Is.False);
        });
        await AssertOnClient(entity, false);

        await Client.WaitAssertion(() =>
        {
            var own = CEntMan.Spawn(null, MapCoordinates.Nullspace);
            CEntMan.AddComponent<BodyComponent>(own);
            Assert.That(CEntMan.HasComponent<SurgicalBodyComponent>(own), Is.True);
            CEntMan.RemoveComponent<BodyComponent>(own);
            Assert.That(CEntMan.HasComponent<SurgicalBodyComponent>(own), Is.False);
            CEntMan.DeleteEntity(own);
        });
    }

    [Test]
    [Description("When the client guesses wrongly that a body is gone, both components come back with their values.")]
    public async Task WrongGuessOfTheClientIsUndone()
    {
        var map = await Pair.CreateTestMap();
        var human = await SpawnAtPosition(Human, map.GridCoords);
        await RunUntilSynced();
        await RunTicksSync(5);

        await Client.WaitAssertion(() =>
        {
            var client = ToClientUid(human);
            Assert.That(CGameTiming.InPrediction, Is.True, "The client does not guess here, so this checks nothing.");
            Assert.That(CComp<SurgicalBodyComponent>(client).LegEntities, Has.Count.EqualTo(2));
            CEntMan.RemoveComponent<BodyComponent>(client);
            Assert.That(CEntMan.HasComponent<SurgicalBodyComponent>(client), Is.False);
        });
        await RunTicksSync(5);
        await AssertOnClient(human, true);

        await Client.WaitAssertion(() =>
        {
            var surgical = CComp<SurgicalBodyComponent>(ToClientUid(human));
            Assert.That(surgical.RequiredLegs, Is.EqualTo(2));
            Assert.That(surgical.LegEntities, Has.Count.EqualTo(2));
        });
    }

    [Test]
    [Description("The admin command still knows an organ by the name it had before its component was renamed.")]
    public async Task DestroyMechanismStillKnowsOrgans()
    {
        var map = await Pair.CreateTestMap();
        EntityUid human = default;
        var before = 0;
        await Server.WaitAssertion(() =>
        {
            human = SSpawnAtPosition(Human, map.GridCoords);
            Server.PlayerMan.SetAttachedEntity(ServerSession!, human, true);
            before = _bodies.GetBodyOrgans(human).Count();
            _console.ExecuteCommand(ServerSession, "destroymechanism organ");
        });
        await RunTicksSync(2);
        await Server.WaitAssertion(() =>
        {
            Assert.That(before, Is.GreaterThan(1));
            Assert.That(_bodies.GetBodyOrgans(human).Count(), Is.EqualTo(before - 1));
            Server.PlayerMan.SetAttachedEntity(ServerSession!, null, true);
        });
    }

    private async Task AssertOnClient(EntityUid entity, bool expected)
    {
        await RunUntilSynced();
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var client = ToClientUid(entity);
            Assert.That(CEntMan.EntityExists(client), Is.True);
            Assert.That(CEntMan.HasComponent<BodyComponent>(client), Is.EqualTo(expected));
            Assert.That(CEntMan.HasComponent<SurgicalBodyComponent>(client), Is.EqualTo(expected));
        });
    }
}
