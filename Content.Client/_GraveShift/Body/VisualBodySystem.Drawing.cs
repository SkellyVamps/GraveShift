// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client._GraveShift.Body;
using Content.Client.Eye.Blinking;
using Content.Shared._GraveShift.Body;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Body;

public sealed partial class VisualBodySystem
{
    [Dependency] private ClientEyeBlinkingSystem _blinking = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedHideableHumanoidLayersSystem _hideable = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;

    /// <summary>
    /// The organs whose markings are drawn first, in this order. The others follow by name.
    /// </summary>
    private static readonly ProtoId<OrganCategoryPrototype>[] DrawnFirst = ["Torso", "Groin", "Head", "Eyes"];

    private readonly HashSet<EntityUid> _bodiesToDraw = new();

    private void InitializeOwnDrawing()
    {
        SubscribeLocalEvent<ExtraVisualLayersComponent, AfterAutoHandleStateEvent>(OnExtraLayersState);
        InitializeLooseLimbs();
    }

    private void OnExtraLayersState(Entity<ExtraVisualLayersComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        if (CompOrNull<OrganComponent>(ent)?.Body is { } body)
            QueueRedraw(body);
    }

    public override void FrameUpdate(float frameTime)
    {
        base.FrameUpdate(frameTime);

        foreach (var body in _bodiesToDraw)
        {
            if (!TerminatingOrDeleted(body))
                Redraw(body);
        }

        _bodiesToDraw.Clear();
        DrawLooseLimbs();
    }

    /// <summary>
    /// Draws a body anew before the next picture is shown. Somebody who comes into sight has a dozen limbs that arrive one by
    /// one, and all of them need the whole body.
    /// </summary>
    public void QueueRedraw(EntityUid body)
    {
        _bodiesToDraw.Add(body);
    }

    /// <summary>
    /// Draws all limbs, their other pictures and all markings of a body anew, now.
    /// </summary>
    public void Redraw(EntityUid body)
    {
        if (!IsDrawnByOrgans(body) || !TryComp(body, out SpriteComponent? sprite))
            return;

        foreach (var organ in OrgansOf<VisualOrganComponent>(body))
            ApplyVisual(organ, body);

        DrawExtraLayers((body, sprite));
        RedrawMarkings(body);
    }

    /// <summary>
    /// Draws all markings of a body anew. Many pictures lie on the layer of another limb. If only one limb was drawn anew, the
    /// order would depend on which one changed last.
    /// </summary>
    public void RedrawMarkings(EntityUid body)
    {
        if (!IsDrawnByOrgans(body) || !TryComp(body, out SpriteComponent? sprite))
            return;

        var organs = OrgansOf<VisualOrganMarkingsComponent>(body);
        foreach (var organ in organs)
            RemoveMarkings(organ, (body, sprite));

        foreach (var organ in organs)
            ApplyMarkings(organ, (body, sprite));

        _blinking.UpdateEyelids(body);
    }

    /// <summary>
    /// The markings that are drawn on a body now, also those that are hidden.
    /// </summary>
    public IEnumerable<Marking> GetDrawnMarkings(EntityUid body)
    {
        foreach (var organ in OrgansOf<VisualOrganMarkingsComponent>(body))
        {
            foreach (var marking in organ.Comp.AppliedMarkings)
                yield return marking;
        }
    }

    /// <summary>
    /// Shows and hides what is drawn already, after clothes or something else changed what is seen.
    /// </summary>
    public void UpdateVisibility(EntityUid body)
    {
        if (!IsDrawnByOrgans(body) || !HasComp<SpriteComponent>(body))
            return;

        foreach (var organ in OrgansOf<VisualOrganComponent>(body))
        {
            if (organ.Comp.Layer is HumanoidVisualLayers layer)
                ShowLayer(body, layer);
        }

        if (TryComp(body, out DrawnLooksComponent? drawn))
        {
            foreach (var layer in drawn.ExtraLayers)
                ShowLayer(body, layer);
        }

        foreach (var organ in OrgansOf<VisualOrganMarkingsComponent>(body))
        {
            foreach (var marking in organ.Comp.AppliedMarkings)
            {
                if (_marking.TryGetMarking(marking, out var proto))
                    UpdateMarkingLayerVisibility(proto, body, IsMarkingShown(organ, body, proto));
            }
        }

        _blinking.UpdateEyelids(body);
    }

