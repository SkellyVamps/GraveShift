// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Shared._GraveShift.HardsuitInjector;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Chemistry.EntitySystems.Hypospray;
using Content.Shared.Clothing.Components;
using Content.Shared.Containers.ItemSlots;
using Content.Shared.Inventory;
using Robust.Shared.Containers;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.HardsuitInjector;

/// <summary>
/// Checks that every suit prototype with an injector compartment is wired up the way the injector needs.
/// </summary>
[TestFixture, TestOf(typeof(HardsuitInjectorComponent))]
public sealed class HardsuitInjectorPrototypeTest : GameTest
{
    private const string KnownInjectorSuit = "ClothingOuterHardsuitMedical";

    [Test]
    [RunOnSide(Side.Server)]
    public void InjectorSuitsAreWiredCorrectly()
    {
        var factory = SEntMan.ComponentFactory;
        var found = new HashSet<string>();

        using (Assert.EnterMultipleScope())
        {
            var prototypes = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(p => !p.Abstract)
                .Where(p => !Pair.IsTestPrototype(p));

            foreach (var prototype in prototypes)
            {
                if (!prototype.TryComp<HardsuitInjectorComponent>(out var injector, factory))
                    continue;

                found.Add(prototype.ID);

                Assert.That(prototype.HasComp<ItemSlotsComponent>(factory),
                    $"{prototype.ID} has an injector compartment but no ItemSlots component.");

                if (!prototype.TryComp<ContainerManagerComponent>(out var containers, factory))
                {
                    Assert.Fail($"{prototype.ID} has an injector compartment but no ContainerContainer component.");
                    continue;
                }

                var containerIds = containers.Containers.Keys.ToHashSet();

                Assert.That(containerIds,
                    Does.Contain(HardsuitInjectorComponent.CartridgeSlotId),
                    $"{prototype.ID} does not declare the cartridge container: list ClothingOuterHardsuitInjector first in parent:, or declare the container on the suit.");

                if (prototype.TryComp<ToggleableClothingComponent>(out var toggleable, factory))
                {
                    Assert.That(containerIds,
                        Does.Contain(toggleable.ContainerId),
                        $"{prototype.ID} lost the container of its toggleable clothing.");
                }

                if (prototype.TryComp<ClothingComponent>(out var clothing, factory))
                {
                    Assert.That(clothing.Slots & injector.RequiredSlot,
                        Is.Not.EqualTo(SlotFlags.NONE),
                        $"{prototype.ID} cannot be worn in the slot its injector needs.");
                }
                else
                {
                    Assert.Fail($"{prototype.ID} has an injector compartment but is not clothing.");
                }

                var slot = injector.CartridgeSlot;

                Assert.That(slot.Whitelist,
                    Is.Not.Null,
                    $"{prototype.ID} lost the cartridge whitelist of its injector compartment.");

                if (slot.StartingItem is not { } startingItem)
                    continue;

                if (!SProtoMan.TryIndex(startingItem, out var cartridge))
                {
                    Assert.Fail($"{prototype.ID} starts with the unknown cartridge {startingItem.Id}.");
                    continue;
                }

                Assert.That(cartridge.HasComp<SolutionCartridgeComponent>(factory),
                    $"{prototype.ID} starts with {startingItem.Id}, which is not an autoinjector cartridge.");
            }
        }

        Assert.That(found, Is.Not.Empty, "No suit prototype has an injector compartment.");
        Assert.That(found, Does.Contain(KnownInjectorSuit));
    }
}
