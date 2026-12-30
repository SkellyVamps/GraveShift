// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Client.Body;
using Content.Shared.Humanoid;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Robust.Client.GameObjects;
using Robust.Shared.Prototypes;
using Robust.Shared.Utility;

namespace Content.Client.Humanoid;

// GraveShift - the limbs and markings are drawn from what is stored on the organs, see VisualBodySystem
public sealed class HumanoidAppearanceSystem : SharedHumanoidAppearanceSystem
{
    [Dependency] private readonly IPrototypeManager _prototypeManager = default!;
    [Dependency] private readonly SpriteSystem _sprite = default!;
    [Dependency] private readonly VisualBodySystem _visualBody = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<HumanoidAppearanceComponent, AfterAutoHandleStateEvent>(OnHandleState);
    }

    private void OnHandleState(EntityUid uid, HumanoidAppearanceComponent component, ref AfterAutoHandleStateEvent args)
    {
        UpdateSize((uid, component, Comp<SpriteComponent>(uid)));
        _visualBody.QueueRedraw(uid);
    }

    public void UpdateSprite(Entity<HumanoidAppearanceComponent, SpriteComponent> entity) // Goob edit - made public
    {
        UpdateSize(entity);
        _visualBody.Redraw(entity);
    }

    // Goobstation: port EE height/width sliders
    private void UpdateSize(Entity<HumanoidAppearanceComponent, SpriteComponent> entity)
    {
        var humanoidAppearance = entity.Comp1;
        if (!TryGetSpecies(entity, out var species)) // GraveShift
            return;

        var speciesPrototype = _prototypeManager.Index(species);

        humanoidAppearance.Height = Math.Clamp(humanoidAppearance.Height, speciesPrototype.MinHeight, speciesPrototype.MaxHeight);
        humanoidAppearance.Width = Math.Clamp(humanoidAppearance.Width, speciesPrototype.MinWidth, speciesPrototype.MaxWidth);

        _sprite.SetScale((entity, entity.Comp2), Vector2.One); // TODO: undo when engine PR gets merged to fix shimmering
    }

    /// <summary>
    ///     Loads a profile directly into a humanoid.
    /// </summary>
    /// <param name="uid">The humanoid entity's UID</param>
    /// <param name="profile">The profile to load.</param>
    /// <param name="humanoid">The humanoid entity's humanoid component.</param>
    /// <remarks>
    ///     This should not be used if the entity is owned by the server. The server will otherwise
    ///     override this with the appearance data it sends over.
    /// </remarks>
    public override void LoadProfile(EntityUid uid, HumanoidCharacterProfile? profile, HumanoidAppearanceComponent? humanoid = null)
    {
        if (profile == null || !Resolve(uid, ref humanoid))
            return;

        DebugTools.Assert(IsClientSide(uid));

        humanoid.PermanentlyHidden = new();
        humanoid.CustomBaseLayers = new();
        base.LoadProfile(uid, profile, humanoid);
        UpdateSprite((uid, humanoid, Comp<SpriteComponent>(uid)));
    }

    public override void SetLayerVisibility(
        Entity<HumanoidAppearanceComponent> ent,
        HumanoidVisualLayers layer,
        bool visible,
        SlotFlags? slot,
        ref bool dirty)
    {
        base.SetLayerVisibility(ent, layer, visible, slot, ref dirty);
        _visualBody.UpdateVisibility(ent);
    }
}