    private void ShowLayer(EntityUid body, HumanoidVisualLayers layer)
    {
        if (_sprite.LayerMapTryGet(body, layer, out var index, false))
            _sprite.LayerSetVisible(body, index, IsLayerShown(body, layer));
    }

    /// <summary>
    /// Whether a marking is shown on this body, or hidden by clothes, by something else, or because the groin is gone.
    /// </summary>
    public bool IsMarkingShown(EntityUid body, MarkingPrototype marking)
    {
        return IsLayerShown(body, marking.BodyPart);
    }

    private bool IsMarkingShown(Entity<VisualOrganMarkingsComponent> organ, EntityUid body, MarkingPrototype marking)
    {
        if (!IsLayerShown(body, marking.BodyPart))
            return false;

        // Some layers are hidden together with another one, such as what lies over a snout.
        foreach (var (layer, dependent) in organ.Comp.DependentHidingLayers)
        {
            if (dependent.Contains(marking.BodyPart) && layer is HumanoidVisualLayers hiding && _hideable.IsHiddenByClothes(body, hiding))
                return false;
        }

        return true;
    }

    private bool IsLayerShown(EntityUid body, HumanoidVisualLayers layer)
    {
        if (_humanoid.IsPermanentlyHidden(body, layer) || _hideable.IsHiddenByClothes(body, layer))
            return false;

        return !SharedBodySystem.IsTail(layer) || _body.HasGroin(body);
    }

    /// <summary>
    /// Not everything with limbs shows them. A drone or a cleaning robot has limbs and one picture of its own.
    /// </summary>
    private bool IsDrawnByOrgans(EntityUid body)
    {
        return HasComp<VisualBodyComponent>(body) || HasComp<HumanoidAppearanceComponent>(body);
    }

    /// <summary>
    /// The organs of a body in the order in which they are drawn.
    /// </summary>
    private List<Entity<T>> OrgansOf<T>(EntityUid body) where T : IComponent
    {
        var found = new List<(int Order, string Name, Entity<T> Organ)>();
        if (!TryComp(body, out BodyComponent? bodyComp) || bodyComp.Organs is not { } organs)
            return [];

        foreach (var uid in organs.ContainedEntities)
        {
            if (!TryComp(uid, out T? comp))
                continue;

            var category = CompOrNull<OrganComponent>(uid)?.Category;
            var order = category is { } known ? Array.IndexOf(DrawnFirst, known) : -1;
            found.Add((order < 0 ? DrawnFirst.Length : order, category?.Id ?? string.Empty, (uid, comp)));
        }

        return found.OrderBy(organ => organ.Order).ThenBy(organ => organ.Name, StringComparer.Ordinal).Select(organ => organ.Organ).ToList();
    }

    /// <summary>
    /// Finds or makes a layer of the body and clears what the picture that comes next doesn't overwrite.
    /// </summary>
    private bool TryPrepareLayer(EntityUid body, Enum layer, PrototypeLayerData data, out int index)
    {
        index = 0;
        if (!IsDrawnByOrgans(body) || !TryComp(body, out SpriteComponent? sprite))
            return false;

        index = _sprite.LayerMapReserve((body, sprite), layer);
        sprite.LayerSetShader(index, null, null);
        if (!HasPicture(data))
            _sprite.LayerSetRsiState((body, sprite), index, RSI.StateId.Invalid);
        return true;
    }

    private static bool HasPicture(PrototypeLayerData data)
    {
        return data.State != null || data.TexturePath != null;
    }

    /// <summary>
    /// Everything that official's picture of a limb doesn't have: special pictures and colours, more layers, shaders and what
    /// is hidden. Called after official's picture was drawn.
    /// </summary>
    private void ApplyOwnLook(Entity<VisualOrganComponent> organ, EntityUid target)
    {
        if (organ.Comp.Layer is not HumanoidVisualLayers layer)
            return;

        var color = CompOrNull<OwnColorComponent>(organ)?.Color ?? organ.Comp.Data.Color ?? Color.White;
        FinishLayer(target, layer, color);
    }

