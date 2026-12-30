// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Implants.Components;
using Content.Shared._DV.CosmicCult.Components;
using Content.Shared.EntityTable;
using Content.Shared.EntityTable.Conditions;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.Examine;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Hands.EntitySystems;
using Content.Shared.Implants.Components;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Shared.Audio.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// Small faults of antagonist data and events that were repaired.
/// </summary>
[TestFixture]
public sealed class AntagonistFixesTest : GameTest
{
    private const string Human = "MobHuman";
    private const string KingRat = "KingRatMigration";
    private const string TestGlyph = "GraveShiftTestGlyph";

    // Needs no target, unlike the real glyph that needs three cultists.
    [TestPrototypes]
    private const string Prototypes = $@"
- type: entity
  id: {TestGlyph}
  components:
  - type: Appearance
  - type: CosmicGlyph
    requiredCultists: 3
    activationTime: 60
";

    private static readonly EntProtoId Dynamic = "DynamicRule";
    private static readonly EntProtoId CultRole = "MindRoleCosmicCult";

    [SidedDependency(Side.Server)] private readonly ExamineSystemShared _examine = default!;
    [SidedDependency(Side.Server)] private readonly SharedHandsSystem _hands = default!;
    [SidedDependency(Side.Server)] private readonly SharedInteractionSystem _interaction = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoleSystem _roles = default!;

    [Test]
    [Description("Only a member of the cosmic cult sees how many cultists a glyph needs.")]
    [TestCase("CosmicGlyphTruth")]
    [TestCase("CosmicGlyphKnowledge")]
    public async Task GlyphTellsOnlyTheCult(string prototype)
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var glyph = SSpawnAtPosition(prototype, map.GridCoords);
            var needed = SEntMan.GetComponent<CosmicGlyphComponent>(glyph).RequiredCultists;
            var text = FormattedMessage.RemoveMarkupPermissive(Loc.GetString("cosmic-examine-glyph-cultcount", ("COUNT", needed)));

            var crew = SSpawnAtPosition(Human, map.GridCoords);
            _minds.TransferTo(_minds.CreateMind(null), crew);
            var cultist = SpawnCultist(map.GridCoords);
            var ghost = SSpawnAtPosition("MobObserver", map.GridCoords);

            using (Assert.EnterMultipleScope())
            {
                Assert.That(Examine(cultist), Does.Contain(text));
                Assert.That(Examine(crew), Does.Not.Contain(text), "The crew can see it.");
                Assert.That(Examine(ghost), Does.Not.Contain(text), "Ghosts can see it.");
            }

