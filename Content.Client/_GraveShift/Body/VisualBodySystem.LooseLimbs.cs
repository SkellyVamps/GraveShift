// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Client._GraveShift.Body;
using Content.Shared._GraveShift.Body;
using Content.Shared.Body;
using Content.Shared.Body.Part;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.GameObjects;
using Robust.Shared.Containers;

namespace Content.Client.Body;

// Limbs that lie around. Official draws them with a second body around them, which we don't have.
public sealed partial class VisualBodySystem
{
    /// <summary>
    /// The layers of a body from the back to the front, as far as limbs that can come off have markings there. The others come last.
    /// </summary>
    private static readonly HumanoidVisualLayers[] BackToFront =
    [
        HumanoidVisualLayers.TailBehind, HumanoidVisualLayers.Groin, HumanoidVisualLayers.Head, HumanoidVisualLayers.Snout,
        HumanoidVisualLayers.Eyes, HumanoidVisualLayers.OverEyes, HumanoidVisualLayers.RArm, HumanoidVisualLayers.LArm,
        HumanoidVisualLayers.RLeg, HumanoidVisualLayers.LLeg, HumanoidVisualLayers.LFoot, HumanoidVisualLayers.RFoot,
        HumanoidVisualLayers.LHand, HumanoidVisualLayers.RHand, HumanoidVisualLayers.Face, HumanoidVisualLayers.TailBehindBackpack,
        HumanoidVisualLayers.TailOversuit, HumanoidVisualLayers.SnoutCover, HumanoidVisualLayers.FacialHair,
        HumanoidVisualLayers.HeadSide, HumanoidVisualLayers.Hair, HumanoidVisualLayers.HeadTop, HumanoidVisualLayers.Tail,
    ];

    private readonly HashSet<EntityUid> _limbsToDraw = new();

    private void InitializeLooseLimbs()
    {
        SubscribeLocalEvent<VisualOrganComponent, ComponentStartup>(OnLimbStartup);
        SubscribeLocalEvent<VisualOrganComponent, EntInsertedIntoContainerMessage>(OnPutIntoLimb);
        SubscribeLocalEvent<VisualOrganComponent, EntRemovedFromContainerMessage>(OnTakenFromLimb);
    }

    // The markings of what a loose limb carries are drawn on the limb.
    private void OnPutIntoLimb(Entity<VisualOrganComponent> ent, ref EntInsertedIntoContainerMessage args)
    {
        QueueLooseLimb(ent);
    }

    private void OnTakenFromLimb(Entity<VisualOrganComponent> ent, ref EntRemovedFromContainerMessage args)
    {
        QueueLooseLimb(ent);
    }

    private void OnLimbStartup(Entity<VisualOrganComponent> ent, ref ComponentStartup args)
    {
        QueueLooseLimb(ent);
    }

    /// <summary>
    /// Draws a limb anew before the next picture is shown, if it is in no body then.
    /// </summary>
    private void QueueLooseLimb(EntityUid limb)
    {
        _limbsToDraw.Add(limb);
    }

    private void DrawLooseLimbs()
    {
        // What a limb carries is seen on the limb.
        foreach (var uid in _limbsToDraw.ToArray())
        {
            if (!TerminatingOrDeleted(uid) && _body.GetSeveredHolder(uid) is { } holder)
                _limbsToDraw.Add(holder);
        }

        foreach (var uid in _limbsToDraw)
        {
            if (TryComp(uid, out VisualOrganComponent? organ) && TryComp(uid, out BodyPartComponent? part)
                && TryComp(uid, out SpriteComponent? sprite) && CompOrNull<OrganComponent>(uid)?.Body == null)
                DrawLooseLimb((uid, organ, part, sprite));
        }

        _limbsToDraw.Clear();
    }

    private void DrawLooseLimb(Entity<VisualOrganComponent, BodyPartComponent, SpriteComponent> limb)
    {
        var sprite = new Entity<SpriteComponent>(limb, limb.Comp3);
        if (!_sprite.LayerExists(sprite.AsNullable(), 0))
            return;

        // A prosthetic keeps the picture of the item, and so does the limb of a cyborg or an animal that never was on a character.
        if (!HasComp<OwnColorComponent>(limb) && (limb.Comp1.Data.State != null || limb.Comp1.Profile != new OrganProfileData()))
        {
            if (limb.Comp1.Data.State != null)
                _sprite.LayerSetData(sprite.AsNullable(), 0, limb.Comp1.Data);
            _sprite.LayerSetColor(sprite.AsNullable(), 0, limb.Comp1.Data.Color ?? Color.White);
            _sprite.LayerSetVisible(sprite.AsNullable(), 0, true);
        }

        var drawn = CompOrNull<DrawnLooksComponent>(limb);
        foreach (var key in drawn?.MarkingPictures ?? [])
            _sprite.RemoveLayer(sprite.AsNullable(), key, false);

        var pictures = MarkingsOn(limb)
            .SelectMany(marking => _marking.TryGetMarking(marking, out var proto) ? PicturesOf(marking, proto) : [])
            .DistinctBy(picture => picture.Key)
            .OrderBy(picture => Array.IndexOf(BackToFront, picture.Layer) is var place and >= 0 ? place : BackToFront.Length)
            .ToList();
        if (drawn == null && pictures.Count == 0)
            return;

        // Right over the limb, so that wounds stay on top.
        for (var i = 0; i < pictures.Count; i++)
            DrawPicture(sprite, pictures[i].Key, pictures[i].Data, pictures[i].Color, i + 1);

        drawn ??= AddComp<DrawnLooksComponent>(limb);
        drawn.MarkingPictures = pictures.Select(picture => picture.Key).ToList();
    }

    /// <summary>
    /// The markings on a loose limb, also those of the eyes in a head and of the hand on an arm. The last ones lie on top.
    /// </summary>
    private List<Marking> MarkingsOn(Entity<VisualOrganComponent, BodyPartComponent, SpriteComponent> limb)
    {
        var markings = new List<Marking>();
        if (TryComp(limb, out VisualOrganMarkingsComponent? own))
            markings.AddRange(own.Markings.OrderBy(layer => layer.Key).SelectMany(layer => layer.Value));

        if (limb.Comp2.ToHumanoidLayers() is { } place)
        {
            // The legs also hang on the groin, but aren't seen on it.
            var shown = HumanoidVisualLayersExtension.Sublayers(place).ToHashSet();
            foreach (var uid in _body.GetHeldBySevered(limb))
            {
                if (TryComp(uid, out VisualOrganMarkingsComponent? others))
                    markings.AddRange(others.Markings.Where(layer => shown.Contains(layer.Key)).OrderBy(layer => layer.Key).SelectMany(layer => layer.Value));
            }
        }

        // On a body, what is drawn first ends on top.
        markings.Reverse();
        return markings;
    }
}
