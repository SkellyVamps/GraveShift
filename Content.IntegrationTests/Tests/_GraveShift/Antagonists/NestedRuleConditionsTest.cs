// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.Conditions;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// Conditions about a game rule also work on a list of rules, so that the Dynamic mode can choose the derelict cyborgs.
/// </summary>
[TestFixture, TestOf(typeof(HasBudgetCondition))]
public sealed class NestedRuleConditionsTest : GameTest
{
    private const string Cheap = "KingRatMigration"; // Costs 10
    private const string Cyborg = "DerelictEngineerCyborgSpawn"; // Costs 45
    private const string OtherCyborg = "DerelictMiningCyborgSpawn";
    private const string TestStation = "GraveShiftTestEventStation";

    // The cyborg events end themselves at once when there is no station to come to.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {TestStation}
  categories: [ HideSpawnMenu ]
  components:
  - type: StationData
  - type: StationEventEligible
";

    private static readonly EntProtoId Dynamic = "DynamicRule";
    private static readonly ProtoId<EntityTablePrototype> Cyborgs = "DerelictBorgEventTable";

    [SidedDependency(Side.Server)] private readonly EntityTableSystem _tables = default!;
    [SidedDependency(Side.Server)] private readonly StationSystem _stations = default!;

    public override PoolSettings PoolSettings => new() { Dirty = true };

    private static EntityTableContext Budget(float budget) => new() { { HasBudgetCondition.BudgetContextKey, budget } };

    [Test]
    public async Task DynamicCanChooseDerelictCyborgs()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            AddStation(map.Grid);

            Assert.That(SProtoMan.Index(Dynamic).TryComp<DynamicRuleComponent>(out var rule, SEntMan.ComponentFactory), Is.True);
            var entry = Nested(rule!.Table).Single(nested => nested.TableId == Cyborgs);

            // The same entry without the conditions on the time and the number of players, which a test does not have.
            var selector = new NestedSelector
            {
                TableId = entry.TableId,
                Conditions = entry.Conditions.Where(c => c is HasBudgetCondition or MaxRuleOccurenceCondition).ToList(),
            };
            Assert.That(selector.Conditions, Has.Count.EqualTo(2));

            var possible = _tables.ListSpawns(selector).Select(spawn => spawn.Item1).ToList();
            Assert.That(possible, Does.Contain(new EntProtoId(Cyborg)));

            using (Assert.EnterMultipleScope())
            {
                foreach (var id in possible)
                {
                    Assert.That(SProtoMan.Index(id).TryComp<DynamicRuleCostComponent>(out var cost, SEntMan.ComponentFactory), Is.True, id.Id);
                    Assert.That(cost?.Cost, Is.EqualTo(45), id.Id);
                }

                Assert.That(_tables.GetSpawns(selector, ctx: Budget(44)), Is.Empty);
            }

            var chosen = _tables.GetSpawns(selector, ctx: Budget(45)).ToList();
            Assert.That(chosen, Has.Count.EqualTo(1));
            Assert.That(possible, Does.Contain(chosen[0]));

            // Once per round, whichever of them it was.
            SSpawn(Cyborg);
            Assert.That(_tables.GetSpawns(selector, ctx: Budget(1000)), Is.Empty);
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("A list costs as much as its most expensive entry, however deep that is.")]
    public void ListCostsItsMostExpensiveEntry()
    {
        var list = new GroupSelector
        {
            Children =
            [
                new EntSelector { Id = Cheap },
                new AllSelector { Children = [new EntSelector { Id = Cyborg }] },
            ],
        };
        var condition = new HasBudgetCondition();

        using (Assert.EnterMultipleScope())
        {
            Assert.That(condition.Evaluate(list, SEntMan, SProtoMan, Budget(44)), Is.False);
            Assert.That(condition.Evaluate(list, SEntMan, SProtoMan, Budget(45)), Is.True);
            Assert.That(condition.Evaluate(new EntSelector { Id = Cheap }, SEntMan, SProtoMan, Budget(10)), Is.True);
            Assert.That(condition.Evaluate(new NoneSelector(), SEntMan, SProtoMan, Budget(1000)), Is.False, "An empty list can be bought.");
        }
    }

    [Test]
    [Description("All runs of the entries of a list count together, and its delay is read as well.")]
    public async Task ListCountsAsOneRule()
    {
        var map = await Pair.CreateTestMap();
        await Server.WaitAssertion(() =>
        {
            AddStation(map.Grid);

            var list = new GroupSelector
            {
                Children = [new EntSelector { Id = OtherCyborg }, new EntSelector { Id = Cyborg }],
            };
            var ctx = new EntityTableContext();
            var twice = new MaxRuleOccurenceCondition { Max = 2 };

            Assert.That(twice.Evaluate(list, SEntMan, SProtoMan, ctx), Is.True);
            SSpawn(OtherCyborg);
            Assert.That(twice.Evaluate(list, SEntMan, SProtoMan, ctx), Is.True);
            SSpawn(Cyborg);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(twice.Evaluate(list, SEntMan, SProtoMan, ctx), Is.False);
                Assert.That(twice.Evaluate(new EntSelector { Id = OtherCyborg }, SEntMan, SProtoMan, ctx), Is.True, "A single entry counts only itself.");

                var noDelay = new ReoccurrenceDelayCondition();
                var longDelay = new ReoccurrenceDelayCondition { Delay = TimeSpan.FromDays(365) };
                Assert.That(noDelay.Evaluate(list, SEntMan, SProtoMan, ctx), Is.True);
                Assert.That(longDelay.Evaluate(list, SEntMan, SProtoMan, ctx), Is.False);
            }
        });
    }

    private void AddStation(EntityUid grid)
    {
        _stations.AddGridToStation(SSpawn(TestStation), grid);
    }

    private static IEnumerable<NestedSelector> Nested(EntityTableSelector selector)
    {
        return selector switch
        {
            NestedSelector nested => [nested],
            EntityTableSelectorWithChildrenBase parent => parent.Children.SelectMany(Nested),
            _ => [],
        };
    }
}
