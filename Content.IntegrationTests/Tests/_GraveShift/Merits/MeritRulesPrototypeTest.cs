// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Content.Goobstation.Server._GraveShift.Merits.Audit;
using Content.Goobstation.Shared._GraveShift.Merits;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Access.Components;
using Content.Shared.CartridgeLoader;
using Content.Shared.PDA;
using Content.Shared.EntityTable;
using Content.Shared.Ghost.Roles.Components;
using Content.Shared.Maps;
using Content.Shared.Roles;
using Content.Shared.Roles.Jobs;
using Content.Shared.Station.Components;
using Content.Shared.StationEvents.Components;
using Content.Server.Ghost.Roles.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Configuration;
using Robust.Shared.ContentPack;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Merits;

[TestOf(typeof(MeritRulesPrototype))]
public sealed class MeritRulesPrototypeTest : GameTest
{
    /// <summary>
    /// Owner decision: the jobs anyone may take, without points and without playtime.
    /// </summary>
    private static readonly string[] OpenJobs =
    {
        "Passenger",
        // Assistants
        "SecurityCadet", "MedicalIntern", "ResearchAssistant", "TechnicalAssistant",
        // Cargo
        "CargoTechnician", "ShaftMiner",
        // Service
        "Bartender", "Botanist", "Chaplain", "Chef", "Clown", "Janitor", "Lawyer", "Librarian", "Mime", "Musician",
        "ServiceWorker",
        // Jobs of single stations
        "Psychologist", "Reporter", "TramDriver", "RadioHost",
    };

    /// <summary>
    /// What the jobs still ask for besides points.
    /// </summary>
    private static readonly string[] NoFelinidJobs =
    {
        "Captain", "HeadOfPersonnel", "HeadOfSecurity", "ChiefEngineer", "ChiefMedicalOfficer", "ResearchDirector",
        "Quartermaster", "Warden", "BlueshieldOfficer", "NanotrasenRepresentative",
    };

    private static readonly string[] AgeJobs = { "BlueshieldOfficer", "NanotrasenRepresentative" };

    private static readonly string[] FailKeys =
    {
        "disabled", "round", "giver", "authority", "target", "scope", "department", "new", "moved", "crew", "reason",
        "amount", "employee", "pool", "pair", "at-max", "at-zero", "storage",
    };

    /// <summary>
    /// Texts of the system this one replaced. None of them may come back by accident.
    /// </summary>
    private static readonly string[] DeletedKeys =
    {
        "merits-issue-budget", "merits-issue-fail-budget", "merits-issue-fail-limit", "merits-issue-fail-floor",
        "merits-issue-fail-reciprocal", "merits-issue-merit", "merits-issue-demerit", "merits-word-merits",
        "merits-word-demerits", "merits-state-pending", "merits-state-filed", "merits-state-struck", "merits-state-lapsed",
        "merits-notice-merit", "merits-notice-demerit", "merits-lock-total", "merits-tab-audit", "merits-audit-commend",
        "merits-audit-reprimand", "merits-assign-heading", "merits-assign-confirm", "merits-assign-fail",
        "merits-assign-notice-console", "merits-assign-notice-head", "merits-ledger-no-rank",
    };

    private const string LocaleFile = "/Locale/en-US/_GraveShift/merits/merits.ftl";

    private const string AuditEventsTable = "MeritAuditEventsTable";
    private const string InspectorPda = "MeritInspectorPDA";
    private const string InspectorIdCard = "MeritInspectorIDCard";
    private const string AuditTerminal = "MeritAuditTerminal";
    private const string InspectorGear = "MeritInspectorGear";
    private const string RecordCartridge = "MeritRecordCartridge";
    private const string OpenRecordAction = "ActionMeritsOpenRecord";

    private static readonly Regex MessageIdRegex = new(@"^([a-zA-Z0-9_-]+) =", RegexOptions.Multiline);
    private static readonly Regex PlaceholderRegex = new(@"\$([a-zA-Z0-9]+)");

    [SidedDependency(Side.Server)] private SharedRoleSystem _sRoles = default!;
    [SidedDependency(Side.Client)] private SharedRoleSystem _cRoles = default!;
    [SidedDependency(Side.Server)] private IConfigurationManager _sCfg = default!;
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

                Assert.That(rules.Departments.Select(d => d.Id), Is.EqualTo(new[]
                {
                    "Command", "Security", "Engineering", "Medical", "Science", "Silicon", "Cargo", "Service",
                }));

                var jobs = rules.Heads.Keys
                    .Concat(rules.Top)
                    .Concat(rules.Personnel)
                    .Concat(rules.Gates.Select(gate => gate.Job))
                    .Concat(rules.ActionJobs);

                foreach (var job in jobs)
                {
                    Assert.That(SProtoMan.HasIndex(job), $"Unknown job {job}");
                }

                // No job holds two ranks.
                Assert.That(rules.Top.Concat(rules.Personnel).Concat(rules.Heads.Keys), Is.Unique);

