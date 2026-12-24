// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.CartridgeLoader;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Inventory;
using Content.Shared.PDA;
using Content.Shared.Station.Systems;
using Robust.Shared.Containers;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// The crew ledger: the program of a rank holder, on the PDA that was issued to them and answering nowhere
/// else.
/// </summary>
[TestOf(typeof(MeritSystem))]
public sealed class MeritLedgerTest : MeritGameTest
{
    private const string Ledger = "MeritLedgerCartridge";
    private const string Record = "MeritRecordCartridge";

    private static readonly EntProtoId SparePda = "PassengerPDA";

    [SidedDependency(Side.Server)] private CartridgeLoaderSystem _loader = default!;
    [SidedDependency(Side.Server)] private StationSpawningSystem _spawning = default!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private SharedUserInterfaceSystem _serverUi = default!;

    /// <summary>
    /// How often a program is on a PDA. Must run on the server thread.
    /// </summary>
    private int Programs(EntityUid pda, string program)
    {
        return _loader.GetAllPrograms(pda)
            .Count(installed => SEntMan.GetComponent<MetaDataComponent>(installed).EntityPrototype?.ID == program);
    }

    private async Task<bool> Passes(ICommonSession session, EntityUid mind, EntityUid? pda)
    {
        var passes = false;
        await Server.WaitPost(() => passes = Merits.PassesPdaRule(session, mind, pda is { } named ? SEntMan.GetNetEntity(named) : null));
        return passes;
    }

    [Test]
    [Description("Every job with a rank spawns with a PDA that holds the crew ledger and the service record, once each, also where the PDA was full before: room is made for both.")]
    public async Task EveryRankJobSpawnsWithBothPrograms()
    {
        await OpenIssuing();

        var grew = new List<string>();

        await Server.WaitAssertion(() =>
        {
            var rules = SProtoMan.Index(MeritMath.Rules);
            var jobs = rules.Top.Concat(rules.Personnel).Concat(rules.Heads.Keys)
                .Where(job => !rules.ActionJobs.Contains(job))
                .Select(job => job.Id)
                .ToList();

            Assert.That(jobs, Is.EquivalentTo(new[]
            {
                Captain, HeadOfPersonnel, ChiefEngineer, ChiefMedicalOfficer, ResearchDirector, HeadOfSecurity, Quartermaster,
            }));

            var coordinates = SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates;

            foreach (var job in jobs)
            {
                // The body and the gear the game gives someone who joins as this job.
                var mob = _spawning.SpawnPlayerMob(coordinates, job, null, null);
                Assert.That(_inventory.TryGetSlotEntity(mob, "id", out var item), Is.True, $"{job} spawned without a PDA.");
                var pda = item!.Value;
                var loader = SEntMan.GetComponent<CartridgeLoaderComponent>(pda);

                Assert.That(Programs(pda, Ledger), Is.Zero, $"{job}: the PDA comes with a crew ledger of its own.");
                var before = loader.DiskSpace;
                var needed = _loader.UsedDiskSpace(pda) + 2 - Programs(pda, Record);

                var mind = Minds.CreateMind(null, $"Officer {job}");
                Minds.TransferTo(mind, mob, mind: mind.Comp);
                Merits.IssuePda(mob, mind);
                SetJob(mind, job);

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(Merits.IssuedPda(mind), Is.EqualTo(pda), job);
                    Assert.That(Programs(pda, Ledger), Is.EqualTo(1), $"{job}: crew ledger");
                    Assert.That(Programs(pda, Record), Is.EqualTo(1), $"{job}: service record");
                    Assert.That(_loader.UsedDiskSpace(pda), Is.LessThanOrEqualTo(loader.DiskSpace), job);
                    Assert.That(loader.DiskSpace, Is.GreaterThanOrEqualTo(before), $"{job}: a PDA never loses room.");
                }

                if (needed > before)
                    grew.Add(job);

                // A second pass (a rebind, a job set again) installs nothing twice.
                Assert.That(Merits.InstallPrograms(mind), Is.True);
                Assert.That(Programs(pda, Ledger), Is.EqualTo(1), job);
                Assert.That(Programs(pda, Record), Is.EqualTo(1), job);
            }
        });

