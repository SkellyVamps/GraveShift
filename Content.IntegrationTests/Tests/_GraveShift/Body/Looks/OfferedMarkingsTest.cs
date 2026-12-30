// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// What windows and the random button offer, and what stays on characters without being offered.
/// </summary>
[TestOf(typeof(MarkingManager))]
[Parallelizable(ParallelScope.Self)] // One after the other, so that they share a server.
public sealed class OfferedMarkingsTest : GameTest
{
    private static readonly ProtoId<SpeciesPrototype> Hydrakin = "Hydrakin";
    private static readonly ProtoId<SpeciesPrototype> Resomi = "Resomi";
    private const string Bonemask = "BonemaskFlat";

    /// <summary>Everything random but the species and the markings.</summary>
    private const HumanoidCharacterProfile.RandomizeCfg Closed =
        HumanoidCharacterProfile.RandomizeCfg.Sex | HumanoidCharacterProfile.RandomizeCfg.Eyes | HumanoidCharacterProfile.RandomizeCfg.Skin;

    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;

    private async Task<T> Read<T>(Func<T> get)
    {
        var result = default(T)!;
        await Server.WaitPost(() => result = get());
        return result;
    }

    [Test]
    [Description("As before the change: hair and beards are offered to the species that have a number of them, other species only keep them.")]
    public async Task HairIsOfferedToTheSameSpecies()
    {
        var faults = await Read(() =>
        {
            var result = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                // Vox combs and wattles are on these layers, too, but count as something else.
                var limits = _markings.Looks.GetOldLimits(species.ID).Limits;
                foreach (var (layer, category) in new[] { (HumanoidVisualLayers.Hair, MarkingCategories.Hair), (HumanoidVisualLayers.FacialHair, MarkingCategories.FacialHair) })
                {
                    var before = limits.TryGetValue(category, out var limit) && limit > 0 && !UnseenLayers.Contains(species.ID, layer)
                        ? _markings.Markings.Values.Where(marking => marking.MarkingCategory == category && _markings.CanBeApplied(species.MarkingsGroup, species.Sexes[0], marking)).Select(marking => marking.ID)
                        : [];
                    var now = _markings.GetOfferedStyles(species, layer, species.Sexes[0]);
                    if (!before.ToHashSet().SetEquals(now))
                        result.Add($"{species.ID} {layer}: {string.Join(' ', before.Except(now))} -> {string.Join(' ', now.Except(before))}");
                }
            }

            return result;
        });
        Assert.That(faults, Is.Empty, string.Join('\n', faults));
    }

    [Test]
    [Description("Hair of a Hydrakin and the beard of a Resomi stay on characters that have them, but nobody can choose them.")]
    public async Task SomeStylesAreKeptButNotOffered()
    {
        foreach (var (species, layer) in new[] { (Hydrakin, HumanoidVisualLayers.Hair), (Resomi, HumanoidVisualLayers.FacialHair) })
        {
            var (allowed, offered, kept) = await Read(() =>
            {
                var sex = SProtoMan.Index(species).Sexes[0];
                var data = _markings.GetMarkingData(species).Values.Single(organ => organ.Layers.Contains(layer));
                var style = _markings.MarkingsByLayerAndGroupAndSex(layer, data.Group, sex).Keys.Where(id => id is not ("HairBald" or "FacialHairShaved")).Order(StringComparer.Ordinal).First();
                var looks = _markings.Looks.WithStyle(HumanoidCharacterAppearance.DefaultWithSpecies(species), species, layer, style, Color.Red);
                var valid = HumanoidCharacterAppearance.EnsureValid(looks, species, sex);
                // Also after another change in a window.
                return (style, _markings.GetOffered(species, layer, sex).Count, valid.GetMarking(layer)?.MarkingId.Id);
            });
            Assert.That(offered, Is.Zero, species.Id);
            Assert.That(kept, Is.EqualTo(allowed), species.Id);
        }
    }

    [Test]
    public async Task TheBonemaskIsOnlyOfferedToThoseWhoShowIt()
    {
        var (exists, species) = await Read(() => (_markings.Markings.ContainsKey(Bonemask),
            SProtoMan.EnumeratePrototypes<SpeciesPrototype>()
                .Where(species => species.Sexes.Any(sex => _markings.GetOffered(species, _markings.Markings[Bonemask].BodyPart, sex).ContainsKey(Bonemask)))
                .Select(species => species.ID)
                .ToList()));
        Assert.That(exists);
        Assert.That(species, Is.EqualTo(new[] { "Reptilian" }));
    }

    [Test]
    [Description("The random button puts at most one marking on a layer, only offered ones, on about three of ten. Everything else random gets no markings.")]
    public async Task RandomLooks()
    {
        var chances = 0;
        var placed = 0;
        var faults = await Read(() =>
        {
            var result = new List<string>();
            foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                var start = HumanoidCharacterProfile.DefaultWithSpecies(species.ID);
                for (var i = 0; i < 30; i++)
                {
                    var profile = HumanoidCharacterProfile.RandomInEditor(Closed | HumanoidCharacterProfile.RandomizeCfg.Markings, start);
                    var worn = profile.Appearance.Markings.Values.SelectMany(layers => layers).ToDictionary(layer => layer.Key, layer => layer.Value);
                    foreach (var (layer, markings) in worn)
                    {
                        var offered = _markings.GetOffered(species, layer, profile.Sex);
                        if (markings.Count > 1)
                            result.Add($"{species.ID}, {layer}: {markings.Count} markings");
                        result.AddRange(markings.Where(marking => !offered.ContainsKey(marking.MarkingId)).Select(marking => $"{species.ID}: {marking.MarkingId} isn't offered"));
                    }

                    foreach (var layer in Enum.GetValues<HumanoidVisualLayers>().Where(layer => !IsHair(layer) && _markings.GetOffered(species, layer, profile.Sex).Count > 0))
                    {
                        chances++;
                        placed += worn.GetValueOrDefault(layer)?.Count ?? 0;
                    }

                    var crew = HumanoidCharacterProfile.RandomWithSpecies(species.ID).Appearance.Markings.Values.SelectMany(layers => layers.Keys);
                    result.AddRange(crew.Where(layer => !IsHair(layer)).Select(layer => $"{species.ID}: random crew has a marking on {layer}"));
                    if (HumanoidCharacterProfile.RandomInEditor(Closed, profile).Appearance.Markings.Values.SelectMany(layers => layers).Where(layer => !IsHair(layer.Key)).Sum(layer => layer.Value.Count)
                        > worn.Where(layer => !IsHair(layer.Key)).Sum(layer => layer.Value.Count))
                        result.Add($"{species.ID}: a marking more with the lock closed");
                }
            }

            return result;
        });
        Assert.That(faults, Is.Empty, string.Join('\n', faults.Take(20)));
        Assert.That((double) placed / chances, Is.EqualTo(0.3).Within(0.05), $"{placed} of {chances}");

        static bool IsHair(HumanoidVisualLayers layer) => layer is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair;
    }
}
