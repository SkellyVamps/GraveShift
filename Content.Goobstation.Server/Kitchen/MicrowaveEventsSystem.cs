// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Kitchen.Components; // GraveShift - microwave moved to Shared
using Robust.Shared.Containers;
using Robust.Shared.Timing;

namespace Content.Goobstation.Server.Kitchen;

/// <summary>
/// Prevents automation taking items out of an active microwave.
/// Only exists because microwave supercode only prevents it in interaction, not attempt events.
/// </summary>
public sealed partial class MicrowaveEventsSystem : EntitySystem
{
    [Dependency] private IGameTiming _timing = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ActiveMicrowaveComponent, ContainerIsRemovingAttemptEvent>(OnRemoveAttempt);
    }

    private void OnRemoveAttempt(Entity<ActiveMicrowaveComponent> ent, ref ContainerIsRemovingAttemptEvent args)
    {
        // GraveShift - CookTimeRemaining was replaced by CookTimeEnd in the microwave refactor.
        // The microwave empties itself only after CookTimeEnd has passed, so that still works.
        if (_timing.CurTime <= ent.Comp.CookTimeEnd)
            args.Cancel();
    }
}
