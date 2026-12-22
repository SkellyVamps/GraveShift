// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits.Audit;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Access.Components;
using Content.Shared.CartridgeLoader;
using Content.Shared.PDA;
using Content.Shared.CCVar;
using Content.Shared.EntityTable;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.StationEvents.Components;
using Content.Server.Ghost.Roles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestOf(typeof(MeritRulesPrototype))]
public sealed class MeritRulesPrototypeTest : GameTest
{
    private static readonly string[] CommandJobs =
    {
        "ChiefEngineer", "ChiefMedicalOfficer", "ResearchDirector", "HeadOfSecurity", "Quartermaster",
        "HeadOfPersonnel", "Captain",
    };

    private static readonly string[] SeniorJobs = { "Warden", "AtmosphericTechnician", "Chemist", "SalvageSpecialist" };

    private static readonly string[] FailKeys =
    {
        "disabled", "round", "giver", "authority", "target", "scope", "new", "moved", "crew", "reason", "note",
        "amount", "limit", "floor", "reciprocal", "storage",
    };

    /// <summary>
    /// Texts of the limits that were removed. None of them may come back by accident.
    /// </summary>
    private static readonly string[] DeletedKeys =
    {
        "merits-issue-budget", "merits-issue-fail-budget", "merits-issue-fail-repeat", "merits-issue-fail-cap",
        "merits-issue-fail-pair", "merits-issue-fail-pair-demerit",
    };

    private const string LocaleFile = "/Locale/en-US/_GraveShift/merits/merits.ftl";
    private const string GuidebookFile = "/ServerInfo/_GraveShift/Guidebook/Command/ServiceRecord.xml";

    [SidedDependency(Side.Server)] private SharedJobSystem _jobs = default!;
    [SidedDependency(Side.Server)] private SharedRoleSystem _sRoles = default!;
    [SidedDependency(Side.Client)] private SharedRoleSystem _cRoles = default!;
    [SidedDependency(Side.Server)] private IConfigurationManager _sCfg = default!;
    [SidedDependency(Side.Client)] private IConfigurationManager _cCfg = default!;
    [SidedDependency(Side.Server)] private ILocalizationManager _sLoc = default!;
    [SidedDependency(Side.Server)] private IResourceManager _sRes = default!;

    private MeritRulesPrototype Rules => SProtoMan.Index(MeritMath.Rules);

    /// <summary>
    /// A job's own requirements. The field is closed to everything but the role system, which would answer
    /// with the active override instead.
    /// </summary>
    private static HashSet<JobRequirement> OwnRequirements(JobPrototype job)
    {
        var field = typeof(JobPrototype).GetField("Requirements");
        Assert.That(field, Is.Not.Null);
        return (HashSet<JobRequirement>) field!.GetValue(job) ?? new HashSet<JobRequirement>();
    }

    private static bool IsPlaytime(JobRequirement requirement)
    {
        return requirement is DepartmentTimeRequirement or RoleTimeRequirement or OverallPlaytimeRequirement;
    }

