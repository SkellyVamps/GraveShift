// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid; // Goob - Sex for Sounds
using Content.Shared.Speech.EntitySystems;
using Robust.Shared.Audio;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Shared.Speech.Components;

/// <summary>
///     Component required for entities to be able to do vocal emotions.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
// [Access(typeof(VocalSystem))] // GraveShift - disabled: Goob/DeltaV systems outside VocalSystem (CosmicCult, server VocalSystem) still write these fields
public sealed partial class VocalComponent : Component
{
    /// <summary>
    ///     Emote sounds prototype id for each sex (not gender).
    ///     Entities without <see cref="HumanoidComponent"/> considered to be <see cref="Sex.Unsexed"/>.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public Dictionary<Sex, ProtoId<EmoteSoundsPrototype>>? Sounds; // Goob/DeltaV - still used by CosmicCult and the server VocalSystem

    /// <summary>
    ///     GraveShift - emote sounds for each sex that replace the entity's own voice, such as those of special equipment.
    ///     Raise <see cref="SoundsChangedEvent"/> after a change.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public Dictionary<Sex, ProtoId<EmoteSoundsPrototype>>? SoundsOverride;

    //TODO: Wilhelm scream logic needs to be more generic
    /// <summary>
    /// Emote ID for screaming (for special scream)
    /// </summary>
    [DataField("screamId")]
    [AutoNetworkedField]
    public ProtoId<EmotePrototype> ScreamId = "Scream";

    /// <summary>
    /// Sound specifier for Special scream sounds
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public SoundSpecifier SpecialScream = new SoundPathSpecifier("/Audio/Voice/Human/wilhelm_scream.ogg"); // This is used as a default since everything that has this component has a rare chance to do the scream. Unique easter eggs can be specified

    /// <summary>
    /// Odds that screaming will be a Wilhelm scream
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public float SpecialScreamProbability = 0.0002f; // This is about 1/5000 probability

    [DataField("screamAction")]
    [AutoNetworkedField]
    public EntProtoId? ScreamAction = "ActionScream";

    [DataField]
    [AutoNetworkedField]
    public EntityUid? ScreamActionEntity; // Goob - keeps the scream action name

    // GraveShift - official names used by the shared VocalSystem (voice refactor). Goob uses ScreamAction above.
    /// <summary>
    /// Default Emote Action to grant
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public EntProtoId? EmoteAction = "ActionScream";

    [DataField]
    [AutoNetworkedField]
    public EntityUid? EmoteActionEntity;

    /// <summary>
    ///     Currently loaded emote sounds prototype, based on entity sex on humanoids.
    ///     Null if no valid prototype for entity sex was found.
    ///     Generally everything should have this set. This provides the sounds for Urists as well.
    /// </summary>
    [DataField]
    [AutoNetworkedField]
    public ProtoId<EmoteSoundsPrototype>? EmoteSounds;
}

/// <summary>
///     DeltaV: raised when the component's Sounds or SoundsOverride field changes.
/// </summary>
[ByRefEvent]
public record struct SoundsChangedEvent();
