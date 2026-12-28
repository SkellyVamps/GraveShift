// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Diagnostics.CodeAnalysis;
using System.Linq;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Body;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Shared.Humanoid;

// Markings by layer, for everything in a round that shows, checks or changes them: mirrors, the window for admins, surgery,
// wagging and zombies.
public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    ///     Gets the markings on one layer, the one on top first. The list may be empty. False if there never were any. Only for
    ///     reading: change markings with the functions of this system.
    /// </summary>
    public bool TryGetMarkings(EntityUid uid, HumanoidVisualLayers layer, [NotNullWhen(true)] out IReadOnlyList<Marking>? markings)
    {
        markings = _layout.GetLayer(uid, layer);
        return markings != null;
    }

    /// <summary>
    ///     Replaces the markings on the given layers of the given organs and leaves the others alone. Allows markings of other
    ///     species and any number of them. Use <see cref="CheckMarkings"/> before if they come from a player.
    /// </summary>
    public void SetLayers(EntityUid uid, Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        if (!_visual.TryGatherMarkingsData(uid, null, out var profiles, out var data, out var worn))
            return;

        var others = HumanoidCharacterAppearance.CopyMarkings(worn);
        foreach (var (organ, layers) in markings)
        {
            if (!others.TryGetValue(organ, out var organMarkings))
                continue;

            foreach (var (layer, list) in layers)
                organMarkings[layer] = list;
        }

        var all = LooksConverter.Flatten(others);
        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        foreach (var (organ, layers) in markings)
        {
            if (!data.TryGetValue(organ, out var organData) || !profiles.TryGetValue(organ, out var profile))
                continue;

            foreach (var (layer, list) in layers)
            {
                if (!organData.Layers.Contains(layer))
                    continue;

                var before = worn[organ].GetValueOrDefault(layer);
                result.GetOrNew(organ)[layer] = list
                    .Where(marking => _markingManager.TryGetMarking(marking, out var prototype) && prototype.BodyPart == layer)
                    // What is worn already can have been painted, for example on a zombie.
                    .Select(marking => before?.Contains(marking) == true ? marking : FitColors(marking, layer, organData, profile, all))
                    .ToList();
            }
        }

        _layout.SetLayers(uid, result);
        RaiseMarkingsChanged(uid);
    }

    /// <summary>
    ///     What is left of the markings that a player asked for: only on these organs and layers, only what a window offers for the limb
    ///     or what the body wears there already, and nothing new above the limit. A layer that stays as it is isn't in the result.
    /// </summary>
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> CheckMarkings(EntityUid uid,
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> wanted,
        HashSet<ProtoId<OrganCategoryPrototype>> organs,
        HashSet<HumanoidVisualLayers> layers)
    {
        var result = new Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>>();
        if (!_visual.TryGatherMarkingsData(uid, null, out var profiles, out var data, out var worn))
            return result;

        foreach (var (organ, wantedLayers) in wanted)
        {
            if (!organs.Contains(organ) || !data.TryGetValue(organ, out var organData) || !profiles.TryGetValue(organ, out var profile))
                continue;

            foreach (var (layer, list) in wantedLayers)
            {
                if (!layers.Contains(layer) || !organData.Layers.Contains(layer))
                    continue;

                var before = worn[organ].GetValueOrDefault(layer) ?? new();
                var after = CheckLayer(list, before, layer, organData, profile.Sex);
                if (!after.SequenceEqual(before))
                    result.GetOrNew(organ)[layer] = after;
            }
        }

        return result;
    }

    private List<Marking> CheckLayer(List<Marking> wanted, List<Marking> before, HumanoidVisualLayers layer, OrganMarkingData data, Sex sex)
    {
        var offered = _markingManager.GetOffered(data.Group, data.Layers, layer, sex);
        var result = new List<Marking>();
        foreach (var marking in wanted)
        {
            var count = before.Count(other => other.MarkingId == marking.MarkingId);
            if (count == 0 && !offered.ContainsKey(marking.MarkingId)
                || result.Count(other => other.MarkingId == marking.MarkingId) >= Math.Max(count, 1)
                || !_markingManager.TryGetMarking(marking, out _))
            {
                continue;
            }

            // Only the game itself says that a marking doesn't count towards the limits.
            var forced = before.Any(other => other.MarkingId == marking.MarkingId && other.Forced);
            result.Add(_markingManager.Looks.FixColors(marking) with { Forced = forced });
        }

        // Somebody can wear more than the limit, and may keep it.
        if (_proto.Index(data.Group).Limits.GetValueOrDefault(layer) is not { } limit)
            return result;

        for (var i = result.Count - 1; i >= 0 && result.Count > limit.Limit; i--)
        {
            if (before.All(other => other.MarkingId != result[i].MarkingId))
                result.RemoveAt(i);
        }

        return result;
    }

    /// <summary>
    ///     The right number of colours, and those that the game sets itself. The same rules as in <see cref="LooksConverter.Dress"/>.
    /// </summary>
    private Marking FitColors(Marking marking, HumanoidVisualLayers layer, OrganMarkingData data, OrganProfileData profile, List<Marking> others)
    {
        marking = _markingManager.Looks.FixColors(marking);
        var prototype = _markingManager.Markings[marking.MarkingId];
        if (prototype.ForcedColoring)
        {
            return new Marking(marking.MarkingId, MarkingColoring.GetMarkingLayerColors(prototype, profile.SkinColor, profile.EyeColor, others))
            {
                Forced = marking.Forced,
            };
        }

        return _proto.Index(data.Group).Appearances.GetValueOrDefault(layer) is { MatchSkin: true } appearance
            ? marking.WithColor(profile.SkinColor.WithAlpha(appearance.LayerAlpha))
            : marking;
    }

    /// <summary>
    ///     Swaps markings on one layer for others. They keep their colours and their place.
    /// </summary>
    /// <param name="uid">The humanoid.</param>
    /// <param name="layer">The layer.</param>
    /// <param name="swap">Gives the new marking for an old one, or null to leave it.</param>
    public void SwapMarkings(EntityUid uid, HumanoidVisualLayers layer, Func<ProtoId<MarkingPrototype>, ProtoId<MarkingPrototype>?> swap)
    {
        _layout.ChangeEach(uid,
            (other, marking) =>
            {
                if (other != layer || swap(marking.MarkingId) is not { } id || !_markingManager.Markings.TryGetValue(id, out var prototype))
                    return marking;

                // As many colours as the new one needs. Those without an old one are white, as on every new marking.
                var colors = prototype.AsMarking().MarkingColors.Select((color, i) => i < marking.MarkingColors.Count ? marking.MarkingColors[i] : color);
                return new Marking(id, colors) { Forced = marking.Forced };
            });
        RaiseMarkingsChanged(uid);
    }

    /// <summary>
    ///     Gives all markings one colour, except those on some layers.
    /// </summary>
    public void SetMarkingsColor(EntityUid uid, Color color, params HumanoidVisualLayers[] except)
    {
        _layout.ChangeEach(uid, (layer, marking) => except.Contains(layer) ? marking : marking.WithColor(color));
    }

    /// <summary>
    ///     Gives all markings on some layers one colour, and also some others wherever they are.
    /// </summary>
    public void SetLayersColor(EntityUid uid, Color color, HashSet<HumanoidVisualLayers> layers, HashSet<ProtoId<MarkingPrototype>>? others = null)
    {
        _layout.ChangeEach(uid,
            (layer, marking) => layers.Contains(layer) || others?.Contains(marking.MarkingId) == true ? marking.WithColor(color) : marking);
    }

    /// <summary>
    ///     After the skin or the eyes got another colour: markings that always take theirs from the body, such as noses, follow. What the
    ///     player coloured stays, and so do hair and beard.
    /// </summary>
    public void FitForcedColors(EntityUid uid)
    {
        if (!TryGetColors(uid, out var skin, out var eyes))
            return;

        var worn = LooksConverter.Flatten(CopyMarkings(uid));
        _layout.ChangeEach(uid,
            (layer, marking) => layer is HumanoidVisualLayers.Hair or HumanoidVisualLayers.FacialHair
                || !_markingManager.TryGetMarking(marking, out var prototype)
                || !prototype.ForcedColoring
                    ? marking
                    : new Marking(marking.MarkingId, MarkingColoring.GetMarkingLayerColors(prototype, skin, eyes, worn)) { Forced = marking.Forced });
    }
}
