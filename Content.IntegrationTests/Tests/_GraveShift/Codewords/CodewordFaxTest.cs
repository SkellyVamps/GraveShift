// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.Codewords;
using Content.Goobstation.Server._GraveShift.Codewords;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking;
using Content.Server.Power.EntitySystems;
using Content.Server.Shuttles.Components;
using Content.Shared.Codewords;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking;
using Content.Shared.Paper;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Codewords;

/// <summary>
/// The fax with the round's traitor codewords: when it comes, and which machine gets it.
/// </summary>
[TestFixture, TestOf(typeof(CodewordFaxSystem))]
public sealed class CodewordFaxTest : GameTest
{
    private const string CentcommFax = "FaxMachineCentcom";
    private const string PlainFax = "FaxMachineBase";
    private const string CaptainFax = "FaxMachineCaptain";

    [SidedDependency(Side.Server)] private CodewordFaxSystem _codewordFax = default!;
    [SidedDependency(Side.Server)] private CodewordSystem _codewords = default!;
    [SidedDependency(Side.Server)] private PowerReceiverSystem _power = default!;
    [SidedDependency(Side.Server)] private ServerGameTicker _ticker = default!;
    [SidedDependency(Side.Server)] private StationSystem _stations = default!;
    [SidedDependency(Side.Server)] private ILocalizationManager _loc = default!;

    public override PoolSettings PoolSettings => new()
    {
        Dirty = true,
        DummyTicker = false,
        Connected = true,
        Map = PoolManager.TestStation,
    };

    [Test]
    public async Task ItComesBetween30And40MinutesIn()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(_ticker.RunLevel, Is.EqualTo(GameRunLevel.InRound));
            Assert.That(_codewordFax.DueAt, Is.InRange(TimeSpan.FromMinutes(30), TimeSpan.FromMinutes(40)));
        });

        await OverrideCVar(Side.Server, CodewordFaxCVars.Enabled, false);
        await Server.WaitAssertion(() => Assert.That(_codewordFax.DueAt, Is.Null));
    }

    [Test]
    public async Task OnlyOneMachineAtCentralCommandGetsIt()
    {
        var centcomm = new List<EntityUid>();
        var others = new List<EntityUid>();
        await Server.WaitAssertion(() => others.Add(SpawnOnStation(CentcommFax)));
        var grid = await CreateCentcomm();
        await Server.WaitAssertion(() =>
        {
            centcomm.Add(SpawnFax(CentcommFax, new EntityCoordinates(grid, 0.5f, 0.5f)));
            centcomm.Add(SpawnFax(CentcommFax, new EntityCoordinates(grid, 0.5f, 0.5f)));
            others.Add(SpawnFax(PlainFax, new EntityCoordinates(grid, 0.5f, 0.5f)));
            others.Add(SpawnFax(CaptainFax, new EntityCoordinates(grid, 0.5f, 0.5f)));

            Assert.That(Papers(), Is.Empty);
        });

        await SendNow();
        await RunSeconds(6);

        await Server.WaitAssertion(() =>
        {
            Assert.That(_codewordFax.DueAt, Is.Null, "It comes once per round.");

            var papers = Papers();
            Assert.That(papers, Has.Count.EqualTo(1));
            Assert.That(SEntMan.GetComponent<TransformComponent>(papers[0]).GridUid, Is.EqualTo(grid));
            foreach (var fax in centcomm.Concat(others))
            {
                Assert.That(SEntMan.GetComponent<FaxMachineComponent>(fax).PrintingQueue, Is.Empty, SEntMan.ToPrettyString(fax).ToString());
            }

            var paper = SEntMan.GetComponent<PaperComponent>(papers[0]);
            var words = _codewords.GetCodewords("Traitor");
            Assert.That(words, Is.Not.Empty);
            Assert.Multiple(() =>
            {
                foreach (var word in words)
                {
                    Assert.That(paper.Content, Does.Contain(word));
                }

                Assert.That(paper.StampedBy, Has.Count.EqualTo(1));
                Assert.That(paper.EditingDisabled, Is.True);
            });
        });
    }

    /// <summary>
    /// Some stations have the machine of Central Command too, and must not get the words.
    /// </summary>
    [TestCase(false)]
    [TestCase(true)]
    public async Task WithoutAMachineAtCentralCommandNobodyGetsIt(bool centcomm)
    {
        var station = EntityUid.Invalid;
        await Server.WaitAssertion(() => station = SpawnOnStation(CentcommFax));
        if (centcomm)
            await CreateCentcomm();

        await SendNow();
        await RunSeconds(6);
        await Server.WaitAssertion(() =>
        {
            Assert.That(_codewordFax.DueAt, Is.Null);
            Assert.That(Papers(), Is.Empty);
            Assert.That(SEntMan.GetComponent<FaxMachineComponent>(station).PrintingQueue, Is.Empty);
        });
    }

    /// <summary>
    /// Moves the time window to the start of the round, which has passed.
    /// </summary>
    private async Task SendNow()
    {
        await OverrideCVar(Side.Server, CodewordFaxCVars.MinMinutes, 0f);
        await OverrideCVar(Side.Server, CodewordFaxCVars.MaxMinutes, 0f);
        await RunTicksSync(5);
    }

    /// <summary>
    /// A small grid that a station takes for Central Command. The test server does not load the real one.
    /// </summary>
    private async Task<EntityUid> CreateCentcomm()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            var centcomm = SEntMan.EnsureComponent<StationCentcommComponent>(GetStation());
            Assert.That(centcomm.Entity, Is.Null, "The test server loaded a Central Command.");
            centcomm.Entity = map.Grid.Owner;
            centcomm.MapEntity = map.MapUid;
        });
        return map.Grid.Owner;
    }

    private EntityUid GetStation()
    {
        return _stations.GetStations().First(station => _stations.GetLargestGrid(station.Owner) != null).Owner;
    }

    private EntityUid SpawnOnStation(string prototype)
    {
        var grid = _stations.GetLargestGrid(GetStation());
        Assert.That(grid, Is.Not.Null);
        return SpawnFax(prototype, new EntityCoordinates(grid!.Value, 0.5f, 0.5f));
    }

    private EntityUid SpawnFax(string prototype, EntityCoordinates coordinates)
    {
        var fax = SEntMan.SpawnAtPosition(prototype, coordinates);
        _power.SetNeedsPower(fax, false);
        return fax;
    }

    private List<EntityUid> Papers()
    {
        var name = _loc.GetString("codeword-fax-paper-name");
        var papers = new List<EntityUid>();
        var query = SEntMan.AllEntityQueryEnumerator<PaperComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out _, out var meta))
        {
            if (meta.EntityName == name)
                papers.Add(uid);
        }

        return papers;
    }
}
