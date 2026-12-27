// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Species.Systems;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Mind;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// A Diona who loses their brain goes on as the nymph it turns into.
/// </summary>
[TestOf(typeof(NymphSystem))]
public sealed class DionaNymphTest : GameTest
{
    [SidedDependency(Side.Server)] private readonly SharedBodySystem _body = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = default!;

    [Test]
    public async Task PlayerBecomesTheBrainNymph([Values] bool gibbed)
    {
        var map = await Pair.CreateTestMap();
        var player = ServerSession!;
        EntityUid mind = default;
        await Server.WaitAssertion(() =>
        {
            var diona = SEntMan.SpawnAtPosition("MobDiona", map.GridCoords);
            _minds.WipeMind(player);
            mind = _minds.CreateMind(player.UserId);
            _minds.TransferTo(mind, diona);
            Assert.That(player.AttachedEntity, Is.EqualTo(diona));

            if (gibbed)
                _body.GibBody(diona, true);
            else
                Assert.That(_body.RemoveOrgan(_body.GetBodyOrganEntityComps<BrainComponent>(diona).Single().Owner));
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(player.AttachedEntity, Is.Not.Null);
            Assert.That(SEntMan.GetComponent<MetaDataComponent>(player.AttachedEntity!.Value).EntityPrototype?.ID,
                Is.EqualTo("OrganDionaNymphBrain"));
            Assert.That(SEntMan.GetComponent<MindComponent>(mind).OwnedEntity, Is.EqualTo(player.AttachedEntity));
        });
    }
}
