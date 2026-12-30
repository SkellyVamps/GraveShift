// SPDX-License-Identifier: AGPL-3.0-or-later

namespace Content.Shared.Preferences;

public sealed partial class HumanoidCharacterProfile
{
    /// <summary>
    /// For the random button of the character editor: like <see cref="Random(RandomizeCfg, HumanoidCharacterProfile)"/>, but also
    /// with random markings if their lock is open.
    /// </summary>
    public static HumanoidCharacterProfile RandomInEditor(RandomizeCfg randomizeCfg, HumanoidCharacterProfile baseProfile)
    {
        var profile = Random(randomizeCfg, baseProfile);
        if ((randomizeCfg & RandomizeCfg.Markings) != 0)
            profile.Appearance = profile.Appearance.WithRandomMarkings(profile.Species, profile.Sex);

        return profile;
    }
}
