// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common.Barks;
using Content.Shared.Body;
using Content.Shared.Chat.Prototypes;
using Content.Shared.DisplacementMap;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Enums;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.Body;

/// <summary>
/// A copy of how somebody looks, which stays when they change or are gone. Taken with
/// <see cref="SharedHumanoidAppearanceSystem.TakeLooks"/> and given to somebody with
/// <see cref="SharedHumanoidAppearanceSystem.LoadLooks"/>.
/// </summary>
[DataDefinition]
public sealed partial class HumanoidLooks
{
    [DataField]
    public ProtoId<SpeciesPrototype> Species;

    [DataField]
    public Sex Sex;

    [DataField]
    public Gender Gender;

    [DataField]
    public int Age;

    /// <summary>
    /// The voice of the emotes.
    /// </summary>
    [DataField]
    public ProtoId<EmoteSoundsPrototype>? Voice;

    [DataField]
    public ProtoId<BarkPrototype> BarkVoice;

    [DataField]
    public float Height = 1f;

    [DataField]
    public float Width = 1f;

    /// <summary>
    /// Special pictures and colours of body layers.
    /// </summary>
    [DataField]
    public Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo> CustomBaseLayers = new();

    /// <summary>
    /// Sex and colours of each organ.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, OrganProfileData> Profiles = new();

    /// <summary>
    /// The markings of each organ by layer, in order.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> Markings = new();

    /// <summary>
    /// What each organ looks like, for organs of another kind and for somebody of another species.
    /// </summary>
    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, OrganPicture> Pictures = new();

    /// <summary>
    /// Sex and colours of the torso, or of any other limb if there is none. The eyes have their own colour.
    /// </summary>
    public OrganProfileData GetMainProfile()
    {
        if (!Profiles.TryGetValue("Torso", out var main) && !Profiles.TryGetValue("Head", out main))
        {
            main = new OrganProfileData();
            foreach (var profile in Profiles.Values)
            {
                main = profile;
                break;
            }
        }

        return Profiles.TryGetValue("Eyes", out var eyes) || Profiles.TryGetValue("Head", out eyes)
            ? main with { EyeColor = eyes.EyeColor }
            : main;
    }

    /// <summary>
    /// Takes back what a change like that into a hulk did: the colour of the skin, of the eyes and the special layers. Limbs with
    /// another colour keep it.
    /// </summary>
    public void UndoPaint(Color painted, Color skin, Color eyes, Dictionary<HumanoidVisualLayers, CustomBaseLayerInfo> customBaseLayers)
    {
        CustomBaseLayers = new(customBaseLayers);
        foreach (var category in new List<ProtoId<OrganCategoryPrototype>>(Profiles.Keys))
        {
            var profile = Profiles[category];
            var isPainted = profile.SkinColor == painted;
            Profiles[category] = profile with { SkinColor = isPainted ? skin : profile.SkinColor, EyeColor = eyes };
            if (!Pictures.TryGetValue(category, out var picture) || picture.OwnColor != null)
                continue;

            if (category == "Eyes")
                picture.Data.Color = eyes;
            else if (isPainted)
                picture.Data.Color = skin.WithAlpha(1f);
        }
    }

    /// <summary>
    /// The same looks for a body with natural limbs only: nothing about prosthetics. Shares everything else with this record.
    /// </summary>
    public HumanoidLooks WithoutProsthetics()
    {
        var natural = new HumanoidLooks
        {
            Species = Species,
            Sex = Sex,
            Gender = Gender,
            Age = Age,
            Voice = Voice,
            BarkVoice = BarkVoice,
            Height = Height,
            Width = Width,
            CustomBaseLayers = new(CustomBaseLayers),
            Profiles = new(Profiles),
            Markings = new(Markings),
            Pictures = new(Pictures),
        };

        foreach (var (category, picture) in Pictures)
        {
            if (picture.OwnColor == null)
                continue;

            natural.Profiles.Remove(category);
            natural.Markings.Remove(category);
            natural.Pictures.Remove(category);
        }

        return natural;
    }
}

/// <summary>
/// The picture of one organ in <see cref="HumanoidLooks"/>.
/// </summary>
[DataDefinition]
public sealed partial class OrganPicture
{
    /// <summary>
    /// The picture with its colour and sex.
    /// </summary>
    [DataField]
    public PrototypeLayerData Data = new();

    /// <summary>
    /// The state of the picture for every sex, or null if they all have the same one.
    /// </summary>
    [DataField]
    public Dictionary<Sex, string>? SexStates;

    [DataField]
    public ProtoId<DisplacementDataPrototype>? Displacement;

    /// <summary>
    /// The colour of a limb that doesn't take the colour of the skin.
    /// </summary>
    [DataField]
    public Color? OwnColor;

    [DataField]
    public Dictionary<HumanoidVisualLayers, ExtraLayer>? ExtraLayers;

    /// <summary>
    /// Null if the organ takes no markings.
    /// </summary>
    [DataField]
    public HashSet<HumanoidVisualLayers>? HideableLayers;

    [DataField]
    public Dictionary<HumanoidVisualLayers, ProtoId<DisplacementDataPrototype>>? MarkingsDisplacement;
}
