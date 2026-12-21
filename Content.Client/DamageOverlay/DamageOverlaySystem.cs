using Content.Shared.DamageOverlay;
using Content.Shared.Mobs.Systems;
using Robust.Client.Graphics;
using Robust.Client.Player;
using Robust.Shared.Player;

namespace Content.Client.DamageOverlay;

/// <inheritdoc />
public sealed partial class DamageOverlaySystem : SharedDamageOverlaySystem
{
    [Dependency] private IOverlayManager _overlayManager = default!;
    [Dependency] private IPlayerManager _player = default!;

    private DamageOverlay _overlay = default!;

    /// <inheritdoc />
    public override void Initialize()
    {
        base.Initialize();

        _overlay = new DamageOverlay();

        SubscribeNetworkEvent<MobThresholdChecked>(OnThresholdCheck); // Shitmed Change
    }

    // Shitmed Change - the server raises this network event (damage, wounds, pain, consciousness changes), recalculate locally like the old UI controller did
    private void OnThresholdCheck(MobThresholdChecked args, EntitySessionEventArgs session)
    {
        if (!TryGetEntity(args.Uid, out var entity)
            || _player.LocalEntity != entity
            || !TryComp<DamageOverlayComponent>(entity, out var overlay))
            return;

        UpdateOverlays((entity.Value, overlay));
    }

    [SubscribeLocalEvent]
    private void OnComponentShutdown(Entity<DamageOverlayComponent> entity, ref ComponentShutdown args)
    {
        if (_player.LocalEntity != entity)
            return;

        _overlayManager.RemoveOverlay(_overlay);
    }

    [SubscribeLocalEvent]
    private void OnPlayerAttached(Entity<DamageOverlayComponent> ent, ref LocalPlayerAttachedEvent args)
    {
        _overlayManager.AddOverlay(_overlay);
    }

    [SubscribeLocalEvent]
    private void OnPlayerDetached(LocalPlayerDetachedEvent args)
    {
        _overlayManager.RemoveOverlay(_overlay);
    }

    protected override void EnsureOverlay(Entity<DamageOverlayComponent> entity)
    {
        base.EnsureOverlay(entity);

        if (_player.LocalEntity != entity)
            return;

        if (!_overlayManager.HasOverlay<DamageOverlay>())
            _overlayManager.AddOverlay(_overlay);
    }
}
