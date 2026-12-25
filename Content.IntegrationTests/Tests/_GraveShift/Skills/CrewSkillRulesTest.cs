// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Skills;
using Content.Goobstation.Shared._GraveShift.Skills;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Damage.Systems;
using Content.Shared.Mobs;
using Content.Shared.Players;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Skills;

/// <summary>
/// When penalties are off (quiet rounds, no specialist, settings), and what a job move lends.
/// </summary>
[TestOf(typeof(CrewSkillsSystem))]
public sealed class CrewSkillRulesTest : CrewSkillGameTest
{
    private async Task<int> CountCrew()
    {
        var count = 0;
        await Server.WaitPost(() => count = Skills.LookAtCrew().Count);
        return count;
    }

    [Test]
    [Description("No penalties with 15 living crew, penalties with 16. A cyborg, a visitor and a dead crew member do not count.")]
    public async Task QuietRoundAtFifteen()
    {
        // The test client joins as crew first, so that every living crew member of the round is known.
        await JoinAs(ServerSession!, Passenger);
        var (_, engineer) = await Join(StationEngineer);
        var (_, passenger) = await Join(Passenger);
        await Join(Borg);
        await Join("Visitor");
        Assert.That(await CountCrew(), Is.EqualTo(3));

        var extra = await Server.AddDummySessions(12);
        await RunTicksSync(5);
        foreach (var session in extra)
        {
            await JoinAs(session, Passenger);
        }

        Assert.That(await CountCrew(), Is.EqualTo(15));
        await Look(true);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.QuietRound));
        Assert.That(await Factor(passenger, PanelTime), Is.EqualTo(1f));
        Assert.That(await Factor(engineer, PanelTime), Is.EqualTo(0.8f).Within(0.0001f), "The quiet round took a bonus away.");

        var (_, last) = await Join(Passenger);
        Assert.That(await CountCrew(), Is.EqualTo(16));

        // One look is not enough.
        await Look();
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.QuietRound));
        await Look();
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.Applies));
        Assert.That(await Factor(passenger, PanelTime), Is.EqualTo(1.25f).Within(0.0001f));

        // A death that is over by the next look changes nothing.
        var body = EntityUid.Invalid;
        await Server.WaitPost(() => body = Body(last));
        await KillBody(body);
        Assert.That(await CountCrew(), Is.EqualTo(15));
        await Look();
        await Server.WaitPost(() => MobStates.ChangeMobState(body, MobState.Alive));
        await Look();
        await KillBody(body);
        await Look();
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.Applies));
        await Look();
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.QuietRound));
    }

    [Test]
    [Description("The server looks by itself every minute.")]
    public async Task LooksEveryMinute()
    {
        await JoinAs(ServerSession!, Passenger);
        await Look(true);
        var (_, passenger) = await Join(Passenger);
        await IgnoreSmallCrew();
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.NoSpecialist));
        var (_, engineer) = await Join(StationEngineer);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.NoSpecialist));

        // Now and then something the random characters bring along explodes within these two minutes. Dead crew do not count.
        await Server.WaitPost(() =>
        {
            foreach (var mind in new[] { passenger, engineer })
            {
                SEntMan.System<SharedGodmodeSystem>().EnableGodmode(Body(mind));
            }
        });

        await RunSeconds((float) CrewSkillsSystem.CrewCheckInterval.TotalSeconds * 2 + 1);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.Applies));
    }

    [Test]
    [Description("A skill has no penalty while nobody alive on the crew is trained in it. Borrowed levels and other skills do not help.")]
    public async Task NoSpecialistNoPenalty()
    {
        await IgnoreSmallCrew();
        await JoinAs(ServerSession!, Passenger);
        var (_, passenger) = await Join(Passenger);
        await Look(true);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.NoSpecialist));

        // Familiar only.
        await Join("Reporter");
        await Look(true);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.NoSpecialist));

        var (_, engineer) = await Join(StationEngineer);
        await Look(true);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.Applies));
        Assert.That(await Penalty(passenger, LabWork), Is.EqualTo(CrewSkillPenalty.NoSpecialist));

        // Surgery costs an untrained person nothing extra, so there is nothing to lift or to report.
        Assert.That(await Penalty(passenger, ScalpelWork), Is.EqualTo(CrewSkillPenalty.None));

        await KillCrew(engineer);
        await Look(true);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.NoSpecialist));

        await OverrideCVar(Side.Server, CrewSkillCVars.NeedSpecialist, false);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.Applies));
    }

    [Test]
    [Description("The master switch, the strength and the penalty setting take effect at once.")]
    public async Task SettingsTakeEffectAtOnce()
    {
        await IgnoreSmallCrew();
        var (_, engineer) = await Join(StationEngineer);
        var (_, passenger) = await Join(Passenger);
        await Look(true);
        Assert.That(await Factor(passenger, PanelTime), Is.EqualTo(1.25f).Within(0.0001f));

        await OverrideCVar(Side.Server, CrewSkillCVars.Strength, 0.5f);
        Assert.That(await Factor(passenger, PanelTime), Is.EqualTo(1.125f).Within(0.0001f));
        Assert.That(await Factor(engineer, PanelTime), Is.EqualTo(0.9f).Within(0.0001f));

        await OverrideCVar(Side.Server, CrewSkillCVars.Strength, 0f);
        Assert.That(await Factor(passenger, PanelTime), Is.EqualTo(1f));
        Assert.That(await Factor(engineer, PanelTime), Is.EqualTo(1f));

        await OverrideCVar(Side.Server, CrewSkillCVars.Strength, 1f);
        await OverrideCVar(Side.Server, CrewSkillCVars.Penalties, false);
        Assert.That(await Penalty(passenger, Wirecraft), Is.EqualTo(CrewSkillPenalty.SwitchedOff));
        Assert.That(await Factor(passenger, PanelTime), Is.EqualTo(1f));
        Assert.That(await Factor(engineer, PanelTime), Is.EqualTo(0.8f).Within(0.0001f));

        await OverrideCVar(Side.Server, CrewSkillCVars.Enabled, false);
        await Server.WaitAssertion(() =>
        {
            Assert.That(NumbersOf(engineer), Is.Null);
            Assert.That(Skills.GetFactor(Body(engineer), PanelTime), Is.EqualTo(1f));
        });

        // Someone who joins while it is off has their skills when it is switched on.
        var (_, late) = await Join(Chemist);
        await Server.WaitAssertion(() => Assert.That(NumbersOf(late), Is.Null));
        await OverrideCVar(Side.Server, CrewSkillCVars.Enabled, true);
        Assert.That(await Factor(late, "HandMixTime"), Is.EqualTo(0.7f).Within(0.0001f));
        Assert.That(await Factor(engineer, PanelTime), Is.EqualTo(0.8f).Within(0.0001f));
    }

    [Test]
    [Description("A move with the crew ledger lends the new job's skills at Familiar. A chain of three jobs leaves only the last one's, moving back leaves none, and own levels stay.")]
    public async Task JobMovesLendSkills()
    {
        await OpenIssuing();
        await JoinAs(ServerSession!, Captain);
        var (_, mind) = await Join(Janitor);
        var token = await Token(mind);

        await MoveTo(Chemist);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Familiar), "Only Familiar, even where the job is Expert.");
            Assert.That(await Visible(mind, ScalpelWork), Is.EqualTo(CrewSkillLevel.Familiar));
            Assert.That(await Visible(mind, "Workmanship"), Is.EqualTo(CrewSkillLevel.Skilled), "The own skill is gone.");
            Assert.That(await Factor(mind, "SurgerySpeed"), Is.EqualTo(1.25f).Within(0.0001f));
        }

        await MoveTo(StationEngineer);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Unfamiliar), "The last job's skills were kept.");
            Assert.That(await Visible(mind, Wirecraft), Is.EqualTo(CrewSkillLevel.Familiar));
            Assert.That(await Visible(mind, StationSystems), Is.EqualTo(CrewSkillLevel.Familiar));
        }

        // A level of one's own is not touched by moves.
        await Server.WaitPost(() => Skills.AdminSetLevel(mind, Helm, CrewSkillLevel.Skilled, "Test"));

        await MoveTo(Scientist);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Visible(mind, StationSystems), Is.EqualTo(CrewSkillLevel.Unfamiliar));
            Assert.That(await Visible(mind, LabWork), Is.EqualTo(CrewSkillLevel.Familiar));
            Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Skilled));
        }

        // A borrowed level makes no specialist.
        await Server.WaitAssertion(() => Assert.That(Skills.LookAtCrew().Trained.Select(skill => skill.Id), Does.Not.Contain(LabWork)));

        await MoveTo(Janitor);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(await Visible(mind, LabWork), Is.EqualTo(CrewSkillLevel.Unfamiliar), "Moving back left something.");
            Assert.That(await Visible(mind, Compounding), Is.EqualTo(CrewSkillLevel.Unfamiliar));
            Assert.That(await Visible(mind, Helm), Is.EqualTo(CrewSkillLevel.Skilled));
        }

        return;

        async Task MoveTo(string job)
        {
            var (success, message) = await Move(ServerSession!, token, job);
            Assert.That(success, Is.True, message);
            Assert.That(await JobOf(mind), Is.EqualTo(job));
        }
    }

    [Test]
    [Description("A job written to someone's card at the ID card console lends the job's skills as the ledger does, and writing the old job back takes them away.")]
    public async Task ConsoleMovesLendSkills()
    {
        await OpenIssuing();
        await JoinAs(ServerSession!, Captain);
        var (_, mind) = await Join(Janitor);
        var card = await Card(mind);

        await WriteJob(card, Janitor, MedicalDoctor);
        Assert.That(await JobOf(mind), Is.EqualTo(MedicalDoctor));
        Assert.That(await Visible(mind, ScalpelWork), Is.EqualTo(CrewSkillLevel.Familiar));

        await WriteJob(card, MedicalDoctor, Janitor);
        Assert.That(await JobOf(mind), Is.EqualTo(Janitor));
        Assert.That(await Visible(mind, ScalpelWork), Is.EqualTo(CrewSkillLevel.Unfamiliar));
    }
}
