// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Client.Body;
using Content.Shared._GraveShift.Eye;
using Content.Shared.Body;
using Content.Shared.Eye.Blinking;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;
using Robust.Shared.Utility;

namespace Content.Client.Eye.Blinking;

// The eyelids of characters. They follow what is drawn: the eyes decide the picture. The colour is that of the head, or of a marking
// that paints the whole face. So nothing has to be sent, and it doesn't matter whether the eyes are an organ, painted on the head or
// copied from somebody else.
public sealed partial class ClientEyeBlinkingSystem
{
    [Dependency] private MarkingManager _markings = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;
    [Dependency] private VisualBodySystem _visualBody = default!;

    private readonly Dictionary<(ResPath File, string State), EyelidsPrototype> _eyelids = new();

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<PrototypesReloadedEventArgs>(OnPrototypesReloaded);
        LoadEyelids();
    }

    private void OnPrototypesReloaded(PrototypesReloadedEventArgs args)
    {
        if (args.WasModified<EyelidsPrototype>())
            LoadEyelids();
    }

    private void LoadEyelids()
    {
        _eyelids.Clear();
        foreach (var eyelids in ProtoMan.EnumeratePrototypes<EyelidsPrototype>())
            _eyelids[(SpriteSpecifierSerializer.TextureRoot / eyelids.Eyes.RsiPath, eyelids.Eyes.RsiState)] = eyelids;
    }

    /// <summary>
    /// Whether the eyes of somebody who doesn't blink are closed. Dying alone doesn't close them.
    /// </summary>
    private static bool IsClosed(BlinkStatus status)
    {
        return (status & ~BlinkStatus.Dead) != BlinkStatus.Normal;
    }

    /// <summary>
    /// Brings the eyelids up to date after a character was drawn anew.
    /// </summary>
    public void UpdateEyelids(EntityUid body)
    {
        if (!EyeBlinkingQuery.TryComp(body, out var comp))
            return;

        var ent = new Entity<EyeBlinkingComponent>(body, comp);
        if (!TakeEyelidsFromEyes(ent))
            return;

        // The markings were drawn anew, maybe on the wrong side of the eyelids.
        if (comp.LastEyelidsSprite != comp.EyelidsSprite || FindCover(ent, body) != null)
        {
            comp.LastEyelidsSprite = comp.EyelidsSprite;
            comp.LastEyelidsColor = comp.EyelidsColor;
            InitEyeBlinking(ent, body);
        }
        else if (comp.LastEyelidsColor != comp.EyelidsColor)
        {
            comp.LastEyelidsColor = comp.EyelidsColor;
            UpdateEyelidsColor(ent, body);
        }
    }

    /// <summary>
    /// Finds the eyelids that fit the eyes of a character. Returns false for other creatures, which have their own.
    /// </summary>
    private bool TakeEyelidsFromEyes(Entity<EyeBlinkingComponent> ent)
    {
        // Characters in windows keep still.
        if (!HasComp<VisualBodyComponent>(ent) || IsClientSide(ent) || !_spriteQuery.TryComp(ent, out var sprite))
            return false;

        ent.Comp.EyelidsSprite = null;
        ent.Comp.EyelidsColor = null;
        if (FindEyelids((ent, sprite)) is not { } eyelids
            || !_sprite.TryGetLayer((ent, sprite), HumanoidVisualLayers.Head, out var head, false))
            return true;

        var brightness = ent.Comp.BlinkSkinColorMultiplier;
        if (_humanoid.TryGetSpecies(ent, out var species))
        {
            if (eyelids.NotOn.Contains(species))
                return true;

            brightness = eyelids.Brightness.GetValueOrDefault(species, brightness);
        }

        var skin = head.Color;
        var highest = -1;
        foreach (var marking in _visualBody.GetDrawnMarkings(ent))
        {
            if (eyelids.NotWith.Contains(marking.MarkingId))
                return true;

            // The highest one that is shown is the face that everybody sees.
            if (FindFace((ent, sprite), eyelids, marking) is not { } face || face <= highest)
                continue;

            highest = face;
            skin = sprite.LayerData[face].Color;
        }

        ent.Comp.EyelidsSprite = eyelids.Eyelids;
        ent.Comp.EyelidsColor = new Color(skin.R * brightness, skin.G * brightness, skin.B * brightness);
        return true;
    }

    /// <summary>
    /// The picture of a marking that gives the eyelids their colour, or null if it has none or doesn't show it now.
    /// </summary>
    private int? FindFace(Entity<SpriteComponent> body, EyelidsPrototype eyelids, Marking marking)
    {
        if (!eyelids.ColorFrom.TryGetValue(marking.MarkingId, out var state) || !_markings.TryGetMarking(marking, out var proto))
            return null;

        foreach (var picture in proto.Sprites)
        {
            if (picture.Sprite.RsiState == state
                && _sprite.LayerMapTryGet(body.AsNullable(), picture.GetLayerID(proto.ID), out var index, false)
                && body.Comp.LayerData[index].Visible)
                return index;
        }

        return null;
    }

    private EyelidsPrototype? FindEyelids(Entity<SpriteComponent> body)
    {
        if (!_sprite.TryGetLayer(body.AsNullable(), HumanoidVisualLayers.Eyes, out var eyes, false)
            || !eyes.Visible
            || eyes.ActualRsi is not { } file
            || eyes.State.Name is not { } state)
            return null;

        return _eyelids.GetValueOrDefault((file.Path, state));
    }

    /// <summary>
    /// The lowest picture of a marking that covers the eyelids, or null if there is none.
    /// </summary>
    private int? FindCover(Entity<EyeBlinkingComponent> ent, EntityUid body)
    {
        if (ent.Comp.EyelidsSprite == null || !_spriteQuery.TryComp(body, out var sprite) || FindEyelids((body, sprite)) is not { } eyelids)
            return null;

        int? lowest = null;
        foreach (var marking in _visualBody.GetDrawnMarkings(body))
        {
            if (!eyelids.CoveredBy.Contains(marking.MarkingId) || !_markings.TryGetMarking(marking, out var proto))
                continue;

            foreach (var picture in proto.Sprites)
            {
                if (_sprite.LayerMapTryGet((body, sprite), picture.GetLayerID(proto.ID), out var index, false) && !(lowest <= index))
                    lowest = index;
            }
        }

        return lowest;
    }

    /// <summary>
    /// The layer right under the eyelids. Takes the old eyelids away, because they would shift it.
    /// </summary>
    private int FindPlace(Entity<EyeBlinkingComponent> ent, EntityUid body, int usual)
    {
        if (!HasComp<VisualBodyComponent>(body) || !_spriteQuery.TryComp(body, out var sprite))
            return usual;

        foreach (var eyelid in ent.Comp.Eyelids)
            _sprite.RemoveLayer((body, sprite), eyelid.LayerKey, false);

        ent.Comp.Eyelids.Clear();
        return FindCover(ent, body) - 1 ?? _sprite.LayerMapGet((body, sprite), HumanoidVisualLayers.Eyelids);
    }
}
