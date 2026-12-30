// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.GameObjects;
using Robust.Shared.Network;

namespace Content.Goobstation.Common._GraveShift.VoiceChat;

/// <summary>
/// Puts voices on bodies. It is here because the code that makes and copies bodies cannot see the voice chat.
/// </summary>
public sealed partial class VoiceCharacterBodySystem : EntitySystem
{
    /// <summary>
    /// Gives a body the voice of a character. A character with the player's real voice needs nothing on its body.
    /// </summary>
    public void Set(EntityUid uid, VoiceProfile voice, bool speciesEffect, NetUserId? chosenBy = null)
    {
        voice = voice.Clamped();
        if (voice.IsNeutral && !speciesEffect)
        {
            RemComp<VoiceCharacterComponent>(uid);
            return;
        }

        var character = EnsureComp<VoiceCharacterComponent>(uid);
        character.Voice = voice;
        character.SpeciesEffect = speciesEffect;
        character.ChosenBy = chosenBy;
    }

    /// <summary>
    /// Call this when a player joins the round with their own character: it notes whose voice it is and tells the admins.
    /// </summary>
    public void Join(EntityUid uid, NetUserId player)
    {
        if (!TryComp<VoiceCharacterComponent>(uid, out var character))
            return;

        character.ChosenBy = player;
        var ev = new CharacterVoiceJoinedEvent(uid, character.Voice);
        RaiseLocalEvent(ref ev);
    }

    /// <summary>
    /// The target sounds like the source afterwards, also if that is the player's real voice.
    /// </summary>
    public void Copy(EntityUid source, EntityUid target)
    {
        if (source == target)
            return;

        if (TryComp<VoiceCharacterComponent>(source, out var voice))
            Set(target, voice.Voice, voice.SpeciesEffect, voice.ChosenBy);
        else
            RemComp<VoiceCharacterComponent>(target);
    }
}

/// <summary>
/// A player has joined the round with this character. Raised for everyone, not on the body.
/// </summary>
[ByRefEvent]
public readonly record struct CharacterVoiceJoinedEvent(EntityUid Body, VoiceProfile Voice);
