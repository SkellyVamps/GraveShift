// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Vehicles;
using Content.Shared.Vehicle.Components;
using Robust.Client.GameObjects;
using Robust.Client.Graphics;

namespace Content.Goobstation.Client.Vehicles;

/// <summary>
/// GraveShift - The looks of <see cref="VehicleExtrasComponent"/>. Was the client half of Goob's own vehicle system.
/// </summary>
public sealed partial class VehicleExtrasVisualsSystem : EntitySystem
{
    [Dependency] private SharedAppearanceSystem _appearance = default!;
    [Dependency] private IEyeManager _eye = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();
        SubscribeLocalEvent<VehicleExtrasComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<VehicleExtrasComponent, MoveEvent>(OnMove);
    }

    private void OnAppearanceChange(Entity<VehicleExtrasComponent> ent, ref AppearanceChangeEvent args)
    {
        SpritePos(ent);

        if (args.Sprite == null
            || !_appearance.TryGetData(ent, VehicleVisuals.CanRun, out bool animated)
            || !_sprite.TryGetLayer((ent, args.Sprite), 0, out var layer, false))
            return;

        _sprite.LayerSetAutoAnimated(layer, animated);
    }

    private void OnMove(Entity<VehicleExtrasComponent> ent, ref MoveEvent args)
    {
        SpritePos(ent);
    }

    private void SpritePos(Entity<VehicleExtrasComponent> ent)
    {
        if (!TryComp<SpriteComponent>(ent, out var spriteComp))
            return;

        _sprite.SetDrawDepth((ent, spriteComp), (int)Content.Shared.DrawDepth.DrawDepth.Objects);

        if (ent.Comp.RenderOver == VehicleRenderOver.None)
            return;

        var dir = (Transform(ent).LocalRotation + _eye.CurrentEye.Rotation).GetCardinalDir();
        var renderOverFlag = dir switch
        {
            Direction.North => VehicleRenderOver.North,
            Direction.NorthEast => VehicleRenderOver.NorthEast,
            Direction.East => VehicleRenderOver.East,
            Direction.SouthEast => VehicleRenderOver.SouthEast,
            Direction.South => VehicleRenderOver.South,
            Direction.SouthWest => VehicleRenderOver.SouthWest,
            Direction.West => VehicleRenderOver.West,
            Direction.NorthWest => VehicleRenderOver.NorthWest,
            _ => VehicleRenderOver.None,
        };

        if ((ent.Comp.RenderOver & renderOverFlag) == renderOverFlag)
            _sprite.SetDrawDepth((ent, spriteComp), (int) Content.Shared.DrawDepth.DrawDepth.OverMobs);
    }
}
