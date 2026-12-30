// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Atmos.Components;
using Content.Shared.Clothing.Components;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Nutrition.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.VoiceChat;

/// <summary>
/// The ready-made voices, the touches of the species and the kinds of masks and helmets.
/// </summary>
[TestOf(typeof(VoicePresetPrototype))]
public sealed class CharacterVoiceDataTest : GameTest
{
    [SidedDependency(Side.Server)] private ILocalizationManager _loc = default!;

    [Test]
    public async Task TheReadyMadeVoicesCanBePicked()
    {
        await Server.WaitAssertion(() =>
        {
            var presets = SProtoMan.EnumeratePrototypes<VoicePresetPrototype>().ToList();
            Assert.That(presets, Is.Not.Empty);
            Assert.That(presets.Select(preset => preset.Profile), Is.Unique);
            Assert.That(presets.Select(preset => preset.Order), Is.Unique);
            Assert.Multiple(() =>
            {
                foreach (var preset in presets)
                {
                    Assert.That(preset.Profile.IsNeutral, Is.False, preset.ID);
                    Assert.That(preset.Profile, Is.EqualTo(preset.Profile.Clamped()), $"{preset.ID} is outside the limits.");
                    Assert.That(_loc.HasString(preset.Name), Is.True, preset.ID);
                    Assert.That(VoicePresetPrototype.Find(SProtoMan, preset.Profile), Is.EqualTo(preset));
                }
            });
        });
    }

    [Test]
    public async Task EveryPlayableSpeciesWasThoughtOf()
    {
        // These add nothing: humans are what the others are compared with, and an IPC has a voice of its own.
        string[] without = ["Human", "IPC"];
        await Server.WaitAssertion(() =>
        {
            var listed = SProtoMan.EnumeratePrototypes<SpeciesVoicePrototype>().ToList();
            var playable = SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart).Select(species => species.ID);
            Assert.Multiple(() =>
            {
                Assert.That(playable.Except(without).Except(listed.Select(voice => voice.ID)), Is.Empty, "No touch was chosen for these.");
                foreach (var voice in listed)
                {
                    Assert.That(SProtoMan.HasIndex<SpeciesPrototype>(voice.ID), Is.True, $"There is no species {voice.ID}.");
                    Assert.That(voice.Colour, Is.Not.EqualTo(VoiceSpeciesColour.None), voice.ID);
                }
            });
        });
    }

    /// <summary>
    /// Everything that muffled a voice before there were kinds. What is missing sounds like cloth or like a helmet, which
    /// may be wrong.
    /// </summary>
    [Test]
    public async Task EveryMaskAndHelmetHasAKind()
    {
        await Server.WaitAssertion(() =>
        {
            var missing = new List<string>();
            var wrong = new List<string>();
            var kinds = new HashSet<VoiceCovering>();
            foreach (var prototype in SProtoMan.EnumeratePrototypes<EntityPrototype>())
            {
                if (!prototype.TryComp<ClothingComponent>(out var clothing, SEntMan.ComponentFactory))
                    continue;

                var closed = prototype.HasComp<IngestionBlockerComponent>(SEntMan.ComponentFactory);
                var muffles = closed && (clothing.Slots & (SlotFlags.MASK | SlotFlags.HEAD)) != 0 ||
                              (clothing.Slots & SlotFlags.HEAD) != 0 && prototype.HasComp<PressureProtectionComponent>(SEntMan.ComponentFactory);
                if (!muffles)
                    continue;

                if (prototype.TryComp<VoiceCoveringComponent>(out var covering, SEntMan.ComponentFactory) && covering.Kind != VoiceCovering.None)
                    kinds.Add(covering.Kind);
                else
                    missing.Add(prototype.ID);

                // Kinds are inherited, and some masks have a helmet for a parent.
                if (KindByName(prototype.Name) is { } expected && covering?.Kind != expected)
                    wrong.Add($"{prototype.ID} ({prototype.Name}): {covering?.Kind}");
            }

            Assert.That(missing, Is.Empty);
            Assert.That(wrong, Is.Empty, "These do not sound like what they are called.");
            Assert.That(kinds, Is.EquivalentTo(Enum.GetValues<VoiceCovering>().Where(kind => kind != VoiceCovering.None)));
        });
    }

    private static VoiceCovering? KindByName(string name)
    {
        if (Has("gas mask", "gasmask"))
            return VoiceCovering.GasMask;

        if (Has("plague"))
            return VoiceCovering.PlagueMask;

        if (Has("helmet"))
            return VoiceCovering.Helmet;

        return Has("hood", "bandana", "paper bag", "clown wig", "chef's hat") ? VoiceCovering.Cloth : null;

        bool Has(params string[] words)
        {
            return words.Any(word => name.Contains(word, StringComparison.OrdinalIgnoreCase));
        }
    }
}
