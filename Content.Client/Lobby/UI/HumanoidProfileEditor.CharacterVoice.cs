// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Client.Lobby.UI;

/// <summary>
/// How the character sounds in voice chat. Nothing to do with <see cref="SetVoice"/>, which is for emotes, or with barks.
/// </summary>
public sealed partial class HumanoidProfileEditor
{
    private void InitializeCharacterVoice()
    {
        CharacterVoice.VoiceChanged += voice =>
        {
            Profile = Profile?.WithCharacterVoice(voice);
            UpdateCharacterVoiceDirty();
        };
        CharacterVoice.SpeciesEffectChanged += enabled =>
        {
            Profile = Profile?.WithSpeciesVoiceEffect(enabled);
            UpdateCharacterVoiceDirty();
        };
    }

    private void UpdateCharacterVoice()
    {
        CharacterVoice.SetCharacter(Profile, CharacterSlot);
    }

    // SetDirty draws every marking anew, which is too much for a slider that moves.
    private void UpdateCharacterVoiceDirty()
    {
        IsDirty = Profile != null && _preferencesManager.Preferences?.SelectedCharacter.MemberwiseEquals(Profile) != true;
    }
}
