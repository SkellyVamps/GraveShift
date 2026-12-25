// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Shared.VoiceChat;

namespace Content.Goobstation.Shared._GraveShift.VoiceChat;

/// <summary>
/// The voices that can be picked, in the order they are offered.
/// </summary>
public static class VoiceDisguiseVoices
{
    /// <summary>
    /// What a disguiser uses until a voice is picked.
    /// </summary>
    public const VoiceEffect Default = VoiceEffect.Deep;

    /// <summary>
    /// For a disguiser. Radio and Muffled are left out, because one still recognises the person.
    /// </summary>
    public static readonly IReadOnlyList<VoiceEffect> ForDisguiser =
    [
        VoiceEffect.Robot,
        VoiceEffect.Alien,
        VoiceEffect.Abductor,
        VoiceEffect.Deep,
        VoiceEffect.High,
        VoiceEffect.Whisper,
    ];

    /// <summary>
    /// For someone with only an old voice mask.
    /// </summary>
    public static readonly IReadOnlyList<VoiceEffect> ForMask =
    [
        VoiceEffect.None,
        VoiceEffect.Robot,
        VoiceEffect.Alien,
        VoiceEffect.Abductor,
        VoiceEffect.Deep,
        VoiceEffect.High,
        VoiceEffect.Whisper,
        VoiceEffect.Radio,
        VoiceEffect.Muffled,
    ];

    /// <summary>
    /// What the player can pick from now. A disguiser counts before a mask.
    /// </summary>
    public static IReadOnlyList<VoiceEffect> For(VoiceDisguiseComponent disguise)
    {
        if (disguise.Available)
            return ForDisguiser;

        return disguise.MaskUnlocked ? ForMask : [];
    }

    /// <summary>
    /// The voice this choice gives with what the body carries now. The switch does not matter, so that an old mask on a
    /// body with a disguiser sounds as the panel says, whether the disguiser is on or off.
    /// </summary>
    public static VoiceEffect Picked(VoiceDisguiseComponent disguise)
    {
        return disguise.Available ? Resolve(disguise.Voice) : disguise.Voice;
    }

    /// <summary>
    /// The voice a disguiser gives with this choice.
    /// </summary>
    public static VoiceEffect Resolve(VoiceEffect picked)
    {
        foreach (var voice in ForDisguiser)
        {
            if (voice == picked)
                return picked;
        }

        return Default;
    }
}
