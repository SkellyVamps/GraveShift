// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.Goobstation.Client.News;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.Dataset;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Prototypes;
using Content.Shared.Mind;
using Content.Shared.Mobs;
using Content.Shared.Mobs.Systems;
using Content.Shared.Roles;
using Robust.Shared.ContentPack;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Branding;

/// <summary>
/// The Grave Yard Shift's own texts: how the shift went at the end of a round, the daily messages and the lobby.
/// </summary>
[TestFixture]
public sealed class BrandingTest : GameTest
{
    private static readonly ProtoId<LocalizedDatasetPrototype> Messages = "MessageOfTheDay";

    [SidedDependency(Side.Server)] private readonly ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoleSystem _roles = default!;
    [SidedDependency(Side.Server)] private readonly MobStateSystem _mobs = default!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task SummarySaysWhetherTheLightHeld()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = AddCrew("MobHuman", "Passenger", map.GridCoords);

            var loc = Server.ResolveDependency<ILocalizationManager>();
            Assert.That(Summary(), Does.StartWith(loc.GetString("graveshift-round-end-held", ("alive", 1), ("total", 1))));

            // A response team isn't crew, and a cyborg that still works made it through the shift.
            AddCrew("MobHuman", "ERTLeader", map.GridCoords);
            var borg = AddCrew("PlayerBorgBattery", "Borg", map.GridCoords);
            Assert.That(Summary(), Does.StartWith(loc.GetString("graveshift-round-end-held", ("alive", 2), ("total", 2))));

            // Whoever sleeps in cryostorage left safely.
            var sleeper = AddCrew("MobHuman", "Passenger", map.GridCoords);
            SEntMan.EnsureComponent<CryostorageContainedComponent>(sleeper);
            Assert.That(Summary(), Does.StartWith(loc.GetString("graveshift-round-end-held", ("alive", 2), ("total", 2))));

            _mobs.ChangeMobState(borg, MobState.Dead);
            _mobs.ChangeMobState(human, MobState.Dead);
            Assert.That(Summary(), Does.StartWith(loc.GetString("graveshift-round-end-out", ("alive", 0), ("total", 2))));
        });
    }

    [Test]
    public async Task DailyMessagesAllHaveText()
    {
        await Server.WaitAssertion(() =>
        {
            var loc = Server.ResolveDependency<ILocalizationManager>();
            var missing = SProtoMan.Index(Messages).Values.Where(id => !loc.HasString(id)).ToList();
            Assert.That(missing, Is.Empty);
        });
    }

    [Test]
    public async Task LobbyPicturesExistAndPatreonNewsNeedsALink()
    {
        await Client.WaitAssertion(() =>
        {
            var res = Client.ResolveDependency<IResourceManager>();
            var news = Client.ResolveDependency<NewsManager>();
            // Looked up by hand: only the client knows this kind of prototype, so the linter cannot check a ProtoId of it.
            var entries = CProtoMan.EnumeratePrototypes<NewsEntryPrototype>().ToDictionary(entry => entry.ID);
            using (Assert.EnterMultipleScope())
            {
                foreach (var picture in CProtoMan.EnumeratePrototypes<LobbyBackgroundPrototype>())
                    Assert.That(res.ContentFileExists(picture.Background), Is.True, picture.ID);

                Assert.That(news.IsVisible(entries["PatreonSupport"]), Is.False);
                Assert.That(news.IsVisible(entries["GraveShiftWelcome"]), Is.True);
            }
        });
    }

    private EntityUid AddCrew(string body, string job, EntityCoordinates coords)
    {
        var uid = SSpawnAtPosition(body, coords);
        var mind = _minds.CreateMind(null);
        _minds.TransferTo(mind, uid);
        _roles.MindAddJobRole(mind, silent: true, jobPrototype: job);
        return uid;
    }

    private string Summary()
    {
        var ev = new RoundEndTextAppendEvent();
        _ticker.AddShiftResult(ref ev);
        return ev.Text;
    }
}
