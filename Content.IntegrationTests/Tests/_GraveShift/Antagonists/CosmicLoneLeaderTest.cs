// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server._DV.CosmicCult;
using Content.Server._DV.CosmicCult.Components;
using Content.Shared._DV.CosmicCult;
using Content.Shared._DV.CosmicCult.Components;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Interaction;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Antagonists;

/// <summary>
/// A cosmic cult leader who is alone needs one cultist less at a glyph. The glyph then works in full, and the help ends
/// when somebody joins.
/// </summary>
[TestFixture, TestOf(typeof(CosmicGlyphSystem))]
public sealed class CosmicLoneLeaderTest : GameTest
{
    private const string Human = "MobHuman";
    private static readonly EntProtoId Truth = "CosmicGlyphTruth";
    private static readonly EntProtoId CultRole = "MindRoleCosmicCult";

    [SidedDependency(Side.Server)] private readonly CosmicCultRuleSystem _rules = default!;
    [SidedDependency(Side.Server)] private readonly CosmicGlyphSystem _glyphs = default!;
    [SidedDependency(Side.Server)] private readonly SharedMindSystem _minds = default!;
    [SidedDependency(Side.Server)] private readonly SharedRoleSystem _roles = default!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    [Test]
    public async Task ConvertsInFullAndIsNoLongerAlone()
    {
        var map = await Pair.CreateTestMap();
        var glyph = EntityUid.Invalid;
        var leader = EntityUid.Invalid;
        var helper = EntityUid.Invalid;
        var target = EntityUid.Invalid;
        CosmicCultRuleComponent rule = default!;

        await Server.WaitAssertion(() =>
        {
            var ruleUid = SEntMan.Spawn(null);
            rule = SEntMan.AddComponent<CosmicCultRuleComponent>(ruleUid);

            leader = SSpawnAtPosition(Human, map.GridCoords);
            _minds.TransferTo(_minds.CreateMind(null), leader);
            _rules.TryStartCult(leader, (ruleUid, rule));
            Assert.That(rule.TotalCult, Is.EqualTo(1));
            SEntMan.EnsureComponent<CosmicCultLeadComponent>(leader);
            SEntMan.EventBus.RaiseLocalEvent(leader, new CosmicCultLeadChangedEvent());
            Assert.That(SEntMan.HasComponent<LoneCosmicCultLeadComponent>(leader), Is.True, "The only cultist is not alone.");

            helper = SpawnCultist(ruleUid, map.GridCoords);

            target = SSpawnAtPosition(Human, map.GridCoords);
            var mind = _minds.CreateMind(ServerSession!.UserId);
            _minds.TransferTo(mind, target);
            Assert.That(ServerSession.AttachedEntity, Is.EqualTo(target));

            glyph = SSpawnAtPosition(Truth, map.GridCoords);
            SEntMan.EnsureComponent<CosmicCultAssociatedRuleComponent>(glyph).CultGamerule = ruleUid;
            var comp = SEntMan.GetComponent<CosmicGlyphComponent>(glyph);
            comp.State = GlyphStatus.Ready;
            comp.ActivationTime = TimeSpan.Zero;

            using (Assert.EnterMultipleScope())
            {
                Assert.That(comp.RequiredCultists, Is.EqualTo(3));
                Assert.That(_glyphs.GetRequiredCultists((glyph, comp), leader), Is.EqualTo(2));
                Assert.That(Damage(helper), Is.EqualTo(FixedPoint2.Zero));
            }

            SEntMan.EventBus.RaiseLocalEvent(glyph, new ActivateInWorldEvent(leader, glyph, true));

            using (Assert.EnterMultipleScope())
            {
                Assert.That(SEntMan.HasComponent<CosmicCultComponent>(target), Is.True, "Nobody was converted.");
                Assert.That(rule.TotalCult, Is.EqualTo(2));
                Assert.That(Damage(leader), Is.GreaterThan(FixedPoint2.Zero), "The glyph took no toll, so it did not count as a success.");
                Assert.That(Damage(helper), Is.GreaterThan(FixedPoint2.Zero));
                Assert.That(comp.User, Is.Null);
                Assert.That(SEntMan.HasComponent<LoneCosmicCultLeadComponent>(leader), Is.False, "The leader has a follower and still counts as alone.");
                Assert.That(_glyphs.GetRequiredCultists((glyph, comp), leader), Is.EqualTo(3));
            }
        });
    }

    private FixedPoint2 Damage(EntityUid uid) => SEntMan.GetComponent<DamageableComponent>(uid).TotalDamage;

    private EntityUid SpawnCultist(EntityUid rule, EntityCoordinates coordinates)
    {
        var cultist = SSpawnAtPosition(Human, coordinates);
        var mind = _minds.CreateMind(null);
        _minds.TransferTo(mind, cultist);
        _roles.MindAddRole(mind, CultRole, silent: true);
        SEntMan.EnsureComponent<CosmicCultAssociatedRuleComponent>(cultist).CultGamerule = rule;
        SEntMan.EnsureComponent<CosmicCultComponent>(cultist);
        return cultist;
    }
}
