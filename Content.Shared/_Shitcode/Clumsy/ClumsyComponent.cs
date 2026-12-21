// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.StatusEffectNew.Components;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Clumsy;

/// <summary>
/// Goob - official replaced ClumsyComponent with clumsy status effects (#45262).
/// Goob code still uses this component as a "this is a clown" marker (clown car, lawbringer, traitor clumsy removal)
/// and to make things clumsy from YAML (implants, devil clauses, lobotomy, wizard spells...).
/// While it exists it keeps <see cref="StatusEffect"/> applied, like PermanentStatusEffectsComponent.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
[Access(typeof(ClumsyMarkerSystem))]
public sealed partial class ClumsyComponent : Component
{
    /// <summary>
    /// Clumsy status effect applied while this component exists.
    /// Null if the entity is a clown in name only (e.g. clumsiness removed for antags).
    /// </summary>
    [DataField, AutoNetworkedField]
    public EntProtoId<StatusEffectComponent>? StatusEffect = "StatusEffectClumsyClown";
}