        Assert.That(grew, Does.Contain(HeadOfSecurity),
            "The Head of Security's PDA had room for both programs as it ships, so this test no longer proves that room is made.");
    }

    [Test]
    [Description("Only a rank holder's PDA gets the crew ledger: not an ordinary crew member's, not a second late joiner's into a taken seat, and not the PDA of someone whose card was written to a head's job.")]
    public async Task LedgerOnlyForRankHolders()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var lateHead = await MakeCrew(ChiefMedicalOfficer, lateJoin: true);
        var secondLate = await MakeCrew(ChiefMedicalOfficer, lateJoin: true);

        // Promoted at the ID card console: the card names a head's job, the service record gives no rank.
        await WriteJob(await Card(engineer.Mind), StationEngineer, ChiefEngineer);

        var chiefPda = await IssuedPda(chief.Mind);
        var engineerPda = await IssuedPda(engineer.Mind);
        var latePda = await IssuedPda(lateHead.Mind);
        var secondPda = await IssuedPda(secondLate.Mind);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Programs(chiefPda, Ledger), Is.EqualTo(1));
                Assert.That(Programs(chiefPda, Record), Is.EqualTo(1));

                Assert.That(Programs(engineerPda, Ledger), Is.Zero, "Someone promoted at the console got a crew ledger.");
                Assert.That(Merits.TryGetRank(engineer.Mind, out _), Is.False);
                Assert.That(Merits.GetAuthorityData(engineer.Session), Is.Null);
                Assert.That(Merits.InstallPrograms(engineer.Mind), Is.False);

                // The first late joiner into an empty seat holds it (owner answer 2); the next one does not.
                Assert.That(Merits.TryGetRank(lateHead.Mind, out _), Is.True);
                Assert.That(Programs(latePda, Ledger), Is.EqualTo(1));
                Assert.That(Merits.TryGetRank(secondLate.Mind, out _), Is.False);
                Assert.That(Programs(secondPda, Ledger), Is.Zero);

                var data = Merits.GetAuthorityData(chief.Session);
                Assert.That(data, Is.Not.Null);
                Assert.That(data!.NeedsPda, Is.True);
                Assert.That(data.Pda, Is.EqualTo(SEntMan.GetNetEntity(chiefPda)));
            }
        });
    }

    [Test]
    [Description("A request of a rank holder is accepted only when it names the PDA that was issued to them and they have that PDA open. Someone else's PDA does not answer, open or not, and a stolen one does not answer the thief.")]
    public async Task OwnPdaRule()
    {
        await OpenIssuing();
        Assert.That(MeritCVars.OwnPda.DefaultValue, Is.True);

        await PlayerAs(Passenger);
        var chief = await MakeCrew(ChiefEngineer);
        var cmo = await MakeCrew(ChiefMedicalOfficer);
        var engineer = await MakeCrew(StationEngineer);
        var ai = await MakeCrew(StationAi);

        var chiefPda = await IssuedPda(chief.Mind);
        var cmoPda = await IssuedPda(cmo.Mind);
        var engineerPda = await IssuedPda(engineer.Mind);

        using (Assert.EnterMultipleScope())
        {
            // Closed.
            Assert.That(await Passes(chief.Session, chief.Mind, chiefPda), Is.False, "The PDA is not open.");
            Assert.That(await Passes(chief.Session, chief.Mind, null), Is.False, "No PDA named.");
        }

        await OpenPda(chief.Session, chiefPda);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Passes(chief.Session, chief.Mind, chiefPda), Is.True);
            Assert.That(await Passes(chief.Session, chief.Mind, null), Is.False, "Open, but the request names no PDA.");
            Assert.That(await Passes(chief.Session, chief.Mind, cmoPda), Is.False, "Another officer's PDA was named.");
            Assert.That(await Passes(chief.Session, chief.Mind, engineerPda), Is.False);

            // Someone else's session speaking for the chief's mind.
            Assert.That(await Passes(cmo.Session, chief.Mind, chiefPda), Is.False);
        }

        using (Assert.EnterMultipleScope())
        {
            // The station AI has no PDA and is not asked for one.
            await Server.WaitAssertion(() =>
            {
                Assert.That(Merits.NeedsPda(ai.Mind), Is.False);
                Assert.That(Merits.NeedsPda(chief.Mind), Is.True);
                Assert.That(Merits.GetAuthorityData(ai.Session)?.NeedsPda, Is.False);
            });
            Assert.That(await Passes(ai.Session, ai.Mind, null), Is.True);

            // Someone without a rank is refused for that, where the request is handled, and not for a PDA.
            Assert.That(await Passes(engineer.Session, engineer.Mind, null), Is.True);
            var (success, message) = await Issue(engineer.Mind, chief.Mind);
            Assert.That(success, Is.False);
            Assert.That(message, Is.EqualTo(Text("merits-issue-fail-authority")));
        }

        // Closed again.
        await ClosePda(chief.Session, chiefPda);
        Assert.That(await Passes(chief.Session, chief.Mind, chiefPda), Is.False);

        // A stolen PDA: another officer took the chief's PDA and has it open. It is not theirs, so it does
        // not answer them; their own, which is closed, does not either; and the chief no longer has it open.
        await Server.WaitAssertion(() =>
        {
            var thief = cmo.Session.AttachedEntity!.Value;
            Assert.That(SEntMan.System<SharedContainerSystem>().TryRemoveFromContainer(chiefPda, true), Is.True);
            SEntMan.System<SharedTransformSystem>().SetCoordinates(chiefPda, SEntMan.GetComponent<TransformComponent>(thief).Coordinates);
            Assert.That(_hands.TryPickupAnyHand(thief, chiefPda), Is.True, "The thief could not take the PDA.");

            _serverUi.OpenUi(chiefPda, PdaUiKey.Key, cmo.Session);
            Assert.That(_serverUi.IsUiOpen(chiefPda, PdaUiKey.Key, thief), Is.True, "The stolen PDA did not open.");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Merits.PassesPdaRule(cmo.Session, cmo.Mind, SEntMan.GetNetEntity(chiefPda)), Is.False,
                    "A stolen PDA answered the thief.");
                Assert.That(Merits.PassesPdaRule(cmo.Session, cmo.Mind, SEntMan.GetNetEntity(cmoPda)), Is.False);
                Assert.That(Merits.PassesPdaRule(chief.Session, chief.Mind, SEntMan.GetNetEntity(chiefPda)), Is.False,
                    "The officer does not have the stolen PDA open.");
                Assert.That(Merits.IssuedPda(chief.Mind), Is.EqualTo(chiefPda), "A theft does not change whose PDA it is.");
            }
        });

        // The rule switched off (not the default): no PDA is asked for, and the client is told.
        await OverrideCVar(Side.Server, MeritCVars.OwnPda, false);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Passes(chief.Session, chief.Mind, null), Is.True);
            await Server.WaitAssertion(() => Assert.That(Merits.GetAuthorityData(chief.Session)?.NeedsPda, Is.False));
        }

        await OverrideCVar(Side.Server, MeritCVars.OwnPda, true);
        Assert.That(await Passes(chief.Session, chief.Mind, null), Is.False);
    }

    [Test]
    [Description("A lost or destroyed PDA ends the officer's crew ledger for the round. An administrator binds the PDA the officer carries (in the ID slot, else in a hand); it gets both programs and answers from then on.")]
    public async Task LostPdaAndRebind()
    {
        await OpenIssuing();
        await PlayerAs(Passenger);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);
        var old = await IssuedPda(chief.Mind);

        await OpenPda(chief.Session, old);
        Assert.That(await Passes(chief.Session, chief.Mind, old), Is.True);

        var oldNet = NetEntity.Invalid;
        await Server.WaitPost(() =>
        {
            oldNet = SEntMan.GetNetEntity(old);
            SEntMan.DeleteEntity(old);
        });
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
            Assert.That(Merits.PassesPdaRule(chief.Session, chief.Mind, oldNet), Is.False, "A PDA that is gone still answered."));
        await Server.WaitAssertion(() =>
        {
            var data = Merits.GetAuthorityData(chief.Session);
            Assert.That(data, Is.Not.Null, "The rank itself is not lost with the PDA.");
            Assert.That(data!.NeedsPda, Is.True);
            Assert.That(data.Pda, Is.Null);

            // Nothing carried: nothing to bind.
            Assert.That(Merits.Rebind(chief.Session), Is.Null);
        });

        // A spare PDA in the hand.
        var spare = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            var body = chief.Session.AttachedEntity!.Value;
            spare = SSpawnAtPosition(SparePda, SEntMan.GetComponent<TransformComponent>(body).Coordinates);
            Assert.That(_hands.TryPickupAnyHand(body, spare), Is.True, "The officer could not pick the spare PDA up.");
            Assert.That(Programs(spare, Ledger), Is.Zero);
        });

        // Carried, but not bound: it does not answer.
        await OpenPda(chief.Session, spare);
        Assert.That(await Passes(chief.Session, chief.Mind, spare), Is.False);

        var logged = Merits.RecentLog.Count;
        await Server.WaitAssertion(() => Assert.That(Merits.Rebind(chief.Session, "Test Admin"), Is.EqualTo(spare)));
        await RunTicksSync(2);

        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Merits.IssuedPda(chief.Mind), Is.EqualTo(spare));
                Assert.That(Programs(spare, Ledger), Is.EqualTo(1));
                Assert.That(Programs(spare, Record), Is.EqualTo(1));
                Assert.That(Merits.GetAuthorityData(chief.Session)?.Pda, Is.EqualTo(SEntMan.GetNetEntity(spare)));
                Assert.That(Merits.RecentLog.Skip(logged).Select(line => line.Text),
                    Has.Some.Contain("Test Admin").And.Contain("as the PDA issued to them"));
            }
        });

        Assert.That(await Passes(chief.Session, chief.Mind, spare), Is.True);

        // Someone without a rank is bound too, and gets no crew ledger for it.
        var engineerPda = await IssuedPda(engineer.Mind);
        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.Rebind(engineer.Session), Is.EqualTo(engineerPda), "The PDA in the ID slot comes first.");
            Assert.That(Programs(engineerPda, Ledger), Is.Zero);
        });
    }
}
