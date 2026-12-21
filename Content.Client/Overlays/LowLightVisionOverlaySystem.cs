using Content.Shared.Inventory.Events;
using Content.Shared.Overlays;
using Robust.Client.Graphics;

namespace Content.Client.Overlays;

/// <summary>
/// Shows/hides the <see cref="LowLightVisionOverlay"/> based on whether the observed
/// entity has a <see cref="LowLightVisionComponent"/> equipped.
/// </summary>
public sealed partial class LowLightVisionOverlaySystem : EquipmentHudSystem<LowLightVisionComponent>
{
    [Dependency] private IOverlayManager _overlayMan = default!;

    private LowLightVisionOverlay _overlay = default!;

    public override void Initialize()
    {
        base.Initialize();

        _overlay = new LowLightVisionOverlay();

        SubscribeLocalEvent<LowLightVisionComponent, AfterAutoHandleStateEvent>(OnHandleState);
    }

    protected override void UpdateInternal(RefreshEquipmentHudEvent<LowLightVisionComponent> component)
    {
        base.UpdateInternal(component);

        // Find the component with the lowest noise.
        LowLightVisionComponent? nvision = null;
        var bestNoise = float.MaxValue;
        foreach (var comp in component.Components)
        {
            if (!comp.Enabled)
                continue;

            var noise = comp.NoiseAmount * comp.NoiseMultiplier;
            if (noise < bestNoise)
            {
                nvision = comp;
                bestNoise = noise;
            }
        }

        // There is no active night vision components, so we disable the overlay.
        if (nvision == null)
        {
            DeactivateInternal();
            return;
        }

        _overlay.SetParameters(nvision.OverlayColor, nvision.LightingColor, nvision.NoiseAmount, nvision.NoiseMultiplier);

        if (!_overlayMan.HasOverlay<LowLightVisionOverlay>())
            _overlayMan.AddOverlay(_overlay);
    }

    protected override void DeactivateInternal()
    {
        base.DeactivateInternal();

        _overlayMan.RemoveOverlay(_overlay);
    }

    private void OnHandleState(Entity<LowLightVisionComponent> ent, ref AfterAutoHandleStateEvent args)
    {
        RefreshOverlay();
    }
}
