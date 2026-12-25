// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.Vehicles; // GraveShift
using Content.Goobstation.Shared.Vehicles.Clowncar;
using Robust.Client.Animations;
using Robust.Client.GameObjects;

namespace Content.Goobstation.Client.Vehicles.Clowncar;

public sealed partial class ClowncarSystem : SharedClowncarSystem
{
    // GraveShift - start
    private const string NormalState = "clowncar";
    private const string FireState = "clowncar_fire";
    private const string ToFireState = "clowncar_tofire";
    private const string FromFireState = "clowncar_fromfire";

    /// <summary>
    /// Length of both fire mode animations: 18 frames of 0.1 seconds.
    /// </summary>
    private const float FireModeTime = 1.8f;
    // GraveShift - end

    [Dependency] private AnimationPlayerSystem _animationPlayer = default!;
    [Dependency] private SpriteSystem _sprite = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ClowncarComponent, AppearanceChangeEvent>(OnAppearanceChange);
        SubscribeLocalEvent<ClowncarComponent, AnimationCompletedEvent>(OnAnimationCompleted);
    }

    private void OnAppearanceChange(EntityUid uid, ClowncarComponent component, ref AppearanceChangeEvent args)
    {
        // GraveShift
        if (args.Sprite != null)
            UpdateFireMode((uid, args.Sprite));
    }

    /// <summary>
    /// GraveShift - Folds the cannon out or in if the sprite does not show the current mode.
    /// </summary>
    private void UpdateFireMode(Entity<SpriteComponent> ent)
    {
        if (!AppearanceSystem.TryGetData<bool>(ent, ClowncarVisuals.FireModeEnabled, out var fireModeEnabled))
            return;

        if (!_sprite.LayerMapTryGet(ent.AsNullable(), ClowncarLayers.Base, out var baseLayerIdx, false))
            return;

        // One at a time. When it is over, this is checked again.
        if (_animationPlayer.HasRunningAnimation(ent, ToFireState) || _animationPlayer.HasRunningAnimation(ent, FromFireState))
            return;

        var showsFireMode = _sprite.LayerGetRsiState(ent.AsNullable(), baseLayerIdx).Name == FireState;
        if (showsFireMode == fireModeEnabled)
            return;

        if (fireModeEnabled)
            PlayAnimation(ent, ClowncarLayers.Base, ToFireState, FireState, FireModeTime);
        else
            PlayAnimation(ent, ClowncarLayers.Base, FromFireState, NormalState, FireModeTime);
    }

    private void OnAnimationCompleted(EntityUid uid, ClowncarComponent component, AnimationCompletedEvent args)
    {
        // GraveShift - start
        if (!args.Finished || args.Key is not (ToFireState or FromFireState))
            return;

        if (!TryComp<SpriteComponent>(uid, out var sprite))
            return;

        _sprite.LayerSetRsiState((uid, sprite), ClowncarLayers.Base, args.Key == ToFireState ? FireState : NormalState);
        // A parked car stands still.
        var animated = !AppearanceSystem.TryGetData<bool>(uid, VehicleState.Animated, out var moving) || moving;
        _sprite.LayerSetAutoAnimated((uid, sprite), ClowncarLayers.Base, animated);
        UpdateFireMode((uid, sprite));
        // GraveShift - end
    }

    private void PlayAnimation(EntityUid uid, ClowncarLayers layer, string state, string finalState, float animationTime)
    {
        if (_animationPlayer.HasRunningAnimation(uid, state))
            return;

        var animation = new Animation()
        {
            Length = TimeSpan.FromSeconds(animationTime),
            AnimationTracks =
            {
                new AnimationTrackSpriteFlick
                {
                    LayerKey = layer,
                    KeyFrames =
                    {
                        new AnimationTrackSpriteFlick.KeyFrame(state, 0f),
                        new AnimationTrackSpriteFlick.KeyFrame(finalState, animationTime)
                    }
                }
            }
        };

        _animationPlayer.Play(uid, animation, state);
    }
}

internal enum ClowncarLayers : byte
{
   Base
}
