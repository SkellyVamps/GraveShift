using Content.Client.Body; // GraveShift
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Robust.Client.GameObjects;

namespace Content.Client.Humanoid;

/// <inheritdoc />
public sealed partial class HideableHumanoidLayersSystem : SharedHideableHumanoidLayersSystem
{
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private VisualBodySystem _visualBody = default!; // GraveShift

    [Dependency] private EntityQuery<VisualOrganComponent> _visualOrganQuery = default!;

    /// <inheritdoc />
    public override void SetLayerOcclusion(
        Entity<HideableHumanoidLayersComponent?> ent,
        HumanoidVisualLayers layer,
        bool visible,
        SlotFlags source)
    {
        base.SetLayerOcclusion(ent, layer, visible, source);

        if (Resolve(ent, ref ent.Comp))
            UpdateSprite((ent, ent.Comp));
    }

    [SubscribeLocalEvent]
    private void OnComponentStartup(Entity<HideableHumanoidLayersComponent> ent, ref ComponentStartup args)
    {
        UpdateSprite(ent);
    }

    [SubscribeLocalEvent]
    private void OnOrganInserted(Entity<HideableHumanoidLayersComponent> ent, ref OrganInsertedIntoEvent args)
    {
        if (_visualOrganQuery.HasComp(args.Organ))
            UpdateSprite(ent);
    }

    [SubscribeLocalEvent]
    private void OnOrganRemoved(Entity<HideableHumanoidLayersComponent> ent, ref OrganRemovedFromEvent args)
    {
        if (_visualOrganQuery.HasComp(args.Organ))
            UpdateSprite(ent);
    }

    [SubscribeLocalEvent]
    private void OnHandleState(Entity<HideableHumanoidLayersComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateSprite(ent);
    }

    private void UpdateSprite(Entity<HideableHumanoidLayersComponent> ent)
    {
        // Reset old hidden layers if they aren't in our new set.
        foreach (var item in ent.Comp.LastHiddenLayers)
        {
            if (ent.Comp.HiddenLayers.ContainsKey(item))
                continue;

            var evt = new HumanoidLayerVisibilityChangedEvent(item, true);
            RaiseLocalEvent(ent, ref evt);

            if (!_sprite.LayerMapTryGet(ent.Owner, item, out var index, false)) // GraveShift - not every species has every layer
                continue;

            _sprite.LayerSetVisible(ent.Owner, index, true);
        }

        // Accumulate new hidden set in here.
        var actualHiddenLayers = new HashSet<HumanoidVisualLayers>(ent.Comp.HiddenLayers.Count);

        // Handle hiding our new layers - handlers must set ShouldHide true to hide the layer.
        foreach (var item in ent.Comp.HiddenLayers.Keys)
        {
            if (ent.Comp.LastHiddenLayers.Contains(item))
            {
                actualHiddenLayers.Add(item);
                continue;
            }

            var evt = new HumanoidLayerVisibilityChangedEvent(item, false);
            RaiseLocalEvent(ent, ref evt);

            // GraveShift start - the markings are hidden too if the body has no such layer
            if (!evt.ShouldHide)
                continue;

            actualHiddenLayers.Add(item);
            if (_sprite.LayerMapTryGet(ent.Owner, item, out var index, false))
                _sprite.LayerSetVisible(ent.Owner, index, false);
            // GraveShift end
        }

        ent.Comp.LastHiddenLayers = actualHiddenLayers;
        _visualBody.UpdateVisibility(ent); // GraveShift - a layer can also be hidden by something else
    }
}
