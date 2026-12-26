// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Shared.Humanoid;

public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    ///     Sets the voice of a humanoid's emotes. A voice that its species does not offer becomes the usual one for its sex.
    /// </summary>
    /// <param name="uid">The humanoid mob's UID.</param>
    /// <param name="voice">The voice, or null for the usual one.</param>
    /// <param name="sync">Whether to immediately synchronize this to the humanoid mob, or not.</param>
    /// <param name="humanoid">Humanoid component of the entity</param>
    public void SetEmoteVoice(EntityUid uid,
        ProtoId<EmoteSoundsPrototype>? voice,
        bool sync = true,
        HumanoidAppearanceComponent? humanoid = null)
    {
        if (!Resolve(uid, ref humanoid))
            return;

        var oldVoice = humanoid.EmoteVoice;
        humanoid.EmoteVoice = GetValidEmoteVoice(humanoid.Species, humanoid.Sex, voice);

        var ev = new VoiceChangedEvent(oldVoice, humanoid.EmoteVoice);
        RaiseLocalEvent(uid, ref ev);

        if (sync)
            Dirty(uid, humanoid);
    }

    private ProtoId<EmoteSoundsPrototype>? GetValidEmoteVoice(ProtoId<SpeciesPrototype> species, Sex sex, ProtoId<EmoteSoundsPrototype>? voice)
    {
        if (!_proto.TryIndex(species, out var prototype))
            return null;

        if (voice is { } chosen && prototype.Voices.Contains(chosen))
            return chosen;

        return prototype.DefaultSoundsBySex[(int) sex];
    }

    /// <summary>
    ///     Characters that were exported before there was a voice get the usual one for their sex, not the masculine one.
    /// </summary>
    private void EnsureImportedVoice(DataNode export, HumanoidCharacterProfile profile)
    {
        if (export is MappingDataNode root
            && root.TryGet<MappingDataNode>("profile", out var node)
            && !node.Has("voice")
            && GetValidEmoteVoice(profile.Species, profile.Sex, null) is { } voice)
            profile.Voice = voice;
    }
}
