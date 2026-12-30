// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Client._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// Overturning a decision: who may, how often, and what it does to the counter and to the author's limits.
/// </summary>
[TestOf(typeof(MeritSystem))]
public sealed class MeritOverturnTest : MeritGameTest
{
    [SidedDependency(Side.Client)] private MeritClientSystem _client = default!;

    [Test]
    [Description("A reversal that recounts a later entry gives its author none of the 48 hour limit back.")]
    public async Task RecountAfterAReversalGivesNoPairAllowanceBack()
    {
        await OpenIssuing();
        // The round's pool is not what is tested here, and it is smaller than the award.
        await OverrideCVar(Side.Server, MeritCVars.StationPoolPlusPerX, 100);
        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var (success, message, award) = await Change(personnel.Mind, engineer.Mind, Engineering, 10);
        Assert.That(success, Is.True, message);
        (success, message, var deduction) = await Change(chief.Mind, engineer.Mind, Engineering, -2);
        Assert.That(success, Is.True, message);
        Assert.That(deduction.Applied, Is.EqualTo(-2));

        // Without the award the counter is at 0, so the later deduction now moves nothing.
        (success, message) = await Overturn(captain, award.Id);
        Assert.That(success, Is.True, message);
        Assert.That((await Rows(engineer.User)).Single(row => row.Id == deduction.Id).Applied, Is.Zero);

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.PairUsed(chief.User, engineer.User), Is.EqualTo(new StandingAllowance(0, 2)));
            Assert.That(Merits.PairUsed(personnel.User, engineer.User), Is.EqualTo(new StandingAllowance(10, 0)),
                "An overturned decision still counts.");
        });
    }

    [Test]
    [Description("The Captain overturns a head's decision: the counter is replayed, a history line records it, and the head gets nothing back.")]
    public async Task CaptainOverturnsAHead()
    {
        await OpenIssuing();
        await ListenForNotices();
        var captain = await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        await SetPoints(engineer.User, Engineering, 10);

        var (success, message, award) = await Change(chief.Mind, engineer.Mind, Engineering, 5);
        Assert.That(success, Is.True, message);
        var (_, _, deduction) = await Change(chief.Mind, engineer.Mind, Engineering, -2);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(13));
        Notices.Clear();

        (success, message) = await Overturn(captain, award.Id);
        Assert.That(success, Is.True, message);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-overturn-ok", ("left", 2))));

        var rows = (await Rows(engineer.User)).ToDictionary(row => row.Id);
        var record = rows.Values.Single(row => row.Kind == (int) StandingChangeKind.Overturn);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(rows[award.Id].Status, Is.EqualTo((int) StandingChangeStatus.Overturned));
            Assert.That(rows[deduction.Id].Status, Is.EqualTo((int) StandingChangeStatus.Applied));
            Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(8));
            Assert.That(await StoredStanding(engineer.User, Engineering), Is.EqualTo(8));

            Assert.That((record.Amount, record.Applied), Is.EqualTo((0, 0)));
            Assert.That(record.RelatedId, Is.EqualTo(award.Id));
            Assert.That(record.AuthorUserId, Is.EqualTo(PlayerUser.UserId));
            Assert.That(record.AuthorJob, Is.EqualTo(Captain));
            Assert.That(record.Reason, Is.EqualTo(Reason));

            Assert.That(NoticesOf(engineer.Session), Has.Count.EqualTo(1), "The receiver is told.");
            Assert.That(NoticesOf(chief.Session), Has.Count.EqualTo(1), "The author is told.");
        }

        await Server.WaitAssertion(() =>
        {
            // An overturned decision still counts against the author.
            Assert.That(Merits.PoolUsed(ChiefEngineer), Is.EqualTo(new StandingAllowance(5, 2)));
            Assert.That(Merits.EmployeeUsed(ChiefEngineer, engineer.User), Is.EqualTo(new StandingAllowance(5, 2)));
            Assert.That(Merits.PairUsed(chief.User, engineer.User), Is.EqualTo(new StandingAllowance(5, 2)));

            Assert.That(Merits.TryGetRank(captain, out var rank), Is.True);
            Assert.That(Merits.OverturnsLeft(rank), Is.EqualTo(2));
            Assert.That(Merits.GetRoundStats().Overturns, Is.EqualTo(1));
            Assert.That(Merits.AlertsThisRound.Count(alert => alert.Contains("overturned")), Is.EqualTo(1), "Every overturn tells the admins.");
        });

        // A deduction that is overturned gives the points back.
        (success, message) = await Overturn(captain, deduction.Id);
        Assert.That(success, Is.True, message);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(10));

        // What is overturned cannot be overturned again.
        (success, message) = await Overturn(captain, award.Id);
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(Text("merits-overturn-fail-row")));
    }

    [Test]
    [Description("The Captain may overturn three decisions a round, the Head of Personnel one, a department head none.")]
    public async Task Quotas()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        var ids = new int[6];
        for (var i = 0; i < ids.Length; i++)
        {
            var (success, message, result) = await Change(chief.Mind, engineer.Mind, Engineering, 1);
            Assert.That(success, Is.True, message);
            ids[i] = result.Id;
        }

        // A head overturns nothing, not even with the investigation box ticked.
        var (ok, text) = await Overturn(chief.Mind, ids[0], investigated: true);
        Assert.That(ok, Is.False);
        Assert.That(text, Is.EqualTo(Text("merits-overturn-fail-rank")));

        Assert.That((await Overturn(personnel.Mind, ids[0])).Success, Is.True);
        (ok, text) = await Overturn(personnel.Mind, ids[1]);
        Assert.That(ok, Is.False);
        Assert.That(text, Is.EqualTo(SLoc.GetString("merits-overturn-fail-quota", ("limit", 1))));

        for (var i = 1; i <= 3; i++)
        {
            (ok, text) = await Overturn(captain, ids[i]);
            Assert.That(ok, Is.True, text);
        }

        (ok, text) = await Overturn(captain, ids[4]);
        Assert.That(ok, Is.False);
        Assert.That(text, Is.EqualTo(SLoc.GetString("merits-overturn-fail-quota", ("limit", 3))));

        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(2));
    }

    [Test]
    [Description("Owner answer 14: a decision of the Captain or the station AI is overturned only after an investigation, and the Head of Personnel may do that too.")]
    public async Task TopDecisionsNeedAnInvestigation()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var ai = await MakeCrew(StationAi);
        var engineer = await MakeCrew(StationEngineer);

        var (_, _, byCaptain) = await Change(captain, engineer.Mind, Engineering, 2);
        var (_, _, byAi) = await Change(ai.Mind, engineer.Mind, Engineering, 3);
        var (_, _, byPersonnel) = await Change(personnel.Mind, engineer.Mind, Engineering, 1);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(6));

        // The Head of Personnel and the Captain's decision.
        var (ok, text) = await Overturn(personnel.Mind, byCaptain.Id);
        Assert.That(ok, Is.False);
        Assert.That(text, Is.EqualTo(Text("merits-overturn-fail-investigate")));

        (ok, text) = await Overturn(personnel.Mind, byCaptain.Id, investigated: true);
        Assert.That(ok, Is.True, text);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(4));

        // The Captain and the AI's decision.
        (ok, text) = await Overturn(captain, byAi.Id);
        Assert.That(ok, Is.False);
        Assert.That(text, Is.EqualTo(Text("merits-overturn-fail-investigate")));

        (ok, text) = await Overturn(captain, byAi.Id, investigated: true);
        Assert.That(ok, Is.True, text);
        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(1));

        // A lower rank's decision needs no investigation.
        (ok, text) = await Overturn(ai.Mind, byPersonnel.Id);
        Assert.That(ok, Is.True, text);
        Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
    }

    [Test]
    [Description("Nobody overturns their own decision, a decision about themselves, one of an equal rank that is not the highest, an administrative entry or an entry that does not exist; and a reason is needed.")]
    public async Task WhatCannotBeOverturned()
    {
        await OpenIssuing();
        var captain = await PlayerAs(Captain);
        var personnel = await MakeCrew(HeadOfPersonnel);
        var ai = await MakeCrew(StationAi);
        var engineer = await MakeCrew(StationEngineer);

        var (_, _, own) = await Change(captain, engineer.Mind, Engineering, 1);
        var (_, _, aboutCaptain) = await Change(ai.Mind, captain, Command, 1);
        var (_, _, byPersonnel) = await Change(personnel.Mind, engineer.Mind, Engineering, 1);

        await SetPoints(engineer.User, Medical, 3);
        var admin = (await Rows(engineer.User)).First(row => row.Kind == (int) StandingChangeKind.Admin);

        var refused = Text("merits-overturn-fail-row");

        foreach (var (who, id, what) in new[]
                 {
                     (captain, own.Id, "the Captain's own decision"),
                     (captain, aboutCaptain.Id, "a decision about the Captain"),
                     (personnel.Mind, byPersonnel.Id, "the Head of Personnel's own decision"),
                     (captain, admin.Id, "an administrative entry"),
                     (captain, 999999, "an entry that does not exist"),
                     (captain, 0, "entry 0"),
                 })
        {
            var (ok, text) = await Overturn(who, id, investigated: true);
            Assert.That(ok, Is.False, what);
            Assert.That(text, Is.EqualTo(refused), what);
        }

        var (success, message) = await Overturn(captain, byPersonnel.Id, reason: " x ");
        Assert.That(success, Is.False);
        Assert.That(message, Is.EqualTo(SLoc.GetString("merits-issue-fail-reason", ("min", MeritMath.MinReasonLength))));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(captain, out var rank), Is.True);
            Assert.That(Merits.OverturnsLeft(rank), Is.EqualTo(3), "A refused overturn uses nothing.");
        });

        Assert.That(await Standing(engineer.User, Engineering), Is.EqualTo(2));
        Assert.That((await Rows(engineer.User)).Count(row => row.Kind == (int) StandingChangeKind.Overturn), Is.Zero);
    }

    [Test]
    [Description("A rank holder who opens a record is handed an overturn handle only for the entries they may overturn, never a row id.")]
    public async Task HandlesOnlyForWhatMayBeOverturned()
    {
        await OpenIssuing();
        await PlayerAs(Captain);
        var chief = await MakeCrew(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        Assert.That((await Change(chief.Mind, engineer.Mind, Engineering, 2)).Success, Is.True);
        await SetPoints(engineer.User, Medical, 3);

        var token = await Token(engineer.Mind);

        var seen = (await View(ServerSession!, token)).Data!;
        using (Assert.EnterMultipleScope())
        {
            Assert.That(seen.History.Select(row => row.Id), Is.All.Zero);
            Assert.That(seen.History.Single(row => row.Kind == StandingChangeKind.Award).Handle, Is.Not.Zero);
            Assert.That(seen.History.Single(row => row.Kind == StandingChangeKind.Admin).Handle, Is.Zero);
        }

        // The head who made the decision is offered nothing.
        var own = (await View(chief.Session, token)).Data!;
        Assert.That(own.History.Select(row => row.Handle), Is.All.Zero);
    }

    [Test]
    [Description("An overturn about someone the officer may not open is refused by the server, however it is asked for: the Head of Personnel cannot touch a decision about the Captain, and can one of the station AI about an engineer.")]
    public async Task HeadOfPersonnelCannotOverturnAboutTheCaptain()
    {
        await OpenIssuing();
        var personnel = await PlayerAs(HeadOfPersonnel);
        var pda = await IssuedPda(personnel);
        await OpenPda(ServerSession!, pda);
        var captain = await MakeCrew(Captain);
        var ai = await MakeCrew(StationAi);
        var engineer = await MakeCrew(StationEngineer);

        var (_, _, aboutCaptain) = await Change(ai.Mind, captain.Mind, Command, 1);
        var (_, _, aboutEngineer) = await Change(ai.Mind, engineer.Mind, Engineering, 3);

        var results = new List<(bool Success, string Message)>();
        void OnResult(bool success, string message) => results.Add((success, message));
        await Client.WaitPost(() => _client.OverturnResult += OnResult);

        // The request a modified client would send: a handle it was never offered.
        async Task Send(int rowId)
        {
            var handle = 0;
            NetEntity named = default;
            await Server.WaitPost(() =>
            {
                handle = Merits.GetHandle(rowId);
                named = SEntMan.GetNetEntity(pda);
            });
            await Client.WaitPost(() => CEntMan.EntityNetManager.SendSystemNetworkMessage(
                new MeritOverturnRequestEvent(handle, Reason, true, named)));
            await RunTicksSync(30);
        }

        await Send(aboutCaptain.Id);
        await Send(aboutEngineer.Id);
        await Client.WaitPost(() => _client.OverturnResult -= OnResult);

        Assert.That(results, Has.Count.EqualTo(2));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(results[0], Is.EqualTo((false, Text("merits-overturn-fail-row"))));
            Assert.That(results[1].Success, Is.True, results[1].Message);
            Assert.That(await Standing(captain.User, Command), Is.EqualTo(1));
            Assert.That(await Standing(engineer.User, Engineering), Is.Zero);
        }
    }
}