    [Test]
    public async Task RulesAreConsistent()
    {
        await Server.WaitAssertion(() =>
        {
            var rules = Rules;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rules.Departments, Is.Not.Empty);
                Assert.That(rules.Departments, Is.Unique);

                foreach (var department in rules.Departments)
                {
                    Assert.That(SProtoMan.HasIndex(department), $"Unknown department {department}");
                }

                var jobs = rules.Heads.Keys
                    .Concat(rules.StationWide)
                    .Concat(rules.Gates.Select(gate => gate.Job))
                    .Concat(rules.Assigners)
                    .Concat(rules.ActionJobs);

                foreach (var job in jobs)
                {
                    Assert.That(SProtoMan.HasIndex(job), $"Unknown job {job}");
                }

                foreach (var (job, departments) in rules.Heads)
                {
                    Assert.That(departments, Is.Not.Empty, $"{job} heads nothing");
                    Assert.That(departments, Is.SubsetOf(rules.Departments), $"{job} heads a department without standing");
                    Assert.That(_jobs.TryGetPrimaryDepartment(job, out var primary), Is.True, $"{job} has no department");
                    Assert.That(departments.Select(d => d.Id), Does.Contain(primary?.ID),
                        $"{job} does not head its own department");
                }

                Assert.That(rules.Gates.Select(gate => gate.Job), Is.Unique);

                foreach (var gate in rules.Gates)
                {
                    Assert.That(gate.Standing, Is.Positive, $"Gate {gate.Job}");

                    if (gate.Department is not { } department)
                        continue;

                    Assert.That(rules.Departments, Does.Contain(department), $"Gate {gate.Job}");
                    Assert.That(_jobs.TryGetPrimaryDepartment(gate.Job, out var primary), Is.True);
                    Assert.That(primary?.ID, Is.EqualTo(department.Id), $"Gate {gate.Job} names a foreign department");
                }

                // Whoever may reassign crew is a station-wide authority, and never a department head only.
                Assert.That(rules.Assigners, Is.Not.Empty);
                Assert.That(rules.Assigners, Is.Unique);
                Assert.That(rules.Assigners, Is.SubsetOf(rules.StationWide));

                Assert.That(rules.MeritReasons, Is.Not.Empty);
                Assert.That(rules.DemeritReasons, Is.Not.Empty);
                Assert.That(rules.MeritReasons.Intersect(rules.DemeritReasons), Is.Empty);
                Assert.That(rules.MeritReasons.Concat(rules.DemeritReasons), Is.Unique);

                Assert.That(rules.AuditDepartments, Is.SubsetOf(rules.Departments));

                foreach (var role in rules.IgnoredAntagRoles)
                {
                    Assert.That(SProtoMan.HasIndex<EntityPrototype>(role), $"Unknown mind role {role}");
                }
            }
        });
    }

    [Test]
    [Description("Pins the owner's answers so that a later edit cannot drift from them unnoticed.")]
    public async Task DefaultsMatchOwnerDecisions()
    {
        using (Assert.EnterMultipleScope())
        {
            Assert.That(MeritCVars.Enabled.DefaultValue, Is.True);
            Assert.That(MeritCVars.Gate.DefaultValue, Is.True);
            Assert.That(MeritCVars.GateMinQualified.DefaultValue, Is.EqualTo(3));
            Assert.That(MeritCVars.ReplaceHours.DefaultValue, Is.True);
            Assert.That(MeritCVars.AntagRule.DefaultValue, Is.EqualTo("none"));
            Assert.That(MeritCVars.MinCrew.DefaultValue, Is.EqualTo(5));
            Assert.That(MeritCVars.MinRoundMinutes.DefaultValue, Is.EqualTo(10));
            Assert.That(MeritCVars.ReciprocalHours.DefaultValue, Is.EqualTo(72));
            Assert.That(MeritCVars.StandingFloor.DefaultValue, Is.EqualTo(-3));
            Assert.That(MeritCVars.DemeritLapseDays.DefaultValue, Is.EqualTo(30));

            // Owner decision: three merit points and three demerit points per giver, per person, per round.
            Assert.That(MeritCVars.PerReceiverMerits.DefaultValue, Is.EqualTo(3));
            Assert.That(MeritCVars.PerReceiverDemerits.DefaultValue, Is.EqualTo(3));

            // The admin alerts sit at three full allowances, so the owner's own example raises none.
            Assert.That(MeritCVars.WatchWindowDays.DefaultValue, Is.EqualTo(7));
            Assert.That(MeritCVars.WatchPairMerits.DefaultValue, Is.EqualTo(9));
            Assert.That(MeritCVars.WatchRoundDemerits.DefaultValue, Is.EqualTo(9));
            Assert.That(MeritCVars.WatchReceiverMerits.DefaultValue, Is.EqualTo(9));
            Assert.That(MeritCVars.WatchRoundMoves.DefaultValue, Is.EqualTo(6));

            // The switches of the questions put to the owner, at the owner's answers of 2026-12-22:
            // Q2 the floor is display only, Q3 the ID card console demotes, Q6 no wait after a move.
            Assert.That(MeritCVars.HardFloor.DefaultValue, Is.False);
            Assert.That(MeritCVars.ConsoleDemotes.DefaultValue, Is.True);
            Assert.That(MeritCVars.MovedInWait.DefaultValue, Is.False);
            Assert.That(MeritCVars.ExamRequired.DefaultValue, Is.True);
            Assert.That(MeritCVars.AuditEnabled.DefaultValue, Is.True);
        }

        // The removed limits are gone as settings too, not left behind as switches.
        await Server.WaitAssertion(() =>
        {
            foreach (var name in new[]
                     {
                         "graveshift.merits.receiver_round_cap", "graveshift.merits.pair_window_days",
                         "graveshift.merits.pair_window_merits", "graveshift.merits.pair_window_demerits",
                     })
            {
                Assert.That(_sCfg.IsCVarRegistered(name), Is.False, name);
            }
        });

        await Server.WaitAssertion(() =>
        {
            var rules = Rules;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rules.StationWide.Select(job => job.Id),
                    Is.EquivalentTo(new[] { "Captain", "HeadOfPersonnel", "StationAi" }));

                // Who gets the Assign department control: each a real job and each station-wide.
                Assert.That(rules.Assigners.Select(job => job.Id),
                    Is.EquivalentTo(new[] { "Captain", "HeadOfPersonnel", "StationAi" }));
                foreach (var assigner in rules.Assigners)
                {
                    Assert.That(SProtoMan.HasIndex(assigner), $"Unknown job {assigner}");
                    Assert.That(rules.StationWide, Does.Contain(assigner), $"{assigner} is not station-wide");
                }

                Assert.That(rules.Gates, Has.Count.EqualTo(11));

                var gates = rules.Gates.ToDictionary(gate => gate.Job.Id);
                var expected = new Dictionary<string, (string Department, int Standing, bool Exam)>
                {
                    ["ChiefEngineer"] = ("Engineering", 5, true),
                    ["ChiefMedicalOfficer"] = ("Medical", 5, true),
                    ["ResearchDirector"] = ("Science", 5, true),
                    ["HeadOfSecurity"] = ("Security", 5, true),
                    ["Quartermaster"] = ("Cargo", 5, true),
                    ["HeadOfPersonnel"] = (null, 8, true),
                    ["Captain"] = (null, 12, true),
                    ["Warden"] = ("Security", 3, false),
                    ["AtmosphericTechnician"] = ("Engineering", 3, false),
                    ["Chemist"] = ("Medical", 3, false),
                    ["SalvageSpecialist"] = ("Cargo", 3, false),
                };

                foreach (var (job, (department, standing, exam)) in expected)
                {
                    Assert.That(gates.TryGetValue(job, out var gate), Is.True, $"No gate for {job}");
                    if (gate == null)
                        continue;

                    Assert.That(gate.Department?.Id, Is.EqualTo(department), job);
                    Assert.That(gate.Standing, Is.EqualTo(standing), job);
                    Assert.That(gate.Exam, Is.EqualTo(exam), job);
                }
            }
        });
    }

    [Test]
    [Description("The department audit's rule, event table, ghost role marker and inspector exist and fit together.")]
    public async Task AuditPrototypesAreConsistent()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;

            Assert.That(SProtoMan.TryIndex<EntityPrototype>(MeritAuditRuleSystem.Rule, out var rule), Is.True,
                "No game rule MeritDepartmentAudit.");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(rule!.TryComp<StationEventComponent>(out var stationEvent, factory), Is.True);
                Assert.That(stationEvent?.MaxOccurrences, Is.EqualTo(1), "At most one audit per round.");

                Assert.That(rule.TryComp<MeritAuditRuleComponent>(out var audit, factory), Is.True);
                Assert.That(SProtoMan.TryIndex<EntityPrototype>(audit?.Spawner.Id ?? string.Empty, out var spawner), Is.True,
                    "The rule's spawner prototype does not exist.");

                Assert.That(spawner?.TryComp<GhostRoleComponent>(out _, factory), Is.True);
                GhostRoleMobSpawnerComponent mobSpawner = null;
                Assert.That(spawner?.TryComp(out mobSpawner, factory), Is.True);
                Assert.That(mobSpawner?.Prototype, Is.Not.Null);
                Assert.That(SProtoMan.HasIndex<EntityPrototype>(mobSpawner?.Prototype?.Id ?? string.Empty), Is.True,
                    "The inspector prototype does not exist.");

                Assert.That(SProtoMan.HasIndex<EntityTablePrototype>("MeritAuditEventsTable"), Is.True);

                // The inspector opens department doors and nothing more. Command access would also work the
                // communications console (announcements, alert level, the evacuation shuttle).
                Assert.That(SProtoMan.TryIndex<EntityPrototype>("MeritInspectorPDA", out var pda), Is.True);
                PdaComponent pdaComp = null;
                Assert.That(pda?.TryComp(out pdaComp, factory), Is.True);
                Assert.That(pdaComp?.IdCard?.Id, Is.EqualTo("MeritInspectorIDCard"));

                Assert.That(SProtoMan.TryIndex<EntityPrototype>("MeritInspectorIDCard", out var card), Is.True);
                AccessComponent access = null;
                Assert.That(card?.TryComp(out access, factory), Is.True);
                Assert.That(access?.Tags.Select(tag => tag.Id),
                    Is.EquivalentTo(new[] { "Maintenance", "Engineering", "Medical", "Research", "Security", "Cargo", "Service" }));
                Assert.That(access?.Groups, Is.Empty);
                Assert.That(access?.Tags.Select(tag => tag.Id), Does.Not.Contain("Command"));

                // Nor does anything else the inspector wears carry access.
                Assert.That(SProtoMan.TryIndex<StartingGearPrototype>("MeritInspectorGear", out var gear), Is.True);
                foreach (var (slot, item) in gear!.Equipment)
                {
                    if (slot == "id")
                        continue;

                    Assert.That(SProtoMan.Index<EntityPrototype>(item).TryComp<AccessComponent>(out _, factory), Is.False,
                        $"{item} carries access.");
                }

                foreach (var key in new[]
                         {
                             "ghost-role-information-merit-inspector-name",
                             "ghost-role-information-merit-inspector-description",
                             "ghost-role-information-merit-inspector-rules", "merits-inspector-job-title",
                             "merits-tab-audit", "merits-audit-commend", "merits-audit-reprimand", "merits-audit-none",
                             "merits-audit-done", "merits-audit-ok-none", "merits-audit-ok-no-head",
                             "merits-audit-fail-not-inspector",
                             "merits-audit-fail-done", "merits-audit-brief-none", "merits-audit-verdict-commended",
                             "merits-audit-verdict-reprimanded", "merits-audit-verdict-none",
                             $"merits-reason-{MeritAuditRuleSystem.CommendedReason}",
                             $"merits-reason-{MeritAuditRuleSystem.ReprimandedReason}",
                             "cmd-merits_audit-desc", "cmd-merits_audit-help", "cmd-merits-audit-running",
                             "cmd-merits-audit-no-round", "cmd-merits-audit-failed", "cmd-merits-audit-hint",
                         })
                {
                    Assert.That(_sLoc.HasString(key), key);
                }

                foreach (var text in new[]
                         {
                             _sLoc.GetString("merits-audit-department", ("department", "x")),
                             _sLoc.GetString("merits-audit-wait", ("minutes", 15)),
                             _sLoc.GetString("merits-audit-ok", ("count", 0)),
                             _sLoc.GetString("merits-audit-ok", ("count", 1)),
                             _sLoc.GetString("merits-audit-ok", ("count", 3)),
                             _sLoc.GetString("merits-audit-fail-early", ("minutes", 15)),
                             _sLoc.GetString("merits-audit-brief", ("department", "x"), ("minutes", 15)),
                             _sLoc.GetString("merits-audit-announce-arrival", ("name", "x"), ("department", "x")),
                             _sLoc.GetString("merits-audit-announce-commended", ("department", "x")),
                             _sLoc.GetString("merits-audit-announce-reprimanded", ("department", "x")),
                             _sLoc.GetString("merits-audit-announce-commended-no-head", ("department", "x")),
                             _sLoc.GetString("merits-audit-announce-reprimanded-no-head", ("department", "x")),
                             _sLoc.GetString("merits-audit-announce-none", ("department", "x")),
                             _sLoc.GetString("merits-audit-roundend", ("department", "x"), ("verdict", "x"), ("count", 0)),
                             _sLoc.GetString("merits-audit-roundend", ("department", "x"), ("verdict", "x"), ("count", 1)),
                             _sLoc.GetString("merits-audit-roundend", ("department", "x"), ("verdict", "x"), ("count", 3)),
                             _sLoc.GetString("merits-audit-roundend-no-head", ("department", "x"), ("verdict", "x")),
                             _sLoc.GetString("merits-history-giver-audit", ("name", "x")),
                             _sLoc.GetString("merits-notice-audit-commended", ("name", "x"), ("department", "x")),
                             _sLoc.GetString("merits-notice-audit-reprimanded", ("name", "x"), ("department", "x")),
                         })
                {
                    Assert.That(text, Does.Not.Contain("{"));
                    Assert.That(text, Does.Not.StartWith("merits-"));
                }
            }
        });
    }

    [Test]
    [Description("The command exam has enough well-formed questions, and each has its text and four different answers.")]
    public async Task ExamIsConsistent()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.TryIndex(MeritMath.Exam, out var exam), Is.True, "No meritExam prototype \"Default\".");

            using (Assert.EnterMultipleScope())
            {
                Assert.That(exam!.Questions, Is.Unique);
                Assert.That(exam.Questions, Has.Count.GreaterThanOrEqualTo(exam.QuestionsPerAttempt));
                Assert.That(exam.QuestionsPerAttempt, Is.Positive);
                Assert.That(exam.PassMark, Is.InRange(1, exam.QuestionsPerAttempt));

                // Owner-facing numbers of the design: ten questions, eight to pass.
                Assert.That(exam.QuestionsPerAttempt, Is.EqualTo(10));
                Assert.That(exam.PassMark, Is.EqualTo(8));

                foreach (var id in exam.Questions)
                {
                    Assert.That(_sLoc.HasString($"merits-exam-q-{id}"), $"merits-exam-q-{id}");

                    var answers = new List<string>();
                    for (var answer = 1; answer <= MeritExamPrototype.Answers; answer++)
                    {
                        var key = $"merits-exam-q-{id}-a{answer}";
                        Assert.That(_sLoc.HasString(key), key);
                        answers.Add(_sLoc.GetString(key));
                    }

                    Assert.That(answers, Is.Unique, $"The answers of {id} are not all different.");
                }

                foreach (var key in new[]
                         {
                             "merits-tab-exam", "merits-exam-status-passed", "merits-exam-status-need",
                             "merits-exam-status-optional", "merits-exam-start", "merits-exam-submit",
                             "merits-exam-fail-loading", "merits-exam-fail-passed", "merits-exam-fail-incomplete",
                             "merits-exam-fail-storage", "merits-lock-exam", "merits-gate-exam-passed",
                             "merits-gate-exam-missing", "merits-reason-ExamPassed", "merits-reason-ExamFailed",
                             "cmd-merits_exam-desc", "cmd-merits_exam-help", "cmd-merits-exam-bad-action",
                             "cmd-merits-exam-passed", "cmd-merits-exam-already",
                         })
                {
                    Assert.That(_sLoc.HasString(key), key);
                }

                foreach (var text in new[]
                         {
                             _sLoc.GetString("merits-exam-intro", ("questions", 10), ("pass", 8)),
                             _sLoc.GetString("merits-exam-status-wait", ("minutes", 30)),
                             _sLoc.GetString("merits-exam-fail-wait", ("minutes", 30)),
                             _sLoc.GetString("merits-exam-passed", ("score", 9), ("total", 10)),
                             _sLoc.GetString("merits-exam-failed", ("score", 3), ("total", 10), ("minutes", 30)),
                             _sLoc.GetString("merits-exam-failed-now", ("score", 3), ("total", 10)),
                             _sLoc.GetString("merits-history-row-exam", ("date", "2026-12-22"), ("reason", "x"), ("score", "8/10")),
                             _sLoc.GetString("cmd-merits-exam-reset", ("count", 2)),
                         })
                {
                    Assert.That(text, Does.Not.Contain("{"));
                    Assert.That(text, Does.Not.StartWith("merits-").And.Not.StartWith("cmd-"));
                }
            }
        });
    }

    [Test]
    [Description("Owner decision: the command jobs need merits only, so the override that drops their hours is on by default.")]
    public async Task HoursOverrideIsShippedDefault()
    {
        await RunTicksSync(5);

        Assert.That(_sCfg.GetCVar(CCVars.GameRoleTimerOverride), Is.EqualTo(MeritMath.HoursOverrideId));
        Assert.That(_cCfg.GetCVar(CCVars.GameRoleTimerOverride), Is.EqualTo(MeritMath.HoursOverrideId));

        await Server.WaitAssertion(() => CheckRequirements(_sRoles, SProtoMan, "server"));
        await Client.WaitAssertion(() => CheckRequirements(_cRoles, CProtoMan, "client"));
    }

    private static void CheckRequirements(SharedRoleSystem roles, IPrototypeManager prototypes, string side)
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var id in CommandJobs)
            {
                var job = prototypes.Index<JobPrototype>(id);
                var requirements = roles.GetRoleRequirements(job);
                Assert.That(requirements, Is.Not.Null, $"{id} on the {side}");
                Assert.That(requirements!.Any(IsPlaytime), Is.False, $"{id} still needs playtime on the {side}");
                Assert.That(OwnRequirements(job).Any(IsPlaytime), Is.True, $"{id} is expected to need playtime by itself");
            }

            foreach (var id in SeniorJobs)
            {
                var job = prototypes.Index<JobPrototype>(id);
                Assert.That(roles.GetRoleRequirements(job) ?? new HashSet<JobRequirement>(),
                    Is.EquivalentTo(OwnRequirements(job)),
                    $"{id} on the {side}");
            }
        }
    }

    [Test]
    public async Task LocaleIsComplete()
    {
        await Server.WaitAssertion(() =>
        {
            var rules = Rules;

            using (Assert.EnterMultipleScope())
            {
                foreach (var reason in rules.MeritReasons.Concat(rules.DemeritReasons).Append("AdminGrant"))
                {
                    Assert.That(_sLoc.HasString($"merits-reason-{reason}"), $"merits-reason-{reason}");
                }

                foreach (var key in FailKeys)
                {
                    Assert.That(_sLoc.HasString($"merits-issue-fail-{key}"), $"merits-issue-fail-{key}");
                }

                foreach (var key in DeletedKeys)
                {
                    Assert.That(_sLoc.HasString(key), Is.False, $"{key} belongs to a limit that was removed");
                }

                // No text a player reads speaks of a budget any more.
                foreach (var file in new[] { LocaleFile, GuidebookFile })
                {
                    var text = _sRes.ContentFileReadAllText(file);
                    Assert.That(text, Is.Not.Empty, file);
                    Assert.That(text, Does.Not.Contain("budget").IgnoreCase, file);
                }

                // The owner's answers of 2026-12-22 as players read them: no wait after a move, and a head
                // demoted at the ID card console loses these rights until the card is written back.
                var guide = _sRes.ContentFileReadAllText(GuidebookFile);
                Assert.That(guide, Does.Not.Contain("ten minutes").IgnoreCase.And.Not.Contain("waits"));
                Assert.That(guide, Does.Contain("as soon as you are moved"));
                Assert.That(guide, Does.Contain("## Demotion").And.Contain("written back to the job they joined as"));

                foreach (var key in new[]
                         {
                             "merits-lobby-button", "merits-lobby-button-tooltip",
                             "merits-program-name", "merits-window-title", "merits-tab-record", "merits-tab-issue",
                             "merits-standing-heading", "merits-history-heading", "merits-history-empty",
                             "merits-gates-heading", "merits-gate-open", "merits-issue-ok", "merits-issue-confirm",
                             "merits-issue-merit", "merits-issue-demerit", "merits-issue-reason", "merits-issue-note",
                             "merits-issue-note-required", "merits-issue-roster-empty", "merits-state-pending",
                             "merits-state-filed", "merits-state-struck", "merits-state-voided", "merits-state-lapsed",
                             "merits-history-giver-admin", "cmd-merits-desc", "cmd-merits-help",
                             "cmd-merits_show-desc", "cmd-merits_grant-desc", "cmd-merits_void-desc",
                             "cmd-merits_stats-desc",
                             // Limits per person, records of others, reassignment.
                             "merits-word-merits", "merits-word-demerits", "merits-issue-amount",
                             "merits-issue-fail-moved", "merits-view-loading", "merits-view-fail", "merits-view-exam-passed",
                             "merits-view-unavailable", "merits-assign-heading", "merits-assign-confirm",
                             "merits-assign-fail", "merits-assign-fail-head", "merits-assign-fail-same",
                             "merits-assign-fail-busy", "cmd-merits_given-desc", "cmd-merits_given-help",
                             "cmd-merits_pairs-desc", "cmd-merits_pairs-help", "cmd-merits-pairs-none",
                             // Demotion at the ID card console.
                             "merits-demote-notice", "merits-demote-restored", "merits-issue-fail-authority",
                         })
                {
                    Assert.That(_sLoc.HasString(key), key);
                }

                Assert.That(_sLoc.GetString("merits-tab-issue"), Is.EqualTo("Crew records"));

                // The texts with values: every value is used and none is left as a placeholder.
                var filled = new Dictionary<string, string>
                {
                    ["merits-issue-ok"] = _sLoc.GetString("merits-issue-ok", ("given", 2), ("limit", 3), ("kind", "merits")),
                    ["merits-issue-fail-limit"] = _sLoc.GetString("merits-issue-fail-limit", ("given", 2), ("limit", 3), ("left", 1)),
                    ["merits-issue-fail-amount"] = _sLoc.GetString("merits-issue-fail-amount", ("limit", 3)),
                    ["merits-issue-fail-floor"] = _sLoc.GetString("merits-issue-fail-floor", ("department", "Dept")),
                    ["merits-issue-limit"] = _sLoc.GetString("merits-issue-limit", ("merits", 3), ("demerits", 4)),
                    ["merits-issue-given"] = _sLoc.GetString("merits-issue-given",
                        ("merits", 1), ("meritLimit", 3), ("demerits", 2), ("demeritLimit", 4)),
                    ["merits-issue-full"] = _sLoc.GetString("merits-issue-full", ("limit", 3), ("kind", "merits")),
                    ["merits-issue-off"] = _sLoc.GetString("merits-issue-off", ("kind", "merits")),
                    ["merits-issue-roster-row-given"] = _sLoc.GetString("merits-issue-roster-row-given",
                        ("name", "Name"), ("job", "Job"), ("department", "Dept"), ("merits", 2), ("demerits", 1)),
                    ["merits-issue-roster-moved"] = _sLoc.GetString("merits-issue-roster-moved", ("home", "Home")),
                    ["merits-roundend-line"] = _sLoc.GetString("merits-roundend-line",
                        ("receiver", "Name"), ("department", "Dept"), ("reason", "Reason"), ("amount", 3), ("job", "Job")),
                    ["merits-view-heading"] = _sLoc.GetString("merits-view-heading", ("name", "Name")),
                    ["merits-view-department"] = _sLoc.GetString("merits-view-department", ("department", "Dept")),
                    ["merits-view-department-moved"] = _sLoc.GetString("merits-view-department-moved",
                        ("department", "Dept"), ("home", "Home")),
                    ["merits-view-partial"] = _sLoc.GetString("merits-view-partial", ("departments", "Dept")),
                    ["merits-record-department"] = _sLoc.GetString("merits-record-department", ("department", "Dept")),
                    ["merits-record-department-moved"] = _sLoc.GetString("merits-record-department-moved",
                        ("department", "Dept"), ("home", "Home")),
                    ["merits-assign-back"] = _sLoc.GetString("merits-assign-back", ("home", "Home")),
                    ["merits-assign-ok"] = _sLoc.GetString("merits-assign-ok", ("name", "Name"), ("department", "Dept")),
                    ["merits-assign-notice-app"] = _sLoc.GetString("merits-assign-notice-app",
                        ("job", "Job"), ("name", "Name"), ("department", "Dept")),
                    ["merits-assign-notice-console"] = _sLoc.GetString("merits-assign-notice-console", ("department", "Dept")),
                    ["merits-assign-notice-head"] = _sLoc.GetString("merits-assign-notice-head",
                        ("name", "Name"), ("old", "Home"), ("new", "Dept"), ("by", string.Empty)),
                    ["merits-assign-by"] = _sLoc.GetString("merits-assign-by", ("job", "Job"), ("name", "Name")),
                    ["merits-demote-notice"] = _sLoc.GetString("merits-demote-notice", ("job", "Job"), ("assigner", "false")),
                    ["merits-demote-restored"] = _sLoc.GetString("merits-demote-restored", ("job", "Job"), ("assigner", "false")),
                    ["merits-demote-notice-assigner"] = _sLoc.GetString("merits-demote-notice", ("job", "Job"), ("assigner", "true")),
                    ["merits-demote-restored-assigner"] = _sLoc.GetString("merits-demote-restored", ("job", "Job"), ("assigner", "true")),
                    ["cmd-merits-show-sum"] = _sLoc.GetString("cmd-merits-show-sum", ("department", "Dept"), ("standing", -3), ("sum", -9)),
                    ["cmd-merits-stats-round"] = _sLoc.GetString("cmd-merits-stats-round",
                        ("entries", 1), ("merits", 2), ("demerits", 3), ("givers", 4), ("moves", 5)),
                    ["cmd-merits-stats-views"] = _sLoc.GetString("cmd-merits-stats-views", ("views", 6), ("viewers", 7)),
                    ["cmd-merits-stats-giver"] = _sLoc.GetString("cmd-merits-stats-giver",
                        ("player", "Name"), ("job", "Job"), ("merits", 2), ("demerits", 3), ("people", 4)),
                    ["cmd-merits-given-entry"] = _sLoc.GetString("cmd-merits-given-entry",
                        ("id", 1), ("date", "2026-12-22"), ("department", "Dept"), ("amount", "+3"), ("reason", "Reason"),
                        ("state", "Filed"), ("receiver", "Name"), ("receiverId", "id"), ("note", "note")),
                    ["cmd-merits-given-total"] = _sLoc.GetString("cmd-merits-given-total",
                        ("receiver", "Name"), ("receiverId", "id"), ("merits", 2), ("demerits", 3)),
                    ["cmd-merits-pairs-row"] = _sLoc.GetString("cmd-merits-pairs-row", ("giver", "Name"), ("receiver", "Other"), ("sum", 6)),
                };

                foreach (var (key, text) in filled)
                {
                    Assert.That(text, Does.Not.Contain("{"), key);
                    Assert.That(text, Does.Not.StartWith("merits-").And.Not.StartWith("cmd-"), key);
                }

                Assert.That(filled["merits-issue-ok"], Does.Contain("2 of 3 merits"));
                Assert.That(filled["merits-issue-fail-limit"], Does.Contain("2 of 3").And.Contain("1 left"));
                Assert.That(filled["merits-roundend-line"], Does.Contain("Reason +3"));
                Assert.That(filled["merits-assign-notice-console"], Does.Not.Contain("Name"));
                Assert.That(filled["merits-assign-by"], Does.StartWith(" by "));
                Assert.That(filled["merits-demote-notice"], Does.Contain("written back to Job"));
                Assert.That(filled["merits-demote-restored"], Does.Contain("written back to Job"));

                // The two lines name the same rights, and assigning only to a job that could assign.
                Assert.That(filled["merits-demote-notice"],
                    Does.EndWith("you cannot record service record entries or open crew records."));
                Assert.That(filled["merits-demote-restored"],
                    Does.EndWith("You can record service record entries and open crew records again."));
                Assert.That(filled["merits-demote-notice-assigner"],
                    Does.Contain("written back to Job").And.EndWith("you cannot record service record entries, open crew records or assign departments."));
                Assert.That(filled["merits-demote-restored-assigner"],
                    Does.Contain("written back to Job").And.EndWith("You can record service record entries, open crew records and assign departments again."));
                Assert.That(filled["merits-assign-notice-head"], Does.EndWith("to Dept."));

                // Both plural forms of the notices.
                foreach (var (key, one, many) in new[]
                         {
                             ("merits-notice-merit", "a MERIT", "3 MERITS"),
                             ("merits-notice-demerit", "a DEMERIT", "3 DEMERITS"),
                         })
                {
                    var single = _sLoc.GetString(key,
                        ("job", "Job"), ("name", "Name"), ("count", 1), ("department", "Dept"), ("reason", "Reason"));
                    var several = _sLoc.GetString(key,
                        ("job", "Job"), ("name", "Name"), ("count", 3), ("department", "Dept"), ("reason", "Reason"));

                    Assert.That(single, Does.Contain($"recorded {one} for you in Dept: Reason."), key);
                    Assert.That(several, Does.Contain($"recorded {many} for you in Dept: Reason."), key);
                    Assert.That(single + several, Does.Not.Contain("{"), key);
                }

                var department = _sLoc.GetString("merits-lock-department",
                    ("need", 5),
                    ("have", 2),
                    ("department", "Engineering"));
                Assert.That(department, Does.Contain("5").And.Contain("2").And.Contain("Engineering"));
                Assert.That(department, Does.Not.Contain("{"));

                var total = _sLoc.GetString("merits-lock-total", ("need", 12), ("have", 7));
                Assert.That(total, Does.Contain("12").And.Contain("7"));
                Assert.That(total, Does.Not.Contain("{"));

                var round = _sLoc.GetString("merits-issue-fail-round", ("minutes", 10));
                Assert.That(round, Does.Contain("10"));
                Assert.That(round, Does.Not.Contain("{"));
            }
        });
    }

    [Test]
    [Description("The override drops playtime only: every other requirement of a command job is carried over.")]
    public async Task OverrideKeepsNonPlaytimeRequirements()
    {
        await Server.WaitAssertion(() =>
        {
            var overrides = SProtoMan.Index<JobRequirementOverridePrototype>(MeritMath.HoursOverrideId);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(overrides.Jobs.Keys.Select(job => job.Id), Is.EquivalentTo(CommandJobs));
                Assert.That(overrides.Antags, Is.Empty);

                foreach (var (id, replaced) in overrides.Jobs)
                {
                    Assert.That(replaced.Any(IsPlaytime), Is.False, $"{id} keeps a playtime requirement");

                    // The job's own set, not GetRoleRequirements: the override is active and would be returned.
                    var own = OwnRequirements(SProtoMan.Index(id));
                    var kept = own.Where(requirement => !IsPlaytime(requirement)).ToList();

                    Assert.That(replaced, Has.Count.EqualTo(kept.Count), $"{id}: wrong number of requirements");

                    foreach (var requirement in kept)
                    {
                        Assert.That(replaced.Count(other => other.GetType() == requirement.GetType()),
                            Is.EqualTo(kept.Count(other => other.GetType() == requirement.GetType())),
                            $"{id} lost its {requirement.GetType().Name}");
                        Assert.That(replaced.Where(other => other.GetType() == requirement.GetType())
                                .All(other => other.Inverted == requirement.Inverted),
                            $"{id}: {requirement.GetType().Name} changed direction");
                    }
                }
            }
        });
    }

    [Test]
    public async Task CartridgeAndActionSpawn()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.TryIndex<EntityPrototype>("MeritRecordCartridge", out var cartridge), Is.True);
            Assert.That(cartridge!.Components, Does.ContainKey("Cartridge"));
            Assert.That(SProtoMan.HasIndex<EntityPrototype>("ActionMeritsOpenRecord"), Is.True);

            var spawned = SSpawn("MeritRecordCartridge");
            var action = SSpawn("ActionMeritsOpenRecord");
            Assert.That(SEntMan.HasComponent<CartridgeComponent>(spawned));
            SEntMan.DeleteEntity(spawned);
            SEntMan.DeleteEntity(action);
        });
    }
}
