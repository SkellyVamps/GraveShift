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
using Content.Shared.Preferences;
using Content.Shared.CCVar;
using Content.Shared.Roles;
using Content.Shared.Station.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

/// <summary>
/// The job gate: which jobs need standing points, and the decision each round makes about them.
/// </summary>
[TestOf(typeof(MeritGateSystem))]
public sealed class MeritGateTest : MeritGameTest
{
    private static readonly string[] GatedJobs =
    {
        "Captain", "HeadOfPersonnel", "HeadOfSecurity", "ChiefMedicalOfficer", "ResearchDirector", "ChiefEngineer",
        "Quartermaster", "StationAi", "Warden", "AtmosphericTechnician", "Chemist", "SalvageSpecialist",
    };

    [SidedDependency(Side.Server)] private MeritExamSystem _exam = default!;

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

    private async Task<bool> Qualifies(NetUserId user, string job)
    {
        var qualifies = false;
        await Server.WaitPost(() =>
        {
            Assert.That(Gate.TryGetGate(job, out var gate), Is.True);
            qualifies = Gate.Qualifies(user, gate);
        });
        return qualifies;
    }

    [Test]
    [Description("Owner answer 1: on a server where nobody has points yet, the round that started opened every gated job to everyone.")]
    public async Task FreshServerOpensEveryGatedJob()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(Gate.Gates.Select(gate => gate.Job.Id), Is.EquivalentTo(GatedJobs));
            Assert.That(Gate.RoundDecided, Is.True, "The round start did not decide.");
            Assert.That(Gate.OpenJobs(), Is.EquivalentTo(GatedJobs));
        });

        Assert.That(await Disallowed(), Is.Empty);
        Assert.That(await Allowed(Captain), Is.True);
        Assert.That(await Candidates(PlayerUser, Captain, ChiefEngineer, Warden), Is.EqualTo(new[] { Captain, ChiefEngineer, Warden }));
    }

    [Test]
    [Description("A job that a ready player qualifies for and has switched on is on points for the round: the qualified player may take it, everyone else may not. The other gated jobs stay open.")]
    public async Task QualifiedReadyPlayerPutsTheJobOnPoints()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);

        await SetPoints(PlayerUser, Engineering, 200);
        await Decide((PlayerUser, new[] { ChiefEngineer, Captain }), (other.User, new[] { ChiefEngineer, Captain }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.False);
            Assert.That(await Locked(other.User, ChiefEngineer), Is.True);
            Assert.That(await Candidates(other.User, ChiefEngineer, StationEngineer), Is.EqualTo(new[] { StationEngineer }));
            Assert.That(await Candidates(PlayerUser, ChiefEngineer, StationEngineer), Is.EqualTo(new[] { ChiefEngineer, StationEngineer }));
            Assert.That(await Allowed(ChiefEngineer), Is.True);

            // 200 in Engineering also covers the Atmospheric Technician, but the player did not ask for it.
            Assert.That(Gate.IsOpen(AtmosphericTechnician), Is.True);
            Assert.That(await Locked(other.User, AtmosphericTechnician), Is.False);

            // Nobody qualifies for Captain: open to everyone, the unqualified included.
            Assert.That(Gate.IsOpen(Captain), Is.True);
            Assert.That(await Locked(other.User, Captain), Is.False);
            Assert.That(await Candidates(other.User, Captain), Is.EqualTo(new[] { Captain }));
            Assert.That(Gate.OpenJobs(), Is.EquivalentTo(GatedJobs.Except(new[] { ChiefEngineer })));
        }

        // The player's own list: what they lack is locked only where the job is on points.
        await SetPoints(PlayerUser, Engineering, 199);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Allowed(ChiefEngineer), Is.False);
            Assert.That(await Disallowed(), Is.EquivalentTo(new[] { ChiefEngineer }));
            Assert.That(await Allowed(Captain), Is.True);
        }
    }

    [Test]
    [Description("A player who has the points but could not be given the job (here: without the playtime it asks for where the point override is off) does not put it on points.")]
    public async Task PlayerWhoCannotBeAssignedDoesNotLockTheJob()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await OverrideCVar(Side.Server, CCVars.GameRoleTimerOverride, "");
        await SetPoints(PlayerUser, Engineering, 200);

        // With role timers off assignment would take them: the job is on points.
        await OverrideCVar(Side.Server, CCVars.GameRoleTimers, false);
        await Decide((PlayerUser, new[] { ChiefEngineer }));
        await Server.WaitAssertion(() => Assert.That(Gate.IsOpen(ChiefEngineer), Is.False));

        await OverrideCVar(Side.Server, CCVars.GameRoleTimers, true);
        await Decide((PlayerUser, new[] { ChiefEngineer }));
        await Server.WaitAssertion(() => Assert.That(Gate.IsOpen(ChiefEngineer), Is.True));
    }

    [Test]
    [Description("The station AI asks for points and the exam like the other command jobs, and for no playtime as a cyborg.")]
    public async Task StationAiNeedsNoCyborgHours()
    {
        await OverrideCVar(Side.Server, CCVars.GameRoleTimers, true);
        var other = await MakeCrew(Passenger);
        await GivePointsFor(PlayerUser, StationAi);
        Assert.That(await RunOnServer(() => _exam.AdminPass(PlayerUser, MeritMath.ExamId, "Test Admin")), Is.True);

        await Decide((PlayerUser, new[] { StationAi }), (other.User, new[] { StationAi }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(StationAi), Is.False, "The player has no playtime and still counts.");
            Assert.That(await Candidates(PlayerUser, StationAi), Is.EqualTo(new[] { StationAi }));
            Assert.That(await Allowed(StationAi), Is.True);
            Assert.That(await Candidates(other.User, StationAi), Is.Empty);
        }

        // Nobody qualifies: open to everyone, without playtime either.
        await Decide((other.User, new[] { StationAi }));
        Assert.That(await Candidates(other.User, StationAi), Is.EqualTo(new[] { StationAi }));
    }

    [Test]
    [Description("A ready player counts for one gated job only, so their other gated jobs stay open to the others. Of two set equally high the one listed first in the rules is counted.")]
    public async Task OnePlayerPutsOneJobOnPoints()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);
        await SetPoints(PlayerUser, Engineering, 200);
        await SetPoints(PlayerUser, Security, 150);

        await Decide((PlayerUser, new[] { Warden, ChiefEngineer }), (other.User, new[] { Warden, ChiefEngineer }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(ChiefEngineer), Is.False, "Chief Engineer comes before Warden in the rules.");
            Assert.That(Gate.IsOpen(Warden), Is.True);
            Assert.That(await Candidates(other.User, ChiefEngineer, Warden), Is.EqualTo(new[] { Warden }));
        }

        // The one set higher is counted, wherever it stands in the rules.
        await Server.WaitPost(() =>
        {
            var profile = new HumanoidCharacterProfile()
                .WithJobPriority(Warden, JobPriority.High)
                .WithJobPriority(ChiefEngineer, JobPriority.Medium);
            Gate.Decide(new[] { PlayerUser }, new Dictionary<NetUserId, HumanoidCharacterProfile> { [PlayerUser] = profile });
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(Warden), Is.False);
            Assert.That(Gate.IsOpen(ChiefEngineer), Is.True);
        }
    }

    [Test]
    [Description("Two players who qualify for Captain and Head of Personnel and rank them alike: the Captain has one seat, so the second counts for Head of Personnel and both jobs are on points.")]
    public async Task RunnerUpCountsForTheirNextJob()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);
        await GivePointsFor(PlayerUser, Captain);
        await GivePointsFor(other.User, Captain);

        await DecideRanked(
            (PlayerUser, new[] { Captain, HeadOfPersonnel }),
            (other.User, new[] { Captain, HeadOfPersonnel }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(Captain), Is.False);
            Assert.That(Gate.IsOpen(HeadOfPersonnel), Is.False);
        }
    }

    [Test]
    [Description("Of two players who rank Captain first only one ranks Head of Personnel too: that one is the runner-up whichever of the two it is, so Head of Personnel stays on points.")]
    public async Task RunnerUpIsTheOneWithAnotherJob()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);
        await GivePointsFor(PlayerUser, Captain);
        await GivePointsFor(other.User, Captain);

        foreach (var (both, captainOnly) in new[] { (PlayerUser, other.User), (other.User, PlayerUser) })
        {
            await DecideRanked((captainOnly, new[] { Captain }), (both, new[] { Captain, HeadOfPersonnel }));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Gate.IsOpen(Captain), Is.False);
                Assert.That(Gate.IsOpen(HeadOfPersonnel), Is.False);
            }
        }

        // One player alone still reserves one job only.
        await DecideRanked((PlayerUser, new[] { Captain, HeadOfPersonnel }));
        Assert.That(Gate.IsOpen(HeadOfPersonnel), Is.True);
    }

    [Test]
    [Description("A ready player counts for the gated job they set highest, even one no station has a place for at round start.")]
    public async Task PriorityComesBeforeARoundStartSeat()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await GiveRoundStartSeats(ChiefEngineer, 1);
        await GivePointsFor(PlayerUser, ChiefEngineer);
        await GivePointsFor(PlayerUser, Warden);

        await DecideRanked((PlayerUser, new[] { Warden, ChiefEngineer }));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(Warden), Is.False, "The job set highest has no seat and is still the one counted.");
            Assert.That(Gate.IsOpen(ChiefEngineer), Is.True);
        }
    }

    [Test]
    [Description("Of two gated jobs set equally high, the one with a place at round start is counted, ahead of one listed earlier in the rules.")]
    public async Task RoundStartSeatBreaksATieOfPriorities()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await GiveRoundStartSeats(Warden, 1);
        await GivePointsFor(PlayerUser, ChiefEngineer);
        await GivePointsFor(PlayerUser, Warden);

        await Server.WaitPost(() =>
        {
            var profile = new HumanoidCharacterProfile()
                .WithJobPriority(ChiefEngineer, JobPriority.Medium)
                .WithJobPriority(Warden, JobPriority.Medium);
            Gate.Decide(new[] { PlayerUser }, new Dictionary<NetUserId, HumanoidCharacterProfile> { [PlayerUser] = profile });
        });

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(Warden), Is.False);
            Assert.That(Gate.IsOpen(ChiefEngineer), Is.True);
        }
    }

    [Test]
    [Description("A job with two round-start seats keeps two of the players who rank it first; only a third one counts for their next job.")]
    public async Task RunnerUpOfAJobWithTwoSeats()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await GiveRoundStartSeats(Captain, 2);
        var second = await MakeCrew(Passenger);
        var third = await MakeCrew(Passenger);
        foreach (var user in new[] { PlayerUser, second.User, third.User })
        {
            await GivePointsFor(user, Captain);
        }

        var both = new[] { Captain, HeadOfPersonnel };
        await DecideRanked((PlayerUser, both), (second.User, both));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(Captain), Is.False);
            Assert.That(Gate.IsOpen(HeadOfPersonnel), Is.True, "Both players have a Captain seat.");
        }

        await DecideRanked((PlayerUser, both), (second.User, both), (third.User, both));

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(Captain), Is.False);
            Assert.That(Gate.IsOpen(HeadOfPersonnel), Is.False, "The third player counts for their next job.");
        }
    }

    /// <summary>
    /// Gives the test station round-start seats for a job, as a map that lists it does.
    /// </summary>
    private async Task GiveRoundStartSeats(string job, int seats)
    {
        await Server.WaitAssertion(() =>
        {
            var station = Ticker.GetSpawnableStations().Single();
#pragma warning disable RA0002 // The test station's map lists no gated job; this stands in for one that does.
            SEntMan.GetComponent<StationJobsComponent>(station).SetupAvailableJobs[job] = new[] { seats, seats };
#pragma warning restore RA0002
        });
    }

    /// <summary>
    /// Has the round decide from these ready players, each ranking their first job high and the rest medium.
    /// </summary>
    private async Task DecideRanked(params (NetUserId User, string[] Jobs)[] ready)
    {
        await Server.WaitPost(() =>
        {
            var profiles = ready.ToDictionary(
                player => player.User,
                player => player.Jobs.Skip(1).Aggregate(
                    new HumanoidCharacterProfile().WithJobPriority(player.Jobs[0], JobPriority.High),
                    (profile, job) => profile.WithJobPriority(job, JobPriority.Medium)));

            Gate.Decide(ready.Select(player => player.User), profiles);
        });
        await RunTicksSync(2);
    }

    [Test]
    [Description("A player who qualifies but has not switched the job on does not put it on points.")]
    public async Task QualifiedPlayerWhoDoesNotWantTheJob()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);

        await SetPoints(PlayerUser, Engineering, 200);
        await Decide((PlayerUser, new[] { StationEngineer }), (other.User, new[] { ChiefEngineer }));

        Assert.That(Gate.IsOpen(ChiefEngineer), Is.True);
        Assert.That(await Locked(other.User, ChiefEngineer), Is.False);

        // And a qualified player who is not ready decides nothing either.
        await Decide((other.User, new[] { ChiefEngineer }));
        Assert.That(Gate.IsOpen(ChiefEngineer), Is.True);
    }

    [Test]
    [Description("The thresholds: a job with several departments needs every one of them.")]
    public async Task EveryListedDepartmentIsNeeded()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);

        await GivePointsFor(PlayerUser, Captain);
        Assert.That(await Qualifies(PlayerUser, Captain), Is.True);
        Assert.That(await Qualifies(PlayerUser, HeadOfPersonnel), Is.True, "The Captain's points cover the Head of Personnel.");
        Assert.That(await Qualifies(PlayerUser, StationAi), Is.False, "The station AI also needs Silicon.");
        Assert.That(await Qualifies(PlayerUser, ChiefEngineer), Is.False);

        await SetPoints(PlayerUser, Cargo, 29);
        Assert.That(await Qualifies(PlayerUser, Captain), Is.False, "One point short in one department.");
        Assert.That(await Qualifies(PlayerUser, HeadOfPersonnel), Is.False);

        await SetPoints(PlayerUser, Cargo, 30);
        await SetPoints(PlayerUser, Command, 199);
        Assert.That(await Qualifies(PlayerUser, Captain), Is.False);
        Assert.That(await Qualifies(PlayerUser, HeadOfPersonnel), Is.True, "150 in Command is enough there.");

        await SetPoints(PlayerUser, Silicon, 200);
        await SetPoints(PlayerUser, Command, 200);
        Assert.That(await Qualifies(PlayerUser, StationAi), Is.True);
    }

    [Test]
    [Description("Owner answer 17: the exam is part of qualifying for the seven command jobs and the station AI only, and is not needed for a job that is open to everyone that round.")]
    public async Task ExamIsPartOfQualifyingForCommandOnly()
    {
        var other = await MakeCrew(Passenger);

        await SetPoints(PlayerUser, Engineering, 200);
        await SetPoints(PlayerUser, Security, 150);

        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Qualifies(PlayerUser, ChiefEngineer), Is.False, "The points alone do not qualify for a command job.");
            Assert.That(await Qualifies(PlayerUser, Warden), Is.True, "The Warden needs no exam.");
            Assert.That(await Qualifies(PlayerUser, AtmosphericTechnician), Is.True);
        }

        // Nobody ready has both: the seat is open, and nobody is asked for the exam.
        await Decide((PlayerUser, new[] { ChiefEngineer, Warden }), (other.User, new[] { ChiefEngineer, Warden }));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(ChiefEngineer), Is.True);
            Assert.That(await Locked(other.User, ChiefEngineer), Is.False);
            Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.False);
            Assert.That(Gate.IsOpen(Warden), Is.False);
            Assert.That(await Locked(other.User, Warden), Is.True);
        }

        // With the exam passed the same player puts the seat on points.
        Assert.That(await RunOnServer(() => _exam.AdminPass(PlayerUser, "Engineering", "Test Admin")), Is.True);
        Assert.That(await Qualifies(PlayerUser, ChiefEngineer), Is.True);

        await Decide((PlayerUser, new[] { ChiefEngineer }), (other.User, new[] { ChiefEngineer }));
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.IsOpen(ChiefEngineer), Is.False);
            Assert.That(await Locked(other.User, ChiefEngineer), Is.True);
            Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.False);
        }

        // Which gates ask for the exam.
        await Server.WaitAssertion(() =>
        {
            var exam = Gate.Gates.Where(gate => Gate.NeedsExam(gate)).Select(gate => gate.Job.Id);
            Assert.That(exam, Is.EquivalentTo(new[]
            {
                "Captain", "HeadOfPersonnel", "HeadOfSecurity", "ChiefMedicalOfficer", "ResearchDirector", "ChiefEngineer",
                "Quartermaster", "StationAi",
            }));
        });
    }

    [Test]
    [Description("Owner answer 13: a head whose points drop below the threshold in the middle of a round keeps the job and the rank for that round; the gate only keeps them out of taking it anew.")]
    public async Task DroppingBelowTheThresholdKeepsTheJobThisRound()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var chief = await PlayerAs(ChiefEngineer);
        var captain = await MakeCrew(Captain);
        var engineer = await MakeCrew(StationEngineer);

        await SetPoints(PlayerUser, Engineering, 200);
        await Decide((PlayerUser, new[] { ChiefEngineer }));
        Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.False);

        var (success, message, _) = await Change(captain.Mind, chief, Engineering, -1);
        Assert.That(success, Is.True, message);
        Assert.That(await Standing(PlayerUser, Engineering), Is.EqualTo(199));

        await Server.WaitAssertion(() =>
        {
            Assert.That(Merits.TryGetRank(chief, out var rank), Is.True, "The rank must stay for the round.");
            Assert.That(rank.Seat.Id, Is.EqualTo(ChiefEngineer));
            Assert.That(Merits.CrewJob(chief)?.Id, Is.EqualTo(ChiefEngineer));
        });

        (success, message, _) = await Change(chief, engineer.Mind, Engineering, 1);
        Assert.That(success, Is.True, message);

        Assert.That(await Locked(PlayerUser, ChiefEngineer), Is.True, "Taking the job anew needs the points again.");
    }

    [Test]
    [Description("Before a round has decided, as in the lobby, nothing is locked; the decision is forgotten when the round is cleaned up.")]
    public async Task NothingIsLockedBeforeTheDecision()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);

        await SetPoints(PlayerUser, Engineering, 200);
        await Decide((PlayerUser, new[] { ChiefEngineer }));
        Assert.That(await Locked(other.User, ChiefEngineer), Is.True);

        await Server.WaitPost(() => Gate.Undecide());

        using (Assert.EnterMultipleScope())
        {
            Assert.That(Gate.RoundDecided, Is.False);
            Assert.That(await Locked(other.User, ChiefEngineer), Is.False);
            Assert.That(Gate.OpenJobs(), Is.Empty);
            Assert.That(await Candidates(other.User, ChiefEngineer), Is.EqualTo(new[] { ChiefEngineer }));
        }
    }

    [Test]
    [Description("With the gate or the whole feature switched off nothing is locked.")]
    public async Task GateOffChangesNothing()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);

        await SetPoints(PlayerUser, Engineering, 200);
        await Decide((PlayerUser, new[] { ChiefEngineer }));
        Assert.That(await Candidates(other.User, ChiefEngineer), Is.Empty);

        await OverrideCVar(Side.Server, MeritCVars.Gate, false);
        Assert.That(await Locked(other.User, ChiefEngineer), Is.False);
        Assert.That(await Candidates(other.User, ChiefEngineer), Is.EqualTo(new[] { ChiefEngineer }));

        await OverrideCVar(Side.Server, MeritCVars.Gate, true);
        Assert.That(await Locked(other.User, ChiefEngineer), Is.True);

        await OverrideCVar(Side.Server, MeritCVars.Enabled, false);
        Assert.That(await Locked(other.User, ChiefEngineer), Is.False);
    }

    [Test]
    [Description("An account whose record is not loaded is never locked.")]
    public async Task UnknownUserIsNotLocked()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        await SetPoints(PlayerUser, Engineering, 200);
        await Decide((PlayerUser, new[] { ChiefEngineer }));

        var stranger = new NetUserId(Guid.NewGuid());
        Assert.That(await Locked(stranger, ChiefEngineer), Is.False);
        Assert.That(await Candidates(stranger, ChiefEngineer, Captain), Is.EqualTo(new[] { ChiefEngineer, Captain }));
    }

    [Test]
    public async Task AntagListsAreIgnored()
    {
        await OverrideCVar(Side.Server, MeritCVars.ExamRequired, false);
        var other = await MakeCrew(Passenger);
        await SetPoints(other.User, Engineering, 200);
        await Decide((other.User, new[] { ChiefEngineer }));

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