                foreach (var (job, department) in rules.Heads)
                {
                    Assert.That(rules.Departments, Does.Contain(department), $"{job} heads a department without points");
                    Assert.That(SProtoMan.Index(department).Roles, Does.Contain(job), $"{job} is not in the department it heads");
                    Assert.That(rules.IsRankJob(job), Is.True);
                }

                // Every tracked department has a badge, and the sprite has that state.
                var badges = new ResPath(rules.BadgeSprite.ToString()) / "meta.json";
                Assert.That(_sRes.ContentFileExists(badges), Is.True, $"{badges} does not exist");
                var meta = _sRes.ContentFileReadAllText(badges);
                foreach (var department in rules.Departments)
                {
                    Assert.That(rules.Badges.TryGetValue(department, out var state), Is.True, $"No badge for {department}");
                    Assert.That(meta, Does.Contain($"\"name\": \"{state}\""), $"The badge sprite has no state {state}");
                }

                Assert.That(rules.Gates.Select(gate => gate.Job), Is.Unique);

                foreach (var gate in rules.Gates)
                {
                    Assert.That(gate.Points, Is.Not.Empty, $"Gate {gate.Job}");

                    foreach (var (department, points) in gate.Points)
                    {
                        Assert.That(rules.Departments.Select(d => d.Id), Does.Contain(department), $"Gate {gate.Job}");
                        Assert.That(points, Is.InRange(1, MeritCVars.PointsMax.DefaultValue), $"Gate {gate.Job}: {department}");
                    }
                }

                // Someone can be assigned only to a department that earns points and has a head to earn them from.
                Assert.That(rules.Assignable, Is.Not.Empty);
                Assert.That(rules.Assignable, Is.SubsetOf(rules.Departments));

                // Owner answer 7: Passenger and Visitor belong to no department that counts.
                foreach (var job in new[] { "Passenger", "Visitor" })
                {
                    if (SProtoMan.HasIndex<JobPrototype>(job))
                        Assert.That(MeritMath.DepartmentsOf(rules, SProtoMan, job), Is.Empty, job);
                }

                Assert.That(MeritMath.DepartmentsOf(rules, SProtoMan, "ChiefEngineer").Select(d => d.Id),
                    Is.EqualTo(new[] { "Command", "Engineering" }));
                Assert.That(MeritMath.DepartmentsOf(rules, SProtoMan, "StationAi").Select(d => d.Id), Is.EqualTo(new[] { "Silicon" }));

                // An exam is offered from the points of the cheapest job that needs it, and only that exam.
                Assert.That(MeritMath.Exams(rules).Select(exam => exam.Id),
                    Is.EquivalentTo(new[] { MeritMath.ExamId, "Security", "Engineering", "Medical", "Science", "Cargo" }));
                foreach (var exam in MeritMath.Exams(rules))
                {
                    Assert.That(MeritMath.ExamOffered(rules, exam, new Dictionary<string, int>()), Is.False, exam.Id);
                    Assert.That(MeritMath.ExamOffered(rules, exam, new Dictionary<string, int> { ["Cargo"] = 100 }),
                        Is.EqualTo(exam.Id == "Cargo"),
                        exam.Id);
                }

                Assert.That(MeritMath.ExamOffered(rules, "Security", new Dictionary<string, int> { ["Security"] = 199 }), Is.False);
                Assert.That(MeritMath.ExamOffered(rules, "Security", new Dictionary<string, int> { ["Security"] = 200 }), Is.True);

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

            // The numbers of the scale and the limits.
            Assert.That(MeritCVars.PointsMax.DefaultValue, Is.EqualTo(230));
            Assert.That((MeritCVars.HeadEmployeePlus.DefaultValue, MeritCVars.HeadEmployeeMinus.DefaultValue), Is.EqualTo((10, 8)));
            Assert.That((MeritCVars.HeadPoolPlusPerX.DefaultValue, MeritCVars.HeadPoolMinusPerX.DefaultValue), Is.EqualTo((7, 2)));
            Assert.That((MeritCVars.StationEmployeePlus.DefaultValue, MeritCVars.StationEmployeeMinus.DefaultValue), Is.EqualTo((12, 10)));
            Assert.That((MeritCVars.StationPoolPlusPerX.DefaultValue, MeritCVars.StationPoolMinusPerX.DefaultValue), Is.EqualTo((4, 1)));
            Assert.That(MeritCVars.PairHours.DefaultValue, Is.EqualTo(48));
            Assert.That((MeritCVars.PairPlus.DefaultValue, MeritCVars.PairMinus.DefaultValue), Is.EqualTo((15, 10)));
            Assert.That((MeritCVars.OverturnsTop.DefaultValue, MeritCVars.OverturnsPersonnel.DefaultValue), Is.EqualTo((3, 1)));

