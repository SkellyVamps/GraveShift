// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Movement.Components;
using Content.Shared.Silicons.Borgs;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Client.GameObjects;
using Robust.Client.ResourceManagement;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.TypeSerializers.Implementations;

namespace Content.Client.Silicons.Borgs;

/// <summary>
/// Client side logic for borg type switching. Sets up primarily client-side visual information.
/// </summary>
/// <seealso cref="SharedBorgSwitchableTypeSystem"/>
/// <seealso cref="BorgSwitchableTypeComponent"/>
public sealed partial class BorgSwitchableTypeSystem : SharedBorgSwitchableTypeSystem
{
    [Dependency] private BorgSystem _borgSystem = default!;
    [Dependency] private AppearanceSystem _appearance = default!;
    [Dependency] private SpriteSystem _sprite = default!;
    [Dependency] private IResourceCache _rescache = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<BorgSwitchableTypeComponent, AfterAutoHandleStateEvent>(AfterStateHandler);
        SubscribeLocalEvent<BorgSwitchableTypeComponent, ComponentStartup>(OnComponentStartup);
    }

    private void OnComponentStartup(Entity<BorgSwitchableTypeComponent> ent, ref ComponentStartup args)
    {
        UpdateEntityAppearance(ent);
    }

    private void AfterStateHandler(Entity<BorgSwitchableTypeComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        UpdateEntityAppearance(ent);
    }

    protected override void UpdateEntityAppearance(
        Entity<BorgSwitchableTypeComponent> entity,
        BorgTypePrototype prototype,
        BorgSubtypePrototype? subtypePrototype)
    {
        if (TryComp(entity, out SpriteComponent? sprite))
        {
            // Goob: a subtype's own RSI overrides the chassis RSI; subtypes without the body state
            // (e.g. the default ones) fall back to official's per-chassis RSI.
            Robust.Client.Graphics.RSI? rsi = null;
            if (subtypePrototype is not null
                && _rescache.TryGetResource(SpriteSpecifierSerializer.TextureRoot / subtypePrototype.SpritePath, out RSIResource? subtypeRsi)
                && subtypeRsi.RSI.TryGetState(prototype.SpriteBodyState, out _))
            {
                rsi = subtypeRsi.RSI;
            }
            else if (_rescache.TryGetResource(SpriteSpecifierSerializer.TextureRoot / prototype.SpriteBodyRsi, out RSIResource? typeRsi))
            {
                rsi = typeRsi.RSI;
            }

            var layers = new Dictionary<Enum, string>
            {
                { BorgVisualLayers.Body, prototype.SpriteBodyState },
                { BorgVisualLayers.LightStatus, prototype.SpriteToggleLightState }
            };

            if (rsi != null)
            {
                _sprite.SetBaseRsiWithLayers((entity, sprite), rsi, layers);

                // Goob: layers that carry their own RSI must follow the subtype too.
                _sprite.LayerSetRsi((entity, sprite), BorgVisualLayers.Body, rsi);
                _sprite.LayerSetRsi((entity, sprite), BorgVisualLayers.Light, rsi);
                _sprite.LayerSetRsi((entity, sprite), BorgVisualLayers.LightStatus, rsi);
            }
        }

        if (TryComp(entity, out BorgChassisComponent? chassis))
        {
            _borgSystem.SetMindStates(
                (entity.Owner, chassis),
                prototype.SpriteHasMindState,
                prototype.SpriteNoMindState);

            if (TryComp(entity, out AppearanceComponent? appearance))
            {
                // Queue update so state changes apply.
                _appearance.QueueUpdate(entity, appearance);
            }
        }

        base.UpdateEntityAppearance(entity, prototype, subtypePrototype); // Goob pass along subtypePrototype. No i don't know what the fuck happened here and im too tired to care.
    }
}
