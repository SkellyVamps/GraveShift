// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Server._GraveShift.StationGoals;
using Content.Goobstation.Server._GraveShift.StationGoals.Conditions;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.EntityTable;
using Content.Shared.GameTicking.Components;
using Content.Shared.StationEvents.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.StationGoals;

[TestOf(typeof(StationGoalComponent))]
public sealed class StationGoalPrototypeTest : StationGoalGameTest
{
    private static readonly ProtoId<EntityTablePrototype> CalmEvents = "BasicCalmEventsTable";
    private static readonly ProtoId<EntityTablePrototype> DynamicRules = "DynamicGameRulesTable";

    [SidedDependency(Side.Server)] private EntityTableSystem _tables = default!;

    [Test]
    [Description("Every station goal prototype has texts, a usable weight and at least one well-formed condition.")]
    public async Task GoalPrototypesAreValid()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            var goals = Goals.EnumerateGoalPrototypes().ToList();
            Assert.That(goals, Is.Not.Empty, "No station goal prototypes found.");

            using (Assert.EnterMultipleScope())
            {
                foreach (var proto in goals)
                {
                    Assert.That(proto.Abstract, Is.False, $"{proto.ID} is abstract but was offered as a goal.");
                    Assert.That(proto.TryComp<StationGoalComponent>(out var goal, factory), Is.True);
                    if (goal == null)
                        continue;

                    Assert.That(goal.Weight, Is.GreaterThanOrEqualTo(0f), $"{proto.ID} has a negative weight.");
                    Assert.That(SLoc.HasString(goal.Name), $"{proto.ID} has no name text ({goal.Name}).");
                    Assert.That(SLoc.HasString(goal.Summary), $"{proto.ID} has no summary text ({goal.Summary}).");
                    Assert.That(SLoc.HasString(goal.Briefing), $"{proto.ID} has no briefing text ({goal.Briefing}).");

                    var hasItems = proto.TryComp<StationGoalItemsSoldConditionComponent>(out var items, factory);
                    var conditions = (hasItems ? 1 : 0)
                        + (proto.TryComp<StationGoalCounterConditionComponent>(out _, factory) ? 1 : 0)
                        + (proto.TryComp<StationGoalGasSoldConditionComponent>(out _, factory) ? 1 : 0)
                        + (proto.TryComp<StationGoalPowerExportConditionComponent>(out _, factory) ? 1 : 0)
                        + (proto.TryComp<StationGoalExosuitsConditionComponent>(out _, factory) ? 1 : 0);
                    Assert.That(conditions, Is.GreaterThan(0), $"{proto.ID} has no condition component.");

                    if (items != null)
                    {
                        Assert.That(items.StackTypes.Count > 0 || items.Whitelist != null,
                            $"{proto.ID} has an items-sold condition without stack types or a whitelist; it would count nothing.");
                    }
                }
            }

            Assert.That(goals.Any(proto => proto.TryComp<StationGoalComponent>(out var goal, factory) && goal.Weight > 0f),
                "No station goal has a weight above zero.");
        });
    }

    [Test]
    [Description("Every goal can be assigned to a station that has none of its data sources and still reports sane progress.")]
    public async Task GoalsTolerateBareStation()
    {
        await Server.WaitAssertion(() =>
        {
            FindStation(bank: false);

            foreach (var proto in Goals.EnumerateGoalPrototypes().ToList())
            {
                Assert.That(Goals.TryAssign(proto.ID, Station, new StationGoalCrew(), true, out var goal), Is.True,
                    $"{proto.ID} could not be assigned.");

                var entries = Goals.GetProgress(goal.Value);
                Assert.That(entries, Is.Not.Empty, $"{proto.ID} reports no progress entries.");

                foreach (var entry in entries)
                {
                    Assert.That(entry.Task, Is.Not.Empty, $"{proto.ID} has an empty objective text.");
                    Assert.That(entry.Status, Is.Not.Empty, $"{proto.ID} has an empty status text.");
                    Assert.That(entry.Fraction, Is.InRange(0f, 1f), $"{proto.ID} reports progress outside 0..1.");
                }

                SEntMan.DeleteEntity(goal.Value.Owner);
            }
        });
    }

    [Test]
    [Description("The station goal event is limited to once per round, has a chaos score and is in both event tables.")]
    public async Task RuleIsOncePerRoundAndInTables()
    {
        await Server.WaitAssertion(() =>
        {
            var factory = SEntMan.ComponentFactory;
            var proto = SProtoMan.Index<EntityPrototype>(DirectiveRule);

            Assert.That(proto.TryComp<StationEventComponent>(out var stationEvent, factory), Is.True);
            Assert.That(stationEvent.MaxOccurrences, Is.EqualTo(1));

            Assert.That(proto.TryComp<GameRuleComponent>(out var gameRule, factory), Is.True);
            Assert.That(gameRule.ChaosScore, Is.Not.Null);

            Assert.That(proto.TryComp<StationGoalRuleComponent>(out _, factory), Is.True);

            foreach (var table in new[] { CalmEvents, DynamicRules })
            {
                var spawns = new List<string>();
                foreach (var spawn in _tables.GetSpawns(SProtoMan.Index(table)))
                {
                    spawns.Add(spawn.Id);
                }

                Assert.That(spawns, Does.Contain(DirectiveRule.Id), $"{DirectiveRule} is not in {table}.");
            }
        });
    }
}
