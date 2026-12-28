// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Numerics;
using Content.Goobstation.Common._GraveShift.VoiceChat; // GraveShift
using Content.Goobstation.Common.Barks; // GraveShift
using Content.Shared._GraveShift.Humanoid; // GraveShift
using Content.Shared.Chat.Prototypes;
using Content.Shared.GameTicking; // GraveShift
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Traits;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Shared.Humanoid;

/// <summary>
/// Holds all of the data for importing / exporting character profiles.
/// </summary>
[DataDefinition]
public sealed partial class HumanoidProfileExportV1
{
    [DataField]
    public string ForkId;

    [DataField]
    public int Version = 1;

    [DataField(required: true)]
    public HumanoidCharacterProfileV1 Profile = default!;

    public HumanoidProfileExportV2 ToV2()
    {
        return new()
        {
            ForkId = ForkId,
            Version = 2,
            Profile = Profile.ToV2()
        };
    }
}

// GraveShift - all fields have the same value as before when a file leaves them out
[DataDefinition, Serializable]
public sealed partial class HumanoidCharacterProfileV1
{
    [DataField("_jobPriorities")]
    public Dictionary<ProtoId<JobPrototype>, JobPriority> JobPriorities = new() { { GameTicker.FallbackOverflowJob, JobPriority.High } };

    [DataField("_antagPreferences")]
    public HashSet<ProtoId<AntagPrototype>> AntagPreferences = new();

    [DataField("_traitPreferences")]
    public HashSet<ProtoId<TraitPrototype>> TraitPreferences = new();

    [DataField("_loadouts")]
    public Dictionary<string, RoleLoadout> Loadouts = new();

    [DataField]
    public string Name = "John Doe";

    [DataField]
    public string FlavorText = string.Empty;

    [DataField]
    public ProtoId<SpeciesPrototype> Species = SharedHumanoidAppearanceSystem.DefaultSpecies;

    // GraveShift start - ours, official's files don't have them
    [DataField]
    public float Height;

    [DataField]
    public float Width;

    [DataField]
    public ProtoId<BarkPrototype> BarkVoice = SharedHumanoidAppearanceSystem.DefaultBarkVoice;

    [DataField]
    public VoiceProfile CharacterVoice;

    [DataField]
    public bool SpeciesVoiceEffect;

    [DataField]
    public ProtoId<EmoteSoundsPrototype> Voice = HumanoidCharacterProfile.DefaultVoice;
    // GraveShift end

    [DataField]
    public int Age = 18;

    [DataField]
    public Sex Sex = Sex.Male;

    [DataField]
    public Gender Gender = Gender.Male;

    [DataField]
    public HumanoidCharacterAppearanceV1 Appearance = new();

    [DataField]
    public SpawnPriorityPreference SpawnPriority;

    [DataField]
    public PreferenceUnavailableMode PreferenceUnavailable = PreferenceUnavailableMode.SpawnAsOverflow;

    public HumanoidCharacterProfile ToV2()
    {
        if (!IoCManager.Resolve<IPrototypeManager>().HasIndex(Species))
            Species = HumanoidCharacterProfile.DefaultSpecies;

        // GraveShift start - with our fields. The voice of a file without one is set in EnsureImportedVoice.
        return new HumanoidCharacterProfile(Name,
                FlavorText,
                Species,
                Height,
                Width,
                Age,
                Sex,
                Voice,
                Gender,
                Appearance.ToV2(Species),
                SpawnPriority,
                JobPriorities,
                PreferenceUnavailable,
                AntagPreferences,
                TraitPreferences,
                Loadouts,
                BarkVoice)
            .WithCharacterVoice(CharacterVoice)
            .WithSpeciesVoiceEffect(SpeciesVoiceEffect);
        // GraveShift end
    }
}

[DataDefinition, Serializable]
public sealed partial class HumanoidCharacterAppearanceV1
{
    [DataField("hair")]
    public string HairStyleId = HairStyles.DefaultHairStyle;

    [DataField]
    public Color HairColor = Color.Black;

    [DataField("facialHair")]
    public string FacialHairStyleId = HairStyles.DefaultFacialHairStyle;

    [DataField]
    public Color FacialHairColor = Color.Black;

    [DataField]
    public Color EyeColor = Color.Black;

    [DataField]
    public Color SkinColor = Color.FromHsv(new Vector4(0.07f, 0.2f, 1f, 1f));

    [DataField]
    public List<Marking> Markings = new();

    public HumanoidCharacterAppearance ToV2(ProtoId<SpeciesPrototype> species)
    {
        // GraveShift start - the same conversion as for the database. Official's gives the beard the colour of the hair.
        var old = new OldLooks(HairStyleId, HairColor, FacialHairStyleId, FacialHairColor, EyeColor, SkinColor, Markings);
        return IoCManager.Resolve<MarkingManager>().Looks.Convert(old, species, new());
        // GraveShift end
    }
}