    /// <summary>
    /// Puts a special picture, colour and shader over what is on a layer, if this body has them, and shows or hides it.
    /// </summary>
    private void FinishLayer(EntityUid body, HumanoidVisualLayers layer, Color color)
    {
        if (!TryComp(body, out SpriteComponent? sprite) || !_sprite.LayerMapTryGet((body, sprite), layer, out var index, false))
            return;

        if (TryComp(body, out HumanoidAppearanceComponent? humanoid) && humanoid.CustomBaseLayers.TryGetValue(layer, out var custom))
        {
            if (custom.Id is { } id && ProtoMan.TryIndex(id, out var picture) && picture.BaseSprite is { } specifier)
                _sprite.LayerSetSprite((body, sprite), index, specifier);

            // The eyes always had the colour of the eyes, whatever was set here.
            if (layer != HumanoidVisualLayers.Eyes)
                color = custom.Color ?? color;

            if (custom.Shader is { } shader)
                sprite.LayerSetShader(index, shader);
        }

        _sprite.LayerSetColor((body, sprite), index, color);
        _sprite.LayerSetVisible((body, sprite), index, IsLayerShown(body, layer));
    }

    /// <summary>
    /// Draws the other pictures that limbs give to the body, and special pictures on layers that no limb has.
    /// </summary>
    private void DrawExtraLayers(Entity<SpriteComponent> body)
    {
        var limbs = OrgansOf<VisualOrganComponent>(body);
        var taken = limbs.Select(limb => limb.Comp.Layer).OfType<HumanoidVisualLayers>().ToHashSet();
        var drawn = new HashSet<HumanoidVisualLayers>();
        foreach (var limb in limbs)
        {
            if (!TryComp(limb, out ExtraVisualLayersComponent? extra))
                continue;

            foreach (var (layer, picture) in extra.Layers)
            {
                // Real eyes go before those painted on a head.
                if (taken.Contains(layer) || !drawn.Add(layer) || !TryPrepareLayer(body, layer, picture.Data, out var index))
                    continue;

                _sprite.LayerSetData(body.AsNullable(), index, picture.Data);
                FinishLayer(body, layer, ColorOf(picture, limb.Comp.Profile));
            }
        }

        if (TryComp(body, out HumanoidAppearanceComponent? humanoid) && humanoid.CustomBaseLayers.Count > 0)
        {
            // A layer without a picture belongs to the limb that takes its markings, and goes with it.
            var owned = OrgansOf<VisualOrganMarkingsComponent>(body).SelectMany(organ => organ.Comp.MarkingData.Layers).ToHashSet();
            foreach (var layer in humanoid.CustomBaseLayers.Keys)
            {
                if (taken.Contains(layer) || !owned.Contains(layer) || !drawn.Add(layer) || !TryPrepareLayer(body, layer, new PrototypeLayerData(), out _))
                    continue;

                FinishLayer(body, layer, limbs.FirstOrNull()?.Comp.Profile.SkinColor ?? Color.White);
            }
        }

        var looks = CompOrNull<DrawnLooksComponent>(body);
        if (looks == null && drawn.Count == 0)
            return;

        looks ??= AddComp<DrawnLooksComponent>(body);
        foreach (var layer in looks.ExtraLayers)
        {
            if (!drawn.Contains(layer) && !taken.Contains(layer))
                TryPrepareLayer(body, layer, new PrototypeLayerData(), out _);
        }

        looks.ExtraLayers = drawn;
    }

    private static Color ColorOf(ExtraLayer picture, OrganProfileData profile)
    {
        var own = picture.Data.Color ?? Color.White;
        if (picture.UseEyeColor)
            return profile.EyeColor;

        return picture.MatchSkin ? profile.SkinColor.WithAlpha(own.A) : own;
    }

