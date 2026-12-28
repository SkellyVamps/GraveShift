// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Zombies;
using Content.Shared._Shitmed.Body.Organ;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Steps;
using Content.Shared.Body.Organ;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Wagging;
using Content.Shared.Zombies;
using Robust.Shared.GameObjects;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Markings that something in a round changes by their layer: surgery, wagging tails and zombies.
/// </summary>
[TestOf(typeof(SharedHumanoidAppearanceSystem))]
public sealed class ChangedMarkingsTest : LooksTest
{
    private const string CatEars = "FelinidEarsBasic";
    private const string HarpyEars = "HarpyEars";

    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Harpy = "Harpy";
    private static readonly ProtoId<SpeciesPrototype> Vulpkanin = "Vulpkanin";
    private static readonly EntProtoId Ears = "OrganFelinidEars";

    [SidedDependency(Side.Server)] private readonly WaggingSystem _wagging = default!;
    [SidedDependency(Side.Server)] private readonly ZombieSystem _zombies = default!;

    private List<Marking> Worn(EntityUid body, HumanoidVisualLayers layer)
    {
        return Humanoids.TryGetMarkings(body, layer, out var markings) ? markings.ToList() : [];
    }

    private EntityUid Dressed(ProtoId<SpeciesPrototype> species)
    {
        return SpawnCharacter(BareProfile(SProtoMan.Index(species), Sex.Male));
    }

    [Test]
    [Description("No surgery uses these steps today, so they are made here. Ears are put on once, and the check and the condition see them.")]
    public async Task SurgeryAddsEars()
    {
        await Server.WaitAssertion(() =>
        {
            var body = Dressed(Human);
            var head = Limbs(body).First(limb => limb.Name == "head").Id;
            var step = SEntMan.SpawnAtPosition(null, Coords);
            var add = SEntMan.AddComponent<SurgeryAddMarkingStepComponent>(step);
            add.MarkingCategory = HumanoidVisualLayers.HeadTop;
            add.MatchString = "FelinidEars";
            add.Organ = new ComponentRegistry { { "Ears", new EntityPrototype.ComponentRegistryEntry(new EarsComponent()) } };
            var condition = SEntMan.AddComponent<SurgeryMarkingConditionComponent>(step);
            condition.MarkingCategory = HumanoidVisualLayers.HeadTop;
            condition.MatchString = "FelinidEars";
            Assert.That((IsDone(), IsStopped()), Is.EqualTo((false, false)));

            var ears = SEntMan.SpawnAtPosition(Ears, Coords);
            SEntMan.EnsureComponent<EarsComponent>(ears);
            Do(ears);
            using (Assert.EnterMultipleScope())
            {
                Assert.That(Worn(body, HumanoidVisualLayers.HeadTop).Select(marking => marking.MarkingId.Id), Is.EqualTo(new[] { CatEars }));
                Assert.That((IsDone(), IsStopped()), Is.EqualTo((true, true)));
                Assert.That(SEntMan.IsQueuedForDeletion(ears), "The ears are used up.");
            }

            var more = SEntMan.SpawnAtPosition(Ears, Coords);
            SEntMan.EnsureComponent<EarsComponent>(more);
            Do(more);
            Assert.That(Worn(body, HumanoidVisualLayers.HeadTop), Has.Count.EqualTo(1));
            Assert.That(SEntMan.IsQueuedForDeletion(more), Is.False);
            return;

            void Do(EntityUid tool)
            {
                var done = new SurgeryStepEvent(body, body, head, tool, step, step, true);
                SEntMan.EventBus.RaiseLocalEvent(step, ref done);
            }

            bool IsDone()
            {
                var check = new SurgeryStepCompleteCheckEvent(body, head, step);
                SEntMan.EventBus.RaiseLocalEvent(step, ref check);
                return !check.Cancelled;
            }

            bool IsStopped()
            {
                var check = new SurgeryValidEvent(body, head);
                SEntMan.EventBus.RaiseLocalEvent(step, ref check);
                return check.Cancelled;
            }
        });
    }

