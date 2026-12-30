// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.DoAfter; // GraveShift

namespace Content.Shared._Shitmed.DoAfter;

public sealed class GetDoAfterDelayMultiplierEvent(float multiplier = 1f, BodyPartSymmetry? targetBodyPartSymmetry = null, DoAfterArgs? doAfter = null) : EntityEventArgs, IBodyPartRelayEvent, IBoneRelayEvent
{
    public float Multiplier = multiplier;

    /// <summary>
    /// GraveShift: the action that is about to start, for systems that only change some of them.
    /// </summary>
    public readonly DoAfterArgs? DoAfter = doAfter;

    public BodyPartType TargetBodyPart => BodyPartType.Hand;

    public BodyPartSymmetry? TargetBodyPartSymmetry => targetBodyPartSymmetry;

    public bool RaiseOnParent => true;
}
