// SPDX-License-Identifier: MIT

using Content.Shared.GameTicking.Prototypes; // GraveShift
using Robust.Shared.Prototypes; // GraveShift

namespace Content.Server.GameTicking.Rules.Components;

[RegisterComponent, Access(typeof(SecretRuleSystem))]
public sealed partial class SecretRuleComponent : Component
{
    /// <summary>
    /// The gamerules that get added by secret.
    /// </summary>
    [DataField("additionalGameRules")]
    public HashSet<EntityUid> AdditionalGameRules = new();

    /// <summary>
    /// GraveShift - the mode that was picked, for the summary after the round.
    /// </summary>
    [DataField]
    public ProtoId<GamePresetPrototype>? Preset;
}
