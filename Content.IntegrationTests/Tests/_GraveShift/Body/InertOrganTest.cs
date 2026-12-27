// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Content.Goobstation.Shared.Devil;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Body.Components;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Medical.Surgery.Conditions;
using Content.Shared._Shitmed.Medical.Surgery.Traumas;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared.Body.Part;
using Robust.Client.GameObjects;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Ears and the appendix are organs that do nothing yet. They must not take the place of organs that matter.
/// Which bodies have them is in BodyLayouts.txt, and that they change nothing on a body is in OrganEffects.txt.
/// </summary>
[TestOf(typeof(InertOrganComponent))]
public sealed class InertOrganTest : BodyFeatureTest
{
    public override PoolSettings PoolSettings => new() { Connected = true };

    [SidedDependency(Side.Client)] private readonly SpriteSystem _sprites = default!;

    [SidedDependency(Side.Server)] private readonly SharedSurgerySystem _surgery = default!;
    [SidedDependency(Side.Server)] private readonly TraumaSystem _traumas = default!;

    [Test]
    public async Task WoundsLeaveThemAlone()
    {
        await Server.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                foreach (var type in new[] { BodyPartType.Head, BodyPartType.Groin })
                {
                    var body = SpawnHere(Human);
                    var limb = Limb(body, type);
                    var inert = Inert(body).Single(o => Body.GetPartOrgans(limb).Any(there => there.Id == o));
                    var others = Body.GetPartOrgans(limb).Select(o => o.Id).Where(o => o != inert).ToArray();

                    Hurt(limb);
                    Assert.That(others.Any(o => !IsWhole(o)), $"{type}: No organ is hurt.");
                    Assert.That(IsWhole(inert), $"{type}: {Prototype(inert)} is hurt.");
                    Assert.That(OrganChance(body, limb), Is.Not.Null, $"{type}");

                    foreach (var other in others)
                    {
                        Assert.That(Body.RemoveOrgan(other), Prototype(other));
                    }

                    Hurt(limb);
                    Assert.That(IsWhole(inert), $"{type}: {Prototype(inert)} is hurt when nothing else is there.");
                    Assert.That(OrganChance(body, limb), Is.Null, $"{type}: Wounds can hurt an organ, but none is there that matters.");
                }
            }
        });

        void Hurt(EntityUid limb)
        {
            for (var i = 0; i < 20; i++)
            {
                _traumas.TryInflictTrauma((limb, SEntMan.GetComponent<WoundableComponent>(limb)), TraumaSystem.OrganDamage, 1);
            }
        }

        bool IsWhole(EntityUid organ)
        {
            var (now, cap) = BodyLayoutAccess.Health(SEntMan, organ);
            return now == cap;
        }

        object? OrganChance(EntityUid body, EntityUid limb)
        {
            var inflicter = SpawnHere("Pen");
            var args = new TraumaChanceArgs(SEntMan,
                (limb, SEntMan.GetComponent<WoundableComponent>(limb)),
                (inflicter, SEntMan.EnsureComponent<TraumaInflicterComponent>(inflicter)),
                1,
                SEntMan.GetComponent<BodyPartComponent>(limb),
                body);
            return new OrganTraumaChance().Calculate(args);
        }
    }

    [Test]
    [Description("The clause that costs an organ takes one that matters as long as there is one.")]
    public async Task TheDevilTakesThemLast()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var inert = Inert(body);
            // One is the brain, which is never taken.
            var worth = Body.GetBodyOrgans(body).Count() - inert.Length - 1;
            using (Assert.EnterMultipleScope())
            {
                for (var i = 0; i < worth; i++)
                {
                    SEntMan.EventBus.RaiseEvent(EventSource.Local, new DevilContractLoseOrganEvent { Target = body });
                    Assert.That(Inert(body), Is.EqualTo(inert));
                }

                Assert.That(Body.GetBodyOrgans(body).Count(), Is.EqualTo(inert.Length + 1));
            }
        });
    }

    [Test]
    [Description("A surgeon can choose the same operations as without them.")]
    public async Task SurgeryIsTheSame()
    {
        await Server.WaitAssertion(() =>
        {
            var body = SpawnHere(Human);
            var before = Operations(body);
            foreach (var organ in Inert(body))
            {
                Assert.That(Body.RemoveOrgan(organ));
            }

            Assert.That(before, Is.Not.Empty);
            Assert.That(Operations(body), Is.EqualTo(before));
        });

        List<string> Operations(EntityUid body)
        {
            var valid = new List<string>();
            foreach (var (limb, _) in Body.GetBodyChildren(body))
            {
                foreach (var surgery in _surgery.AllSurgeries)
                {
                    if (_surgery.GetSingleton(surgery) is not { } uid)
                        continue;

                    var ev = new SurgeryValidEvent(body, limb);
                    SEntMan.EventBus.RaiseLocalEvent(uid, ref ev);
                    if (!ev.Cancelled)
                        valid.Add($"{Prototype(limb)}: {surgery}");
                }
            }

            return valid;
        }
    }

    [Test]
    public async Task TheyHavePictures()
    {
        await Client.WaitAssertion(() =>
        {
            using (Assert.EnterMultipleScope())
            {
                var organs = Pair.GetPrototypesWithComponent<InertOrganComponent>();
                Assert.That(organs, Is.Not.Empty);
                foreach (var (prototype, _) in organs)
                {
                    var uid = CEntMan.Spawn(prototype.ID, MapCoordinates.Nullspace);
                    var sprite = CEntMan.GetComponent<SpriteComponent>(uid);
                    var shown = sprite.AllLayers.Where(layer => layer.Visible).ToArray();
                    Assert.That(sprite.Visible, prototype.ID);
                    Assert.That(shown, Has.Length.EqualTo(1), prototype.ID);
                    foreach (var layer in shown)
                    {
                        Assert.That(layer.ActualRsi?.TryGetState(layer.RsiState, out _), Is.True, $"{prototype.ID} has no picture {layer.RsiState}.");
                    }

                    Assert.That(_sprites.GetLocalBounds((uid, sprite)).Size.Length(), Is.GreaterThan(0), prototype.ID);
                    CEntMan.DeleteEntity(uid);
                }
            }
        });
    }

    private EntityUid[] Inert(EntityUid body)
    {
        return Body.GetBodyOrgans(body).Select(o => o.Id).Where(SEntMan.HasComponent<InertOrganComponent>).ToArray();
    }
}
