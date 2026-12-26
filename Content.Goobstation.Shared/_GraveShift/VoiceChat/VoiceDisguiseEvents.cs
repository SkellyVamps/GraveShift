// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.VoiceChat;
using Content.Shared.Speech;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// Client to server: switch the disguise on or off. It carries the wanted position, so that two quick presses cannot end
/// up the wrong way round. This and the other requests are about the player's own body.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceDisguiseToggleEvent(bool on) : EntityEventArgs
{
    public readonly bool On = on;
}

/// <summary>
/// Client to server: pick one of <see cref="VoiceDisguiseVoices"/>.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceDisguiseSetVoiceEvent(VoiceEffect voice) : EntityEventArgs
{
    public readonly VoiceEffect Voice = voice;
}

/// <summary>
/// Client to server: the name others see. Empty goes back to the made-up one.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceDisguiseSetNameEvent(string name) : EntityEventArgs
{
    public readonly string Name = name;
}

/// <summary>
/// Client to server: how typed text looks while disguised. All three values at once.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceDisguiseSetStyleEvent(
    bool hideAccent,
    ProtoId<SpeechVerbPrototype>? speechVerb,
    ProtoId<JobIconPrototype>? jobIcon) : EntityEventArgs
{
    public readonly bool HideAccent = hideAccent;
    public readonly ProtoId<SpeechVerbPrototype>? SpeechVerb = speechVerb;
    public readonly ProtoId<JobIconPrototype>? JobIcon = jobIcon;
}

/// <summary>
/// Client to server: start or stop the test, in which only the speaker hears their own changed voice.
/// Server to client: whether the test runs now. It answers every request to start one, and tells when a test ends, whoever
/// ended it.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceDisguiseTestEvent(bool testing) : EntityEventArgs
{
    public readonly bool Testing = testing;
}

/// <summary>
/// Server to one client: open the voice panel at the disguiser, because the player used the action of the identity mask
/// implant.
/// </summary>
[Serializable, NetSerializable]
public sealed class VoiceDisguiseOpenEvent : EntityEventArgs;
