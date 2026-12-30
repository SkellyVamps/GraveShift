// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Speech;
using Content.Shared.StatusIcon;
using Robust.Shared.GameStates;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// The voice disguise of a body: one setting and one switch for every disguiser it carries, and the voice that old voice
/// masks use. Only the server changes it, and only the player in the body is told: neither the component nor its id
/// reaches anyone else. It is added with the first disguiser or mask and then stays, so the setting comes back with the
/// next one.
/// </summary>
[RegisterComponent, NetworkedComponent, AutoGenerateComponentState]
public sealed partial class VoiceDisguiseComponent : Component
{
    public override bool SendOnlyToOwner => true;

    /// <summary>
    /// The body has a working disguiser: a radio with a listed channel, or the identity mask implant.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool Available;

    /// <summary>
    /// An active old voice mask lets the player pick a voice.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool MaskUnlocked;

    /// <summary>
    /// The player's switch. It keeps its position while there is no disguiser.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool On;

    /// <summary>
    /// The voice the player picked, for disguisers and masks alike.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public VoiceEffect Voice = VoiceEffect.None;

    /// <summary>
    /// The name the player typed. Without one, others see <see cref="RolledName"/>.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public string? FakeName;

    /// <summary>
    /// An ordinary made-up name.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public string RolledName = string.Empty;

    /// <summary>
    /// Typed text goes out without the speaker's accent while disguised.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public bool HideAccent = true;

    /// <summary>
    /// How typed text is said while disguised. Null is the ordinary way.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public ProtoId<SpeechVerbPrototype>? SpeechVerb;

    /// <summary>
    /// The icon beside the name in radio chat while disguised. Null is the one of a missing ID card.
    /// </summary>
    [ViewVariables, AutoNetworkedField]
    public ProtoId<JobIconPrototype>? JobIcon;

    /// <summary>
    /// Whether the player is disguised right now.
    /// </summary>
    [ViewVariables]
    public bool Active => Available && On;

    /// <summary>
    /// The name others hear and read while disguised.
    /// </summary>
    [ViewVariables]
    public string ShownName => FakeName ?? RolledName;

    /// <summary>
    /// The name the identity mask implant shows on the body now, or null. Server only.
    /// </summary>
    [ViewVariables]
    public string? ImplantName;

    /// <summary>
    /// The card the implant renamed, and the name it had. Server only.
    /// </summary>
    [ViewVariables]
    public EntityUid? RenamedCard;

    [ViewVariables]
    public string? CardName;
}
