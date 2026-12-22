// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.GameTicking.Events;
using Content.Server.Station.Events;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestOf(typeof(MeritGateSystem))]
public sealed class MeritGateTest : MeritGameTest
{
    private static readonly string[] GatedJobs =
    {
        "ChiefEngineer", "ChiefMedicalOfficer", "ResearchDirector", "HeadOfSecurity", "Quartermaster",
        "HeadOfPersonnel", "Captain", "Warden", "AtmosphericTechnician", "Chemist", "SalvageSpecialist",
    };

    /// <summary>
    /// Switches the safety valve to a value and recounts. The exam is off so that standing alone decides.
    /// </summary>
    private async Task GateOn(int minQualified = 0, bool exam = false)
    {
        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, minQualified);
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, exam);
        await RunOnServer(() => Gate.Recount());
    }

    private async Task<List<string>> Candidates(NetUserId user, params string[] jobs)
    {
        var list = jobs.Select(job => new ProtoId<JobPrototype>(job)).ToList();
        await Server.WaitPost(() =>
        {
            var ev = new StationJobsGetCandidatesEvent(user, list);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        });

        return list.Select(job => job.Id).ToList();
    }

    private async Task<bool> Allowed(string job)
    {
        var cancelled = false;
        await Server.WaitPost(() =>
        {
            var ev = new IsRoleAllowedEvent(ServerSession!, new List<ProtoId<JobPrototype>> { job }, null);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            cancelled = ev.Cancelled;
        });

        return !cancelled;
    }

    private async Task<HashSet<string>> Disallowed()
    {
        var jobs = new HashSet<ProtoId<JobPrototype>>();
        await Server.WaitPost(() =>
        {
            var ev = new GetDisallowedJobsEvent(ServerSession!, jobs);
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
        });

        return jobs.Select(job => job.Id).ToHashSet();
    }

    private async Task<bool> Locked(NetUserId user, string job)
    {
        var locked = false;
        await Server.WaitPost(() => locked = Gate.IsLocked(user, job));
        return locked;
    }

    [Test]
    [Description("With the valve off, standing decides who may take a gated job.")]
    public async Task GateRemovesAndAllows()
    {
        await GateOn();

        Assert.That(await Candidates(PlayerUser, ChiefEngineer, StationEngineer), Is.EqualTo(new[] { StationEngineer }));
        Assert.That(await Allowed(ChiefEngineer), Is.False);
        Assert.That(await Allowed(StationEngineer), Is.True);
        Assert.That(await Disallowed(), Is.SupersetOf(GatedJobs));

        Assert.That(await Grant(PlayerUser, Engineering, 5), Is.True);

        var disallowed = await Disallowed();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Candidates(PlayerUser, ChiefEngineer, StationEngineer),
                Is.EqualTo(new[] { ChiefEngineer, StationEngineer }));
            Assert.That(await Allowed(ChiefEngineer), Is.True);
            Assert.That(disallowed, Does.Not.Contain(ChiefEngineer));
            Assert.That(disallowed, Does.Not.Contain("AtmosphericTechnician"));

            Assert.That(await Candidates(PlayerUser, Captain), Is.Empty);
            Assert.That(await Allowed(Captain), Is.False);
            Assert.That(disallowed, Does.Contain(Captain));
            Assert.That(await Allowed(HeadOfPersonnel), Is.False, "A total of 5 is below the 8 the job needs.");
        }

        // 5 + 2 = 7: the warden needs 3 in Security.
        Assert.That(await Grant(PlayerUser, Security, 2), Is.True);
        Assert.That(await Allowed(Warden), Is.False);
        Assert.That(await Candidates(PlayerUser, Warden), Is.Empty);

        // 5 + 3 = 8.
        Assert.That(await Grant(PlayerUser, Security, 1), Is.True);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Allowed(Warden), Is.True);
            Assert.That(await Candidates(PlayerUser, Warden), Is.EqualTo(new[] { Warden }));
            Assert.That(await Allowed(HeadOfPersonnel), Is.True);
            Assert.That(await Allowed(Captain), Is.False);
        }

        // 8 + 4 = 12.
        Assert.That(await Grant(PlayerUser, Medical, 4), Is.True);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Allowed(Captain), Is.True);
            Assert.That(await Candidates(PlayerUser, Captain), Is.EqualTo(new[] { Captain }));
            Assert.That(await Disallowed(), Does.Not.Contain(Captain));
        }
    }

    [Test]
    [Description("With every setting at its shipped value a fresh server locks nothing: the state all other tests run in.")]
    public async Task DefaultsLockNothingOnAFreshServer()
    {
        await RunOnServer(() => Gate.Recount());

        var disallowed = await Disallowed();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Candidates(PlayerUser, GatedJobs), Is.EqualTo(GatedJobs));

            foreach (var job in GatedJobs)
            {
                Assert.That(await Allowed(job), Is.True, job);
                Assert.That(disallowed, Does.Not.Contain(job));
            }
        }

        await Server.WaitAssertion(() => Assert.That(Gate.WaivedJobs(), Is.EquivalentTo(GatedJobs)));
    }

    [Test]
    [Description("Until the first count has finished the valve holds every job open.")]
    public async Task NothingIsLockedBeforeTheFirstCount()
    {
        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 3);
        await Server.WaitPost(() => Gate.ResetCountForTest());

        Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.False);
        Assert.That(await Allowed(ChiefEngineer), Is.True);

        await OverrideCVar(Side.Server, MeritCVars.GateMinQualified, 0);
        await Server.WaitPost(() => Gate.ResetCountForTest());

        Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.True);
        Assert.That(await Allowed(ChiefEngineer), Is.False);
    }

    [Test]
    public async Task GateOffChangesNothing()
    {
        await GateOn();
        await OverrideCVar(Side.Server, MeritCVars.Gate, false);

        var disallowed = await Disallowed();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Candidates(PlayerUser, GatedJobs), Is.EqualTo(GatedJobs));
            Assert.That(await Allowed(ChiefEngineer), Is.True);
            Assert.That(await Allowed(Captain), Is.True);
            Assert.That(disallowed.Intersect(GatedJobs), Is.Empty);
        }

        // The whole feature switched off does the same.
        await OverrideCVar(Side.Server, MeritCVars.Gate, true);
        Assert.That(await Allowed(ChiefEngineer), Is.False);
        await OverrideCVar(Side.Server, MeritCVars.Enabled, false);
        Assert.That(await Allowed(ChiefEngineer), Is.True);
        Assert.That(await Candidates(PlayerUser, GatedJobs), Is.EqualTo(GatedJobs));
    }

    [Test]
    [Description("A job stays open to everyone while fewer accounts than the valve qualify for it.")]
    public async Task ValveHoldsGateOpenWhileFewQualify()
    {
        await GateOn(minQualified: 2);

        Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.False);
        await Server.WaitAssertion(() => Assert.That(Gate.WaivedJobs(), Does.Contain(ChiefEngineer)));

        var first = await MakeCrew(Passenger);
        var second = await MakeCrew(Passenger);

        Assert.That(await Grant(first.User, Engineering, 5), Is.True);
        Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.False, "One qualified account is below the valve.");

        Assert.That(await Grant(second.User, Engineering, 5), Is.True);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.True);
            Assert.That(await Locked(first.User, ChiefEngineer), Is.False);
            Assert.That(await Locked(second.User, ChiefEngineer), Is.False);
            Assert.That(await Candidates(PlayerUser, ChiefEngineer, HeadOfSecurity), Is.EqualTo(new[] { HeadOfSecurity }));
            Assert.That(await Locked(PlayerUser, HeadOfSecurity), Is.False);
        }

        await Server.WaitAssertion(() =>
        {
            var waived = Gate.WaivedJobs();
            Assert.That(waived, Does.Not.Contain(ChiefEngineer));
            Assert.That(waived, Does.Contain(HeadOfSecurity));
            Assert.That(Gate.QualifiedCount(ChiefEngineer), Is.EqualTo(2));

            // The senior job of the same department needs 3, which both accounts have too.
            Assert.That(waived, Does.Not.Contain("AtmosphericTechnician"));
        });
    }

    [Test]
    [Description("Entries filed at the end of a round count towards the job lock at once, without waiting for the next round start.")]
    public async Task FilingRecounts()
    {
        await GateOn(minQualified: 1);
        await OpenIssuing();
        var giver = await PlayerAs(ChiefEngineer);
        var engineer = await MakeCrew(StationEngineer);

        // One short of the requirement, from earlier rounds.
        await Seed(engineer.User, null, 4);
        await RunOnServer(() => Gate.Recount());
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gate.QualifiedCount(ChiefEngineer), Is.Zero);
            Assert.That(Gate.WaivedJobs(), Does.Contain(ChiefEngineer));
        });

        var (success, message) = await Issue(giver, engineer.Mind);
        Assert.That(success, Is.True, message);

        // Nothing recounts by hand from here on.
        await Settle();

        await Server.WaitAssertion(() =>
        {
            Assert.That(Gate.QualifiedCount(ChiefEngineer), Is.EqualTo(1));
            Assert.That(Gate.WaivedJobs(), Does.Not.Contain(ChiefEngineer));
        });
        Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.True);
        Assert.That(await Locked(engineer.User, ChiefEngineer), Is.False);
    }

    [Test]
    [Description("An account whose record is not loaded is never locked: a job is not taken away on missing data.")]
    public async Task UnknownUserIsNotLocked()
    {
        await GateOn();

        var stranger = new NetUserId(Guid.NewGuid());
        Assert.That(await Locked(stranger, ChiefEngineer), Is.False);
        Assert.That(await Candidates(stranger, ChiefEngineer, Captain), Is.EqualTo(new[] { ChiefEngineer, Captain }));
    }

    [Test]
    public async Task AntagListsAreIgnored()
    {
        await GateOn();

        var cancelled = true;
        await Server.WaitPost(() =>
        {
            var ev = new IsRoleAllowedEvent(ServerSession!, null, new List<ProtoId<AntagPrototype>> { "Traitor" });
            SEntMan.EventBus.RaiseEvent(EventSource.Local, ref ev);
            cancelled = ev.Cancelled;
        });

        Assert.That(cancelled, Is.False);
    }
}