    /// <summary>
    /// Whether this organ may put the marking on the body at all. Makes the place for it if need be.
    /// </summary>
    private bool MayDraw(Entity<VisualOrganMarkingsComponent> organ, EntityUid body, MarkingPrototype marking)
    {
        var own = organ.Comp.MarkingData.Layers.Contains(marking.BodyPart);

        // The tail of the torso. A groin carries a copy, see SharedBodySystem.ShowTailOnGroin.
        if (!own && SharedBodySystem.IsTail(marking.BodyPart) && CompOrNull<BodyPartComponent>(organ)?.PartType == BodyPartType.Groin)
            return false;

        if (_humanoid.TryGetSpecies(body, out var species) && _marking.GetMarkingData(species) is { Count: > 0 } known)
        {
            if (known.Values.All(data => data.Group != organ.Comp.MarkingData.Group))
            {
                var layers = known.Values.SelectMany(data => data.Layers).ToHashSet();

                // A limb of another species doesn't bring what nobody of this species can wear, such as hair on a human head.
                if (own && !layers.Contains(marking.BodyPart))
                    return false;

                // Somebody who looks like another species needs places that their own doesn't have.
                foreach (var layer in marking.Sprites.Select(picture => picture.Layer ?? marking.BodyPart).Where(layers.Contains))
                    _sprite.LayerMapReserve(body, layer);
            }
        }

        // The markings of painted eyes go with them when the head has got real ones.
        return !TryComp(organ, out ExtraVisualLayersComponent? extra)
            || !extra.Layers.ContainsKey(marking.BodyPart)
            || !OrgansOf<VisualOrganComponent>(body).Any(other => other.Comp.Layer.Equals(marking.BodyPart));
    }

    /// <summary>
    /// The pictures of a marking with their colours.
    /// </summary>
    private static List<(string Key, HumanoidVisualLayers Layer, MarkingLayerData Data, Color Color)> PicturesOf(Marking marking, MarkingPrototype proto)
    {
        var colors = new Dictionary<string, Color>();
        for (var i = 0; i < proto.Sprites.Count; i++)
            colors[proto.Sprites[i].GetLayerStateId()] = i < marking.MarkingColors?.Count ? marking.MarkingColors[i] : Color.White;

        foreach (var picture in proto.Sprites)
        {
            if (picture.ColorLink != null && colors.TryGetValue(picture.ColorLink, out var linked))
                colors[picture.GetLayerStateId()] = linked;
        }

        return proto.Sprites
            .Select(picture => (picture.GetLayerID(proto.ID), picture.Layer ?? proto.BodyPart, picture, colors[picture.GetLayerStateId()]))
            .ToList();
    }

    /// <summary>
    /// Puts the pictures of a marking on a body, each over its own layer. What is drawn first ends on top. A picture whose layer
    /// the body doesn't have is left out.
    /// </summary>
    private void DrawMarking(Entity<SpriteComponent> target, Marking marking, MarkingPrototype proto, bool visible, DisplacementData? displacement)
    {
        var places = new Dictionary<HumanoidVisualLayers, int>();
        foreach (var (key, layer, data, color) in PicturesOf(marking, proto))
        {
            var place = places[layer] = places.GetValueOrDefault(layer) + 1;
            if (!_sprite.LayerMapTryGet(target.AsNullable(), layer, out var under, false))
                continue;

            DrawPicture(target, key, data, color, under + place);
            _sprite.LayerSetVisible(target.AsNullable(), key, visible);

            if (displacement == null || !proto.CanBeDisplaced)
                continue;

            // It goes under the picture and takes one place more.
            var index = _sprite.LayerMapGet(target.AsNullable(), key);
            if (_displacement.TryAddDisplacement(displacement, target, index, key, out _))
                places[layer]++;
        }
    }

    private void DrawPicture(Entity<SpriteComponent> target, string key, MarkingLayerData data, Color color, int place)
    {
        if (!_sprite.LayerMapTryGet(target.AsNullable(), key, out _, false))
        {
            var index = _sprite.AddLayer(target.AsNullable(), data.Sprite, place);
            _sprite.LayerMapSet(target.AsNullable(), key, index);
        }

        _sprite.LayerSetColor(target.AsNullable(), key, color);
        if (data.Shader != null)
            target.Comp.LayerSetShader(key, data.Shader);
    }
}