            // Owner answers 2 to 6, 12 and 15.
            Assert.That(MeritCVars.RankLateJoin.DefaultValue, Is.EqualTo("first_holder"));
            Assert.That(MeritCVars.AiRank.DefaultValue, Is.True);
            Assert.That(MeritCVars.XFloor.DefaultValue, Is.EqualTo(1));
            Assert.That(MeritCVars.AntagUndo.DefaultValue, Is.EqualTo("while_antag"));
            Assert.That(MeritCVars.AntagGiven.DefaultValue, Is.EqualTo("deductions"));
            Assert.That(MeritCVars.MinCrew.DefaultValue, Is.LessThanOrEqualTo(1), "The old safeguards are off as shipped.");
            Assert.That(MeritCVars.MinRoundMinutes.DefaultValue, Is.Zero);
            Assert.That(MeritCVars.MovedInWait.DefaultValue, Is.Zero);
            Assert.That(MeritCVars.WatchReceiverRound.DefaultValue, Is.EqualTo(25));

            Assert.That(MeritCVars.ConsoleDemotes.DefaultValue, Is.True);
            Assert.That(MeritCVars.ExamRequired.DefaultValue, Is.True);
            Assert.That(MeritCVars.AuditEnabled.DefaultValue, Is.True);

            // The audit: owner answers 8 and 9.
            Assert.That(MeritCVars.AuditPointsClean.DefaultValue, Is.EqualTo(2));
            Assert.That(MeritCVars.AuditPointsSerious.DefaultValue, Is.EqualTo(2));
            Assert.That(MeritCVars.AuditPointsObstructed.DefaultValue, Is.EqualTo(4));
            Assert.That(MeritCVars.AuditReportMinMinutes.DefaultValue, Is.EqualTo(5));
            Assert.That((MeritCVars.AuditVerdictBaseSeconds.DefaultValue, MeritCVars.AuditVerdictStepSeconds.DefaultValue,
                MeritCVars.AuditVerdictMaxSeconds.DefaultValue), Is.EqualTo((120, 120, 600)));
            Assert.That(MeritCVars.AuditMaxPerRound.DefaultValue, Is.EqualTo(3));
            Assert.That(MeritCVars.AuditNegativeNeedsReview.DefaultValue, Is.True);
            Assert.That(MeritCVars.AuditReportsPerPoint.DefaultValue, Is.EqualTo(3));
            Assert.That(MeritCVars.AuditShuttle.DefaultValue, Is.True);
        }

        // The settings of the system this one replaced are gone, not left behind as switches.
        await Server.WaitAssertion(() =>
        {
            foreach (var name in new[]
                     {
                         "graveshift.merits.gate_min_qualified", "graveshift.merits.standing_floor",
                         "graveshift.merits.demerit_lapse_days", "graveshift.merits.reciprocal_hours",
                         "graveshift.merits.antag_rule", "graveshift.merits.hard_floor",
                         "graveshift.merits.receiver_round_cap", "graveshift.merits.pair_window_days",
                         "graveshift.merits.replace_hours",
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
                Assert.That(rules.Top.Select(job => job.Id), Is.EquivalentTo(new[] { "Captain", "StationAi" }));
                Assert.That(rules.Personnel.Select(job => job.Id), Is.EquivalentTo(new[] { "HeadOfPersonnel" }));
                Assert.That(rules.Heads.ToDictionary(pair => pair.Key.Id, pair => pair.Value.Id), Is.EquivalentTo(new Dictionary<string, string>
                {
                    ["ChiefEngineer"] = "Engineering",
                    ["ChiefMedicalOfficer"] = "Medical",
                    ["ResearchDirector"] = "Science",
                    ["HeadOfSecurity"] = "Security",
                    ["Quartermaster"] = "Cargo",
                }));

                // The departments whose jobs someone can be moved to: every one with a head of its own.
                Assert.That(rules.Assignable.Select(department => department.Id),
                    Is.EquivalentTo(new[] { "Cargo", "Engineering", "Medical", "Science", "Security", "Service" }));

                // The jobs that are offered there: never a command job, never the station AI or a cyborg; the
                // four senior jobs are among them (owner answer 11).
                var offered = rules.Assignable
                    .SelectMany(department => MeritMath.JobsOffered(rules, SProtoMan, department))
                    .Select(job => job.Id)
                    .ToList();
                Assert.That(offered, Does.Contain("Warden").And.Contain("AtmosphericTechnician").And.Contain("Chemist").And.Contain("SalvageSpecialist"));
                Assert.That(offered, Does.Not.Contain("Captain").And.Not.Contain("HeadOfPersonnel").And.Not.Contain("StationAi").And.Not.Contain("Borg"));
                Assert.That(offered.Intersect(rules.Heads.Keys.Select(job => job.Id)), Is.Empty);
                Assert.That(MeritMath.JobsOffered(rules, SProtoMan, "Command"), Is.Empty);
                Assert.That(MeritMath.JobsOffered(rules, SProtoMan, "Silicon"), Is.Empty);

                // Job changes per seat and round, and the own-PDA rule, as shipped.
                Assert.That(MeritCVars.MovesPerRound.DefaultValue, Is.EqualTo(10));
                Assert.That(MeritCVars.OwnPda.DefaultValue, Is.True);

                // Every job that needs points (owner decision of 2026-12-24).
                Assert.That(rules.Gates, Has.Count.EqualTo(24));
                Assert.That(rules.QualifiedToLock, Is.EqualTo(3), "Owner answer: open until three qualify.");

                var gates = rules.Gates.ToDictionary(gate => gate.Job.Id);
                var expected = new Dictionary<string, (Dictionary<string, int> Points, string Exam)>
                {
                    ["Captain"] = (new()
                    {
                        ["Command"] = 200, ["Security"] = 100, ["Medical"] = 30, ["Science"] = 30, ["Engineering"] = 30,
                        ["Cargo"] = 30,
                    }, MeritMath.ExamId),
                    ["HeadOfPersonnel"] = (new()
                    {
                        ["Command"] = 150, ["Security"] = 30, ["Medical"] = 30, ["Science"] = 30, ["Engineering"] = 30,
                        ["Cargo"] = 30,
                    }, MeritMath.ExamId),
                    ["HeadOfSecurity"] = (new() { ["Security"] = 200 }, "Security"),
                    ["ChiefMedicalOfficer"] = (new() { ["Medical"] = 200 }, "Medical"),
                    ["ResearchDirector"] = (new() { ["Science"] = 200 }, "Science"),
                    ["ChiefEngineer"] = (new() { ["Engineering"] = 200 }, "Engineering"),
                    ["Quartermaster"] = (new() { ["Cargo"] = 100 }, "Cargo"),
                    ["StationAi"] = (new() { ["Command"] = 200, ["Silicon"] = 200, ["Security"] = 100 }, MeritMath.ExamId),
                    ["NanotrasenRepresentative"] = (new() { ["Command"] = 150 }, MeritMath.ExamId),
                    ["BlueshieldOfficer"] = (new() { ["Security"] = 100, ["Medical"] = 60 }, null),
                    ["Warden"] = (new() { ["Security"] = 150 }, null),
                    ["Detective"] = (new() { ["Security"] = 80 }, null),
                    ["Brigmedic"] = (new() { ["Security"] = 40, ["Medical"] = 30 }, null),
                    ["SecurityOfficer"] = (new() { ["Security"] = 30 }, null),
                    ["StationEngineer"] = (new() { ["Engineering"] = 30 }, null),
                    ["Paramedic"] = (new() { ["Medical"] = 130 }, null),
                    ["Virologist"] = (new() { ["Medical"] = 110 }, null),
                    ["MedicalDoctor"] = (new() { ["Medical"] = 30 }, null),
                    ["Scientist"] = (new() { ["Science"] = 30 }, null),
                    ["Roboticist"] = (new() { ["Science"] = 30 }, null),
                    ["Borg"] = (new() { ["Security"] = 30, ["Medical"] = 30, ["Engineering"] = 30 }, null),
                    ["AtmosphericTechnician"] = (new() { ["Engineering"] = 100 }, null),
                    ["Chemist"] = (new() { ["Medical"] = 110 }, null),
                    ["SalvageSpecialist"] = (new() { ["Cargo"] = 30 }, null),
                };

                foreach (var (job, (points, exam)) in expected)
                {
                    Assert.That(gates.TryGetValue(job, out var gate), Is.True, $"No gate for {job}");
                    if (gate == null)
                        continue;

                    Assert.That(gate.Points, Is.EquivalentTo(points), job);
                    Assert.That(gate.Exam?.Id, Is.EqualTo(exam), job);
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

                Assert.That(SProtoMan.HasIndex<EntityTablePrototype>(AuditEventsTable), Is.True);

                // The auditor has access everywhere, by the owner's decision.
                Assert.That(SProtoMan.TryIndex<EntityPrototype>(InspectorPda, out var pda), Is.True);
                PdaComponent pdaComp = null;
                Assert.That(pda?.TryComp(out pdaComp, factory), Is.True);
                Assert.That(pdaComp?.IdCard?.Id, Is.EqualTo("MeritInspectorIDCard"));

                Assert.That(SProtoMan.TryIndex<EntityPrototype>(InspectorIdCard, out var card), Is.True);
                AccessComponent access = null;
                Assert.That(card?.TryComp(out access, factory), Is.True);
                Assert.That(access?.Groups.Select(group => group.Id), Is.EquivalentTo(new[] { "AllAccess" }));
                Assert.That(access?.Tags.Select(tag => tag.Id), Is.EquivalentTo(new[] { "CentralCommand" }));

                Assert.That(SProtoMan.TryIndex<EntityPrototype>(AuditTerminal, out var terminal), Is.True);
                Assert.That(terminal?.TryComp<MeritAuditTerminalComponent>(out _, factory), Is.True);
                Assert.That(SProtoMan.Index<StartingGearPrototype>(InspectorGear).Equipment.Values.Select(item => item.Id),
                    Does.Contain("MeritAuditTerminal"));

                // Nor does anything else the inspector wears carry access.
                Assert.That(SProtoMan.TryIndex<StartingGearPrototype>(InspectorGear, out var gear), Is.True);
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
                             "merits-audit-brief",
                             "cmd-merits_audit_review-desc", "cmd-merits_audit_review-help",
                             "cmd-merits-audit-review-bad", "cmd-merits-audit-review-gone",
                             "cmd-merits_audit-desc", "cmd-merits_audit-help", "cmd-merits-audit-running",
                             "cmd-merits-audit-no-round", "cmd-merits-audit-failed", "cmd-merits-audit-hint",
                         })
                {
                    Assert.That(_sLoc.HasString(key), key);
                }

                foreach (var text in new[]
                         {
                             _sLoc.GetString("merits-audit-announce-arrival", ("name", "x")),
                             _sLoc.GetString("merits-audit-announce-order", ("name", "x"), ("department", "x")),
                             _sLoc.GetString("merits-history-giver-audit", ("name", "x")),
                         })
                {
                    Assert.That(text, Does.Not.Contain("{"));
                    Assert.That(text, Does.Not.StartWith("merits-"));
                }
            }
        });
    }

    [Test]
    [Description("The exam texts of the game exist. The questions themselves are checked by MeritExamDataTest.")]
    public async Task ExamTextsExist()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                // Questions and answers are in the exam files, not in the locale file.
                Assert.That(_sRes.ContentFileReadAllText(LocaleFile), Does.Not.Contain("merits-exam-q-"));

                foreach (var key in new[]
                         {
                             "merits-exam-heading", "merits-exam-status-passed", "merits-exam-status-need",
                             "merits-exam-status-optional", "merits-exam-start", "merits-exam-submit",
                             "merits-exam-fail-loading", "merits-exam-fail-passed", "merits-exam-fail-incomplete",
                             "merits-exam-fail-storage", "merits-lock-exam",
                             "merits-exam-status-points", "merits-exam-fail-points", "merits-exam-missing",
                             "merits-exam-missing-need", "merits-exam-status-ready", "merits-exam-fail-empty", "merits-exam-guidebook",
                             "cmd-merits-exam-bad-exam", "cmd-merits-exam-hint-exam",
                             "cmd-merits-stats-need-exam", "cmd-merits-stats-exam",
                             "merits-view-exam-passed", "cmd-merits-exam-reset", "cmd-merits-exam-reset-none",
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
                             _sLoc.GetString("merits-exam-status-wait-points", ("minutes", 30)),
                             _sLoc.GetString("merits-exam-fail-wait", ("minutes", 30)),
                             _sLoc.GetString("merits-exam-status-need", ("jobs", "x")),
                             _sLoc.GetString("merits-exam-passed", ("exam", "x"), ("score", 9), ("total", 10)),
                             _sLoc.GetString("merits-exam-failed", ("exam", "x"), ("score", 3), ("total", 10), ("minutes", 30)),
                             _sLoc.GetString("merits-exam-failed-now", ("exam", "x"), ("score", 3), ("total", 10)),
                             _sLoc.GetString("cmd-merits-exam-reset", ("exam", "x")),
                         })
                {
                    Assert.That(text, Does.Not.Contain("{"));
                    Assert.That(text, Does.Not.StartWith("merits-").And.Not.StartWith("cmd-"));
                }
            }
        });
    }

    [Test]
    [Description("Owner decision: no job asks for playtime, on the server or the client, by itself or through an override.")]
    public async Task NoJobNeedsPlaytime()
    {
        await RunTicksSync(5);

        await Server.WaitAssertion(() => CheckNoPlaytime(_sRoles, SProtoMan, "server"));
        await Client.WaitAssertion(() => CheckNoPlaytime(_cRoles, CProtoMan, "client"));
    }

    private void CheckNoPlaytime(SharedRoleSystem roles, IPrototypeManager prototypes, string side)
    {
        using (Assert.EnterMultipleScope())
        {
            var jobs = prototypes.EnumeratePrototypes<JobPrototype>().Where(job => !Pair.IsTestPrototype(job)).ToList();
            Assert.That(jobs, Has.Count.GreaterThan(40), "The jobs were not read as expected.");

            foreach (var job in jobs)
            {
                Assert.That(OwnRequirements(job).Any(IsPlaytime), Is.False, $"{job.ID} needs playtime on the {side}");
                Assert.That(roles.GetRoleRequirements(job)?.Any(IsPlaytime) ?? false, Is.False,
                    $"An override gives {job.ID} playtime on the {side}");
            }

            foreach (var change in prototypes.EnumeratePrototypes<JobRequirementOverridePrototype>())
            {
                if (Pair.IsTestPrototype(change))
                    continue;

                foreach (var (job, requirements) in change.Jobs)
                {
                    Assert.That(requirements.Any(IsPlaytime), Is.False, $"{change.ID} gives {job} playtime on the {side}");
                }
            }
        }
    }

    [Test]
    [Description("Removing the playtime left the other requirements of the jobs as they were.")]
    public async Task JobsKeepTheirOtherRequirements()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var id in NoFelinidJobs)
                {
                    var species = OwnRequirements(SProtoMan.Index<JobPrototype>(id)).OfType<SpeciesRequirement>().ToList();
                    Assert.That(species, Has.Count.EqualTo(1), id);
                    Assert.That(species.Select(requirement => requirement.Inverted), Is.All.True, id);
                    Assert.That(species.SelectMany(requirement => requirement.Species).Select(entry => entry.Id),
                        Is.EqualTo(new[] { "Felinid" }),
                        id);
                }

                foreach (var id in AgeJobs)
                {
                    var age = OwnRequirements(SProtoMan.Index<JobPrototype>(id)).OfType<AgeRequirement>().ToList();
                    Assert.That(age.Select(requirement => requirement.RequiredAge), Is.EqualTo(new[] { 21 }), id);
                }
            }
        });
    }

    [Test]
    [Description("Every job a station offers either needs standing points or is on the list of jobs that are open to everyone, and no job is both.")]
    public async Task EveryOfferedJobIsGatedOrOpen()
    {
        await Server.WaitAssertion(() =>
        {
            var gated = Rules.Gates.Select(gate => gate.Job.Id).ToHashSet();
            var name = SEntMan.ComponentFactory.GetComponentName<StationJobsComponent>();
            var offered = new HashSet<string>();

            using (Assert.EnterMultipleScope())
            {
                Assert.That(OpenJobs.Intersect(gated), Is.Empty);
                foreach (var job in OpenJobs)
                {
                    Assert.That(SProtoMan.HasIndex<JobPrototype>(job), $"Unknown job {job}");
                }

                foreach (var map in SProtoMan.EnumeratePrototypes<GameMapPrototype>())
                {
                    if (Pair.IsTestPrototype(map))
                        continue;

                    foreach (var station in map.Stations.Values)
                    {
                        if (!station.StationComponentOverrides.TryGetComponent(name, out var component))
                            continue;

                        foreach (var job in ((StationJobsComponent) component).SetupAvailableJobs.Keys)
                        {
                            offered.Add(job.Id);
                            Assert.That(gated.Contains(job.Id) || OpenJobs.Contains(job.Id),
                                $"{map.ID} offers {job}, which neither needs points nor is on the open list");
                        }
                    }
                }

                Assert.That(offered, Has.Count.GreaterThan(30), "The station job lists were not read as expected.");
            }
        });
    }

    [Test]
    [Description("The next post the record names is a job of that department, not one that asks for a few of its points beside many of another.")]
    public async Task TheNextPostBelongsToTheDepartment()
    {
        await Server.WaitAssertion(() =>
        {
            var gates = MeritMath.GateList(Rules).ToList();
            using (Assert.EnterMultipleScope())
            {
                foreach (var (department, points, job) in new[]
                         {
                             ("Command", 0, "HeadOfPersonnel"),
                             ("Security", 0, "SecurityOfficer"), ("Security", 30, "Brigmedic"), ("Security", 40, "Detective"),
                             ("Security", 80, "BlueshieldOfficer"), ("Security", 100, "Warden"), ("Security", 150, "HeadOfSecurity"),
                             ("Engineering", 0, "StationEngineer"), ("Engineering", 30, "AtmosphericTechnician"),
                             ("Medical", 0, "MedicalDoctor"), ("Medical", 30, "Chemist"), ("Medical", 110, "Paramedic"),
                             ("Science", 0, "Scientist"), ("Science", 30, "ResearchDirector"),
                             ("Silicon", 0, "StationAi"),
                             ("Cargo", 0, "SalvageSpecialist"), ("Cargo", 30, "Quartermaster"),
                         })
                {
                    Assert.That(StandingMath.NextUnlock(gates, department, points, 230).Job, Is.EqualTo(job), $"{department} {points}");
                }

                Assert.That(StandingMath.NextUnlock(gates, "Service", 0, 230).Kind, Is.EqualTo(StandingHintKind.NoGatedJob));
            }
        });
    }

    [Test]
    public async Task LocaleIsComplete()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var key in FailKeys)
                {
                    Assert.That(_sLoc.HasString($"merits-issue-fail-{key}"), $"merits-issue-fail-{key}");
                }

                foreach (var key in DeletedKeys)
                {
                    Assert.That(_sLoc.HasString(key), Is.False, $"{key} belongs to the system that was replaced");
                }

                // No text a player reads speaks of merits and demerits any more.
                var file = _sRes.ContentFileReadAllText(LocaleFile);
                Assert.That(file, Is.Not.Empty);
                Assert.That(file, Does.Not.Contain("demerit").IgnoreCase);
                Assert.That(file, Does.Not.Contain("budget").IgnoreCase);

                foreach (var key in new[]
                         {
                             "merits-lobby-button", "merits-lobby-button-tooltip",
                             "merits-program-name", "merits-window-title", "merits-tab-record", "merits-tab-issue",
                             "merits-exam-heading", "merits-history-heading", "merits-history-empty",
                             "merits-issue-confirm", "merits-issue-reason", "merits-issue-left", "merits-issue-limit",
                             "merits-issue-roster-empty", "merits-state-overturned",
                             // The header block, the tiles, the history, the lobby row.
                             "merits-header-points", "merits-header-change", "merits-header-job-moved",
                             "merits-header-rounds", "merits-header-no-job", "merits-header-hint-next",
                             "merits-header-hint-progress", "merits-history-asked", "merits-history-report",
                             "merits-history-round", "merits-history-round-now", "merits-history-overturn",
                             "merits-lobby-chip-tooltip", "merits-lobby-chip-max", "merits-record-job-none",
                             // The crew ledger's list, profile and forms.
                             "merits-ledger-back", "merits-ledger-nobody", "merits-ledger-points-unknown",
                             "merits-ledger-row-job", "merits-ledger-row-own", "merits-ledger-row-link",
                             "merits-ledger-row-own-link", "merits-move-who", "merits-view-partial",
                             "merits-lobby-note", "merits-lobby-note-need", "merits-lobby-note-exam",
                             "merits-state-undone", "merits-state-voided", "merits-history-giver-admin",
                             "merits-hint-max", "merits-hint-nothing", "merits-hint-none",
                             "merits-overturn-link", "merits-overturn-heading", "merits-overturn-investigated",
                             "merits-overturn-confirm", "merits-overturn-cancel", "merits-overturn-fail-rank",
                             "merits-overturn-fail-row", "merits-overturn-fail-investigate",
                             "merits-view-loading", "merits-view-fail", "merits-view-exam-passed",
                             "merits-view-unavailable", "merits-move-heading", "merits-move-confirm",
                             "merits-move-fail", "merits-move-fail-head", "merits-move-fail-same",
                             "merits-move-fail-busy", "merits-move-fail-job", "merits-move-fail-synthetic",
                             "merits-move-fail-limit", "merits-move-fail-overturn", "merits-move-ok",
                             "merits-move-ok-overturn", "merits-move-costs", "merits-move-left",
                             "merits-ledger-program-name", "merits-ledger-not-yours", "merits-ledger-hint",
                             "merits-ledger-fail-pda", "merits-history-jobchange", "merits-history-jobchange-console",
                             "cmd-merits-limits-moves", "cmd-merits-rebind-none", "cmd-merits-rebind-done",
                             "merits-lock-exam", "merits-exam-status-points",
                             "merits-exam-fail-points",
                             "cmd-merits-desc", "cmd-merits-help", "cmd-merits-pairs-none", "cmd-merits-recount-same",
                             "cmd-merits-limits-none", "cmd-merits-exam-reset", "cmd-merits-exam-reset-none",
                         })
                {
                    Assert.That(_sLoc.HasString(key), key);
                }

                foreach (var command in new[]
                         {
                             "merits_show", "merits_grant", "merits_set", "merits_void", "merits_void_given",
                             "merits_recount", "merits_limits", "merits_stats", "merits_given", "merits_pairs",
                             "merits_exam", "merits_audit", "merits_audit_review", "merits_rebind",
                         })
                {
                    Assert.That(_sLoc.HasString($"cmd-{command}-desc"), command);
                    Assert.That(_sLoc.HasString($"cmd-{command}-help"), command);
                }

                Assert.That(_sLoc.GetString("merits-tab-issue"), Is.EqualTo("Crew records"));

                // Every text of the file, filled with a value for each of its placeholders: none is left over,
                // and none comes back as its own key.
                var ids = MessageIdRegex.Matches(file)
                    .Select(match => (match.Groups[1].Value, match.Index))
                    .ToList();
                Assert.That(ids, Has.Count.GreaterThan(150), "The locale file was not read as expected.");

                for (var i = 0; i < ids.Count; i++)
                {
                    var (key, start) = ids[i];
                    var end = i + 1 < ids.Count ? ids[i + 1].Index : file.Length;
                    var body = file[start..end];

                    var args = PlaceholderRegex.Matches(body)
                        .Select(match => match.Groups[1].Value)
                        .Distinct()
                        .Select(name => (name, (object) (name is "sign" ? "plus" : name is "assigner" or "exam" ? "true" : "7")))
                        .ToArray();

                    var text = _sLoc.GetString(key, args);
                    Assert.That(text, Does.Not.Contain("{ $"), key);
                    Assert.That(text, Is.Not.EqualTo(key), key);
                }

                // The texts whose wording carries a rule.
                var filled = new Dictionary<string, string>
                {
                    ["ok"] = _sLoc.GetString("merits-issue-ok",
                        ("name", "Name"), ("applied", "+3"), ("asked", "+3"), ("department", "Dept"), ("points", 12)),
                    ["cut"] = _sLoc.GetString("merits-issue-ok-cut",
                        ("name", "Name"), ("applied", "+3"), ("asked", "+10"), ("department", "Dept"), ("points", 230)),
                    ["employee"] = _sLoc.GetString("merits-issue-fail-employee", ("left", 4), ("sign", "plus")),
                    ["pool"] = _sLoc.GetString("merits-issue-fail-pool", ("left", 4), ("sign", "minus")),
                    ["pair"] = _sLoc.GetString("merits-issue-fail-pair", ("left", 4), ("sign", "plus"), ("hours", 48)),
                    ["lock"] = _sLoc.GetString("merits-lock-points", ("department", "Engineering"), ("have", 120), ("need", 200)),
                    ["round"] = _sLoc.GetString("merits-issue-fail-round", ("minutes", 10)),
                    ["roundend"] = _sLoc.GetString("merits-roundend-line",
                        ("receiver", "Name"), ("department", "Dept"), ("reason", "Reason"), ("amount", 3), ("job", "Job")),
                    ["move-console"] = _sLoc.GetString("merits-move-notice-console", ("job", "New"), ("department", "Dept")),
                    ["move-app"] = _sLoc.GetString("merits-move-notice-app",
                        ("by", "Job"), ("name", "Name"), ("job", "New"), ("department", "Dept"), ("reason", "Reason")),
                    ["move-by"] = _sLoc.GetString("merits-move-by", ("job", "Job"), ("name", "Name")),
                    ["move-head"] = _sLoc.GetString("merits-move-notice-head",
                        ("name", "Name"), ("old", "Home"), ("new", "New"), ("by", string.Empty)),
                    ["demote"] = _sLoc.GetString("merits-demote-notice", ("job", "Job")),
                    ["restored"] = _sLoc.GetString("merits-demote-restored", ("job", "Job")),
                    ["move-costs"] = _sLoc.GetString("merits-move-costs"),
                    ["ledger-pda"] = _sLoc.GetString("merits-ledger-fail-pda"),
                };

                foreach (var (key, text) in filled)
                {
                    Assert.That(text, Does.Not.Contain("{"), key);
                }

                Assert.That(filled["ok"], Does.Contain("+3").And.Contain("12"));
                Assert.That(filled["cut"], Does.Contain("+3").And.Contain("+10").And.Contain("230"));
                Assert.That(filled["employee"], Does.Contain("4").And.Contain("give"));
                Assert.That(filled["pool"], Does.Contain("4").And.Contain("take"));
                Assert.That(filled["pair"], Does.Contain("4").And.Contain("48"));
                Assert.That(filled["lock"], Does.Contain("Engineering 120 / 200"));
                Assert.That(filled["round"], Does.Contain("10"));
                Assert.That(filled["roundend"], Does.Contain("+3").And.Contain("Reason"));
                Assert.That(filled["move-console"], Does.Not.Contain("Name"));
                Assert.That(filled["move-console"], Does.Contain("New").And.Contain("Dept"));
                Assert.That(filled["move-app"], Does.StartWith("Job Name moved you to New"));
                Assert.That(filled["move-app"], Does.Contain("Your ID card is unchanged").And.Contain("Reason"));
                Assert.That(filled["move-by"], Does.StartWith(" by "));
                Assert.That(filled["move-head"], Does.EndWith("to New."));
                Assert.That(filled["demote"], Does.Contain("moved back to Job").And.Contain("change jobs"));
                Assert.That(filled["restored"], Does.Contain("moved back to Job").And.Contain("change jobs"));
                Assert.That(filled["move-costs"], Does.Contain("overturn"));
                Assert.That(filled["ledger-pda"], Does.Contain("issued to you"));

                // Both plural forms of the notices.
                foreach (var key in new[] { "merits-notice-award", "merits-notice-deduction" })
                {
                    var single = _sLoc.GetString(key,
                        ("job", "Job"), ("name", "Name"), ("count", 1), ("department", "Dept"), ("points", 5), ("reason", "Reason"));
                    var several = _sLoc.GetString(key,
                        ("job", "Job"), ("name", "Name"), ("count", 3), ("department", "Dept"), ("points", 5), ("reason", "Reason"));

                    Assert.That(single, Does.Contain("1 point").And.Not.Contain("1 points"), key);
                    Assert.That(several, Does.Contain("3 points"), key);
                    Assert.That(single + several, Does.Not.Contain("{"), key);
                }
            }
        });
    }

    [Test]
    public async Task CartridgeAndActionSpawn()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.TryIndex<EntityPrototype>(RecordCartridge, out var cartridge), Is.True);
            Assert.That(cartridge!.Components, Does.ContainKey("Cartridge"));
            Assert.That(SProtoMan.HasIndex<EntityPrototype>(OpenRecordAction), Is.True);

            var spawned = SSpawn("MeritRecordCartridge");
            var action = SSpawn("ActionMeritsOpenRecord");
            Assert.That(SEntMan.HasComponent<CartridgeComponent>(spawned));
            SEntMan.DeleteEntity(spawned);
            SEntMan.DeleteEntity(action);
        });
    }
}
