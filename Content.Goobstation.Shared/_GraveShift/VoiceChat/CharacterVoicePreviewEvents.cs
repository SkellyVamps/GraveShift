// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// Client to server: let me listen to this character's voice, or change it while I listen. Only in the lobby.
/// While it runs, only the player hears what they say.
/// </summary>
/// <remarks>
/// The server takes only a few of these in a second. During a preview it keeps the last of the others and takes that one a
/// little later. Every request to start is answered, with <see cref="CharacterVoicePreviewStartedEvent"/> or
/// <see cref="CharacterVoicePreviewEndedEvent"/>. Changes are not answered, and do nothing once the preview is over.
/// </remarks>
[Serializable, NetSerializable]
public sealed class CharacterVoicePreviewRequestEvent(
    VoiceProfile voice,
    ProtoId<SpeciesPrototype> species,
    bool speciesEffect,
    bool start) : EntityEventArgs
{
    public readonly VoiceProfile Voice = voice;
    public readonly ProtoId<SpeciesPrototype> Species = species;
    public readonly bool SpeciesEffect = speciesEffect;

    /// <summary>
    /// The player pressed the button to listen. False for a change of the voice while they listen.
    /// </summary>
    public readonly bool Start = start;
}

/// <summary>
/// Client to server: stop listening. Send this when the character editor closes too.
/// </summary>
[Serializable, NetSerializable]
public sealed class CharacterVoicePreviewStopEvent : EntityEventArgs;

/// <summary>
/// Server to client: from now on only you hear yourself.
/// </summary>
[Serializable, NetSerializable]
public sealed class CharacterVoicePreviewStartedEvent(TimeSpan duration) : EntityEventArgs
{
    /// <summary>
    /// It ends by itself after this long. Shorter than usual if it was running already.
    /// </summary>
    public readonly TimeSpan Duration = duration;
}

/// <summary>
/// Server to client: the preview is over or did not start, so others hear you again.
/// </summary>
[Serializable, NetSerializable]
public sealed class CharacterVoicePreviewEndedEvent(CharacterVoicePreviewEnd reason) : EntityEventArgs
{
    public readonly CharacterVoicePreviewEnd Reason = reason;
}

[Serializable, NetSerializable]
public enum CharacterVoicePreviewEnd : byte
{
    /// <summary>The player asked for it.</summary>
    Stopped,

    TimeUp,

    /// <summary>The player joined the round or got a body.</summary>
    LeftLobby,

    /// <summary>Voice chat or the voices of characters were switched off.</summary>
    SwitchedOff,

    /// <summary>It did not start: too many requests, or the player is not in the lobby.</summary>
    Refused,
}