    [Test]
    [Description("A tail wags and stops again. It keeps its colours, and other tail markings keep theirs and their place.")]
    public async Task ATailWagsAndStops()
    {
        await Server.WaitAssertion(() =>
        {
            var offered = MarkingMan.GetOffered(Vulpkanin, HumanoidVisualLayers.Tail, Sex.Male).Values.OrderBy(tail => tail.ID, StringComparer.Ordinal).ToList();
            var tail = offered.First(tail => MarkingMan.TryGetWaggingMarking(tail.ID, out _)).ID;
            var still = MarkingMan.MarkingsByLayer(HumanoidVisualLayers.Tail).Values.OrderBy(other => other.ID, StringComparer.Ordinal)
                .First(other => !MarkingMan.TryGetWaggingMarking(other.ID, out _) && !MarkingMan.TryGetStillMarking(other.ID, out _)).ID;
            var body = Dressed(Vulpkanin);
            SEntMan.EnsureComponent<WaggingComponent>(body);
            Humanoids.SetLayers(body, new() { ["Torso"] = new() { [HumanoidVisualLayers.Tail] = [Colored(still), Colored(tail), Colored(still)] } });
            var before = Worn(body, HumanoidVisualLayers.Tail);
            Assert.That(before.Select(marking => marking.MarkingId.Id), Is.EqualTo(new[] { still, tail, still }));

            Assert.That(_wagging.TryToggleWagging(body));
            var wagging = Worn(body, HumanoidVisualLayers.Tail);
            Assert.That(MarkingMan.TryGetWaggingMarking(tail, out var expected));
            using (Assert.EnterMultipleScope())
            {
                Assert.That(wagging.Select(marking => marking.MarkingId.Id), Is.EqualTo(new[] { still, expected, still }));
                Assert.That(wagging[1].MarkingColors[0], Is.EqualTo(before[1].MarkingColors[0]));
            }

            Assert.That(_wagging.TryToggleWagging(body));
            Assert.That(Worn(body, HumanoidVisualLayers.Tail), Is.EqualTo(before));
        });
    }

    [Test]
    [Description("The ears of a harpy are on the layer of face paint. On a zombie they are as green as the skin, and a cured one has the old colours.")]
    public async Task HarpyZombiesHaveGreenEars()
    {
        await Server.WaitAssertion(() =>
        {
            // The zombie is a new body, with the usual ears of the species.
            _zombies.ZombifyEntity(Dressed(Harpy));
            var query = SEntMan.EntityQueryEnumerator<ZombieComponent>();
            Assert.That(query.MoveNext(out var body, out var zombie));
            var ears = Worn(body, HumanoidVisualLayers.Head).Single();
            Assert.That(ears.MarkingId.Id, Does.StartWith(HarpyEars));
            Assert.That(ears.MarkingColors, Is.All.EqualTo(zombie!.SkinColor));

            Assert.That(_zombies.UnZombify(body, body, zombie));
            Assert.That(Worn(body, HumanoidVisualLayers.Head).Single().MarkingColors, Has.None.EqualTo(zombie.SkinColor));
        });
    }

    [Test]
    [Description("Both kinds of ears turn green, and nothing else on their layer: paint and scars keep their colours.")]
    public async Task OnlyEarsTurnGreen()
    {
        await Server.WaitAssertion(() =>
        {
            var ears = (HashSet<ProtoId<MarkingPrototype>>) typeof(ZombieSystem)
                .GetField("AdditionalZombieMarkings", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var onLayer = MarkingMan.MarkingsByLayer(HumanoidVisualLayers.Head).Keys.ToList();
            Assert.That(ears.Select(id => id.Id), Is.EquivalentTo(onLayer.Where(id => id.StartsWith(HarpyEars, StringComparison.Ordinal))));

            var before = onLayer.Order(StringComparer.Ordinal).Select(Colored).ToList();
            var body = Dressed(Harpy);
            Humanoids.SetLayers(body, new() { ["Head"] = new() { [HumanoidVisualLayers.Head] = before.ToList() } });
            before = Worn(body, HumanoidVisualLayers.Head);
            Humanoids.SetLayersColor(body, Color.Lime, [], ears);
            Assert.That(Worn(body, HumanoidVisualLayers.Head),
                Is.EqualTo(before.Select(marking => ears.Contains(marking.MarkingId) ? marking.WithColor(Color.Lime) : marking)));
        });
    }
}