            string Examine(EntityUid user) => FormattedMessage.RemoveMarkupPermissive(_examine.GetExamineText(glyph, user).ToMarkup());
        });
    }

    [Test]
    [Description("A cult leader who is alone sees the lower number of cultists that a glyph then needs, and that number is enough to start it.")]
    public async Task GlyphTellsLoneLeaderTheRealNumber()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var glyph = SSpawnAtPosition(TestGlyph, map.GridCoords);
            var comp = SEntMan.GetComponent<CosmicGlyphComponent>(glyph);
            comp.State = GlyphStatus.Ready;

            var leader = SpawnCultist(map.GridCoords);
            SEntMan.EnsureComponent<CosmicCultLeadComponent>(leader);
            var cultist = SpawnCultist(map.GridCoords);

            // The two of them stand at the glyph, which needs three.
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Examine(leader), Does.Contain(Text(3)), "A leader who is not alone sees another number.");
                Assert.That(Examine(cultist), Does.Contain(Text(3)));
            }

            Use(leader);
            Assert.That(comp.State, Is.EqualTo(GlyphStatus.Ready), "Two cultists are enough without a leader who is alone.");

            var lone = SEntMan.EnsureComponent<LoneCosmicCultLeadComponent>(leader);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Examine(leader), Does.Contain(Text(2)));
                Assert.That(Examine(leader), Does.Not.Contain(Text(3)));
                Assert.That(Examine(cultist), Does.Contain(Text(3)), "The lower number is only for the leader.");
            }

            lone.CultAbilityDeduction = 10;
            Assert.That(Examine(leader), Does.Contain(Text(1)), "The number goes below one.");
            lone.CultAbilityDeduction = 1;

            Use(cultist);
            Assert.That(comp.State, Is.EqualTo(GlyphStatus.Ready), "The lower number works for others than the leader.");
            Use(leader);
            Assert.That(comp.State, Is.EqualTo(GlyphStatus.Active), "The number that the leader sees is not enough.");

            void Use(EntityUid user) => SEntMan.EventBus.RaiseLocalEvent(glyph, new ActivateInWorldEvent(user, glyph, true));

            string Examine(EntityUid user) => FormattedMessage.RemoveMarkupPermissive(_examine.GetExamineText(glyph, user).ToMarkup());
        });

        string Text(int count) =>
            FormattedMessage.RemoveMarkupPermissive(Loc.GetString("cosmic-examine-glyph-cultcount", ("COUNT", count)));
    }

    private EntityUid SpawnCultist(EntityCoordinates coordinates)
    {
        var cultist = SSpawnAtPosition(Human, coordinates);
        var mind = _minds.CreateMind(null);
        _minds.TransferTo(mind, cultist);
        _roles.MindAddRole(mind, CultRole, silent: true);
        SEntMan.EnsureComponent<CosmicCultComponent>(cultist);
        return cultist;
    }

    [Test]
    [Description("The mime assassin has both implants in the body.")]
    public async Task MimeAssassinHasImplants()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var mime = SSpawnAtPosition("MobHumanMimeAssassin", map.GridCoords);
            Assert.That(SEntMan.TryGetComponent(mime, out ImplantedComponent implanted), Is.True, "No implants at all.");
            var implants = implanted!.ImplantContainer.ContainedEntities
                .Select(uid => SEntMan.GetComponent<MetaDataComponent>(uid).EntityPrototype?.ID);
            Assert.That(implants, Is.SupersetOf(new[] { "FreedomImplant", "DeathAcidifierImplant" }));
        });
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("Every creature that starts with implants names implants, not the tools that inject them.")]
    public void AutoImplantsAreImplants()
    {
        using (Assert.EnterMultipleScope())
        {
            foreach (var proto in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!proto.TryComp<AutoImplantComponent>(out var auto, SEntMan.ComponentFactory))
                    continue;

                foreach (var implant in auto.Implants)
                {
                    Assert.That(SProtoMan.Index(implant).HasComp<SubdermalImplantComponent>(SEntMan.ComponentFactory),
                        Is.True,
                        $"{proto.ID} starts with {implant}, which is not an implant.");
                }
            }
        }
    }

    [Test]
    [Description("Using the dart monkey cube makes the unwrap sound.")]
    public async Task DartMonkeyCubeSounds()
    {
        var map = await Pair.CreateTestMap();

        await Server.WaitAssertion(() =>
        {
            var human = SSpawnAtPosition(Human, map.GridCoords);
            var cube = SSpawnAtPosition("DartMonkeyCube", map.GridCoords);
            Assert.That(_hands.TryPickupAnyHand(human, cube), Is.True);
            Assert.That(Sounds(), Is.Zero);

            _interaction.UseInHandInteraction(human, cube);
            Assert.That(Sounds(), Is.EqualTo(1));
        });

        int Sounds()
        {
            var count = 0;
            var query = SEntMan.EntityQueryEnumerator<AudioComponent>();
            while (query.MoveNext(out _, out var audio))
            {
                if (audio.FileName == "/Audio/Effects/unwrap.ogg")
                    count++;
            }

            return count;
        }
    }

    [Test]
    [RunOnSide(Side.Server)]
    [Description("The Dynamic mode can afford the rat king event with a budget of 10, and knows the price of every event it has to pay for.")]
    public void DynamicKnowsPrices()
    {
        Assert.That(SProtoMan.Index(Dynamic).TryComp<DynamicRuleComponent>(out var rule, SEntMan.ComponentFactory), Is.True);
        var paid = new Dictionary<string, HasBudgetCondition>();
        Collect(rule!.Table);

        using (Assert.EnterMultipleScope())
        {
            foreach (var id in paid.Keys)
            {
                Assert.That(SProtoMan.Index<EntityPrototype>(id).HasComp<DynamicRuleCostComponent>(SEntMan.ComponentFactory),
                    Is.True,
                    $"{id} has no DynamicRuleCost, so the Dynamic mode never picks it.");
            }

            Assert.That(paid, Does.ContainKey(KingRat));
            Assert.That(Affordable(9f), Is.False);
            Assert.That(Affordable(10f), Is.True);
        }

        return;

        bool Affordable(float budget)
        {
            var root = new EntSelector { Id = KingRat };
            var ctx = new EntityTableContext { { HasBudgetCondition.BudgetContextKey, budget } };
            return paid[KingRat].Evaluate(root, SEntMan, SProtoMan, ctx);
        }

        void Collect(EntityTableSelector selector)
        {
            if (selector is EntSelector ent
                && ent.Conditions.OfType<HasBudgetCondition>().FirstOrDefault(condition => condition.CostOverride == null) is { } budget)
                paid[ent.Id] = budget;

            if (selector is not EntityTableSelectorWithChildrenBase parent)
                return;

            foreach (var child in parent.Children)
            {
                Collect(child);
            }
        }
    }
}
