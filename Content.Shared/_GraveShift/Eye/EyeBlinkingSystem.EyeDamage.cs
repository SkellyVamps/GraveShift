// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Eye.Blinding.Components;
using Content.Shared.Eye.Blinding.Systems;
using Content.Shared.Mobs.Systems;
using Robust.Shared.Audio;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;

namespace Content.Shared.Eye.Blinking;

public abstract partial class EyeBlinkingSystem
{
    [Dependency] private INetManager _net = default!;
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private SharedAudioSystem _audio = default!;

    private static readonly EntProtoId ToggleAction = "ActionToggleEyes";
    private static readonly SoundSpecifier OpenSound = new SoundCollectionSpecifier("EyeOpen");
    private static readonly SoundSpecifier CloseSound = new SoundCollectionSpecifier("EyeClose");

    /// <summary>
    /// Goob's rule: people whose eye damage leaves them nearly blind can close their eyes. The button goes away, and
    /// the eyes open, once their eyes are better or they are blind for good. Those who could close their eyes anyway
    /// are left alone.
    /// </summary>
    public void UpdateEyesClosable(Entity<BlindableComponent?> blindable)
    {
        if (!_net.IsServer || !Resolve(blindable, ref blindable.Comp, false))
            return;

        EyeBlinkingQuery.TryComp(blindable, out var eyes);
        if (eyes is { EyeToggleAction: not null, ClosableFromDamage: false })
            return;

        var ev = new GetBlurEvent(blindable.Comp.EyeDamage);
        RaiseLocalEvent(blindable.Owner, ev);

        if (ev.Blur >= BlurryVisionComponent.MaxMagnitude && ev.Blur < blindable.Comp.MaxDamage)
        {
            if (eyes?.ClosableFromDamage == true)
                return;

            eyes ??= EnsureComp<EyeBlinkingComponent>(blindable);
            eyes.ClosableFromDamage = true;
            eyes.EyeToggleAction = ToggleAction;

            // The dead get the button when they are revived.
            if (!_mobState.IsDead(blindable))
                AddEyeAction((blindable, eyes), blindable);

            return;
        }

        if (eyes?.ClosableFromDamage != true)
            return;

        eyes.ClosableFromDamage = false;
        eyes.EyeToggleAction = null;
        _actions.RemoveAction(blindable.Owner, eyes.EyeToggleActionEntity);
        eyes.EyeToggleActionEntity = null;
        SetStatusFlag((blindable, eyes), BlinkStatus.EyesClosed, false);
        _blindable.UpdateIsBlind(blindable);
    }

    private void PlayToggleSound(Entity<EyeBlinkingComponent> ent, EntityUid performer)
    {
        var closed = (ent.Comp.Status & BlinkStatus.EyesClosed) != BlinkStatus.Normal;
        _audio.PlayLocal(closed ? CloseSound : OpenSound, performer, performer);
    }
}
