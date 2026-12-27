// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Body.Components;
using Content.Shared.Bed.Sleep;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Metabolism;
using Content.Shared.StatusEffectNew;
using Robust.Shared.GameObjects;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// The rushed metabolism from hypersomnolene speeds up the organs for as long as it lasts.
/// </summary>
[TestOf(typeof(RushedMetabolismStatusEffectComponent))]
public sealed class RushedMetabolismTest : GameTest
{
    private const string Effect = "StatusEffectFastMetabolism";

    [SidedDependency(Side.Server)] private readonly BloodstreamSystem _blood = default!;
    [SidedDependency(Side.Server)] private readonly SharedBodySystem _body = default!;
    [SidedDependency(Side.Server)] private readonly StatusEffectsSystem _effects = default!;

    private void AssertMultiplier(EntityUid user, float expected)
    {
        var organs = _body.GetBodyOrganEntityComps<MetabolizerComponent>(user);
        Assert.That(organs, Is.Not.Empty);
        Assert.That(organs.Select(o => o.Comp1.UpdateIntervalMultiplier), Is.All.EqualTo(expected).Within(0.0001f));
    }

    [Test]
    public async Task SpeedsUpWhileItLasts()
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            AssertMultiplier(user, 1f);
            Assert.That(_effects.TryUpdateStatusEffectDuration(user, Effect, TimeSpan.FromSeconds(2)));
        });
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.Index(Effect).TryComp<RushedMetabolismStatusEffectComponent>(out var rushed, SEntMan.ComponentFactory));
            Assert.That(rushed!.Multiplier, Is.LessThan(1f));
            AssertMultiplier(user, rushed.Multiplier);
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => AssertMultiplier(user, 1f));
    }

    [Test]
    [Description("The medicine itself does it, to people who sleep.")]
    public async Task Hypersomnolene([Values] bool asleep)
    {
        var map = await Pair.CreateTestMap();
        EntityUid user = default;
        await Server.WaitAssertion(() =>
        {
            user = SEntMan.SpawnAtPosition("MobHuman", map.GridCoords);
            if (asleep)
                Assert.That(_effects.TryUpdateStatusEffectDuration(user, "StatusEffectForcedSleeping", TimeSpan.FromSeconds(30)));
            Assert.That(SEntMan.HasComponent<SleepingComponent>(user), Is.EqualTo(asleep));
            Assert.That(_blood.TryAddToBloodstream(user, new Solution("Hypersomnolene", 15)));
        });
        await RunSeconds(3);
        await Server.WaitAssertion(() => AssertMultiplier(user, asleep ? 0.66666f : 1f));
    }
}
