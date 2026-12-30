// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Merits;
using Content.Server.Antag;
using Content.Server.Station.Systems;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Mind;
using Content.Shared.Players;
using Content.Shared.Roles.Jobs;
using Robust.Shared.GameObjects;
using Robust.Shared.Player;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// Shared setup of the crew skill tests: the running round of the service record tests, and crew that joins it
/// the way real players do, so that the jobs bring their skills.
/// </summary>
public abstract class CrewSkillGameTest : MeritGameTest
{
    protected const string Marksmanship = "Marksmanship";
    protected const string Helm = "Helm";
    protected const string Wirecraft = "Wirecraft";
    protected const string StationSystems = "StationSystems";
    protected const string Compounding = "Compounding";
    protected const string ScalpelWork = "ScalpelWork";
    protected const string LabWork = "LabWork";
    protected const string PatientCare = "PatientCare";
    protected const string PanelTime = "PanelTime";

    protected const string Chemist = "Chemist";
    protected const string Janitor = "Janitor";

    [SidedDependency(Side.Server)] protected CrewSkillsSystem Skills = default!;
    [SidedDependency(Side.Server)] protected ServerAntagSelectionSystem Antag = default!;

    /// <summary>
    /// Adds a connected player who joins the running round in a job, through the game's own spawning.
    /// </summary>
    protected async Task<(ICommonSession Session, EntityUid Mind)> Join(string job)
    {
        var session = await Server.AddDummySession();
        await RunTicksSync(5);
        return (session, await JoinAs(session, job));
    }

    /// <summary>
    /// Has a player join the running round as a new character in a job.
    /// </summary>
    protected async Task<EntityUid> JoinAs(ICommonSession session, string job)
    {
        await Server.WaitAssertion(() =>
        {
            var station = SEntMan.System<ServerStationSystem>().GetStations().First();
            Ticker.MakeJoinGame(session, station, job);
        });
        await RunTicksSync(5);

        var mind = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            mind = session.GetMind()!.Value;
            Assert.That(SEntMan.System<SharedJobSystem>().MindTryGetJobId(mind, out var held), Is.True);
            Assert.That(held?.Id, Is.EqualTo(job), "The player did not join in the job.");
        });
        return mind;
    }

    /// <summary>
    /// A player in a job, in a human body beside the test client. The species of a test player is random, and some
    /// are hurt by the air.
    /// </summary>
    protected async Task<(EntityUid Mind, EntityUid Body)> Person(string job, bool traitor = false)
    {
        var (session, mind) = await Join(job);
        if (traitor)
        {
            await Server.WaitPost(() => Antag.ForceMakeAntag<TraitorRuleComponent>(session, "Traitor"));
            await RunTicksSync(5);
        }

        var body = EntityUid.Invalid;
        await Server.WaitAssertion(() =>
        {
            body = SpawnBody(Human);
            Minds.TransferTo(mind, body);
            Assert.That(session.AttachedEntity, Is.EqualTo(body));
            Assert.That(SEntMan.HasComponent<CrewSkillsComponent>(body), Is.True);
        });
        await RunTicksSync(2);
        return (mind, body);
    }

    /// <summary>
    /// Moves a mind to another job as the crew ledger does.
    /// </summary>
    protected void MoveJob(EntityUid mind, string from, string to)
    {
        var moved = new MeritJobMovedEvent(mind, from, to);
        SEntMan.EventBus.RaiseEvent(EventSource.Local, ref moved);
    }

    /// <summary>
    /// The skill numbers on the body of a mind, null when it has none. Must run on the server thread.
    /// </summary>
    protected CrewSkillsComponent NumbersOf(EntityUid mind)
    {
        return SEntMan.GetComponentOrNull<CrewSkillsComponent>(Body(mind));
    }

    protected async Task<CrewSkillLevel?> Visible(EntityUid mind, string skill)
    {
        CrewSkillLevel? level = null;
        await Server.WaitPost(() => level = Skills.GetVisibleLevel(mind, skill));
        return level;
    }

    protected async Task<CrewSkillLevel?> Effective(EntityUid mind, string skill)
    {
        CrewSkillLevel? level = null;
        await Server.WaitPost(() => level = Skills.GetEffectiveLevel(mind, skill));
        return level;
    }

    /// <summary>
    /// The finished number of an effect for the character of a mind.
    /// </summary>
    protected async Task<float> Factor(EntityUid mind, string effect)
    {
        var factor = 0f;
        await Server.WaitPost(() => factor = Skills.GetFactor(Body(mind), effect));
        return factor;
    }

    /// <summary>
    /// The state of a penalty of a character, None when it has nothing to lift.
    /// </summary>
    protected async Task<CrewSkillPenalty> Penalty(EntityUid mind, string skill)
    {
        var penalty = CrewSkillPenalty.None;
        await Server.WaitAssertion(() =>
        {
            var numbers = NumbersOf(mind);
            Assert.That(numbers, Is.Not.Null, "The character has no skill numbers.");
            penalty = numbers.Penalties.GetValueOrDefault(skill);
        });
        return penalty;
    }

    /// <summary>
    /// Has the server look at the living crew, as it does every minute.
    /// </summary>
    protected async Task Look(bool atOnce = false)
    {
        await Server.WaitPost(() => Skills.CheckCrew(atOnce));
        await RunTicksSync(1);
    }

    /// <summary>
    /// Switches the rule for small crews off, so that penalties apply on a nearly empty station.
    /// </summary>
    protected Task IgnoreSmallCrew()
    {
        return OverrideCVar(Side.Server, CrewSkillCVars.SmallCrew, 0);
    }

    /// <summary>
    /// A new body of an entity prototype beside the test client. Must run on the server thread.
    /// </summary>
    protected EntityUid SpawnBody(string prototype)
    {
        return SSpawnAtPosition(prototype, SEntMan.GetComponent<TransformComponent>(ServerSession!.AttachedEntity!.Value).Coordinates);
    }

    protected MindComponent MindOf(EntityUid mind)
    {
        return SEntMan.GetComponent<MindComponent>(mind);
    }
}
