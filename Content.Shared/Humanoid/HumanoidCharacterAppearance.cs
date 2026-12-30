// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Numerics;
using Content.Shared._GraveShift.Humanoid; // GraveShift
using Content.Shared.Body; // GraveShift
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences; // GraveShift
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Serialization;

namespace Content.Shared.Humanoid;

[DataDefinition]
[Serializable, NetSerializable]
public sealed partial class HumanoidCharacterAppearance : ICharacterAppearance, IEquatable<HumanoidCharacterAppearance>
{
    [DataField]
    public Color EyeColor { get; set; } = Color.Black;

    [DataField]
    public Color SkinColor { get; set; } = Color.FromHsv(new Vector4(0.07f, 0.2f, 1f, 1f));

    [DataField]
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> Markings { get; set; } = new();

    public HumanoidCharacterAppearance(
        Color eyeColor,
        Color skinColor,
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> markings)
    {
        EyeColor = ClampColor(eyeColor);
        SkinColor = ClampColor(skinColor);
        Markings = markings;
    }

    public HumanoidCharacterAppearance(HumanoidCharacterAppearance other) :
        this(other.EyeColor, other.SkinColor, CopyMarkings(other.Markings)) // GraveShift - the lists too
    {

    }

    public HumanoidCharacterAppearance WithEyeColor(Color newColor)
    {
        return new(newColor, SkinColor, Markings);
    }

    public HumanoidCharacterAppearance WithSkinColor(Color newColor)
    {
        return new(EyeColor, newColor, Markings);
    }

    public HumanoidCharacterAppearance WithMarkings(Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> newMarkings)
    {
        return new(EyeColor, SkinColor, newMarkings);
    }

    public static HumanoidCharacterAppearance DefaultWithSpecies(string species)
    {
        var protoMan = IoCManager.Resolve<IPrototypeManager>();
        var speciesPrototype = protoMan.Index<SpeciesPrototype>(species);
        var skinColoration = protoMan.Index(speciesPrototype.SkinColoration).Strategy;
        var skinColor = skinColoration.InputType switch
        {
            SkinColorationStrategyInput.Unary => skinColoration.FromUnary(speciesPrototype.DefaultHumanSkinTone),
            SkinColorationStrategyInput.Color => skinColoration.ClosestSkinColor(speciesPrototype.DefaultSkinTone),
            _ => skinColoration.ClosestSkinColor(speciesPrototype.DefaultSkinTone),
        };

        return new(
            Color.Black,
            skinColor,
            new()
        );
    }

    private static IReadOnlyList<Color> _realisticEyeColors = new List<Color>
    {
        Color.Brown,
        Color.Gray,
        Color.Azure,
        Color.SteelBlue,
        Color.Black
    };

    public static HumanoidCharacterAppearance Random(string species, Sex sex)
    {
        var random = IoCManager.Resolve<IRobustRandom>();
        var markingManager = IoCManager.Resolve<MarkingManager>();
        // GraveShift - only what a player can choose, too
        var hairStyles = markingManager.GetOfferedStyles(species, HumanoidVisualLayers.Hair, sex);
        var facialHairStyles = markingManager.GetOfferedStyles(species, HumanoidVisualLayers.FacialHair, sex);

        var newHairStyle = hairStyles.Count > 0
            ? random.Pick(hairStyles)
            : HairStyles.DefaultHairStyle.Id;

        var newFacialHairStyle = facialHairStyles.Count == 0 || sex == Sex.Female
            ? HairStyles.DefaultFacialHairStyle.Id
            : random.Pick(facialHairStyles);

        var newHairColor = random.Pick(HairStyles.RealisticHairColors);
        newHairColor = newHairColor
            .WithRed(RandomizeColor(newHairColor.R))
            .WithGreen(RandomizeColor(newHairColor.G))
            .WithBlue(RandomizeColor(newHairColor.B));

        // GraveShift - no other markings, see HumanoidCharacterProfile.RandomInEditor

        var newEyeColor = random.Pick(_realisticEyeColors);

        var protoMan = IoCManager.Resolve<IPrototypeManager>();
        var skinType = protoMan.Index<SpeciesPrototype>(species).SkinColoration;
        var strategy = protoMan.Index(skinType).Strategy;

        var newSkinColor = strategy.InputType switch
        {
            SkinColorationStrategyInput.Unary => strategy.FromUnary(random.NextFloat(0f, 100f)),
            SkinColorationStrategyInput.Color => strategy.ClosestSkinColor(new Color(random.NextFloat(1), random.NextFloat(1), random.NextFloat(1), 1)),
            _ => strategy.ClosestSkinColor(new Color(random.NextFloat(1), random.NextFloat(1), random.NextFloat(1), 1)),
        };

        // Safety step. Most systems which called Random() also called this, and not doing so caused issues with markings.
        return EnsureValid(
            // GraveShift start
            markingManager.Looks.Convert(new OldLooks(newHairStyle, newHairColor, newFacialHairStyle, newHairColor, newEyeColor, newSkinColor, new()), species, new()),
            // GraveShift end
            species,
            sex);

        float RandomizeColor(float channel)
        {
            return MathHelper.Clamp01(channel + random.Next(-25, 25) / 100f);
        }
    }

    // GraveShift - bridge for official randomizer lock buttons (#44363), which official has in another form.
    /// <summary>
    ///     Generates a randomized character appearance, optionally keeping values from <paramref name="baseAppearance"/>
    ///     that are not selected in <paramref name="charEditorRandomizeConfig"/>.
    /// </summary>
    public static HumanoidCharacterAppearance Random(SpeciesPrototype species,
        Sex sex,
        HumanoidCharacterProfile.RandomizeCfg? charEditorRandomizeConfig = null,
        HumanoidCharacterAppearance? baseAppearance = null)
    {
        var appearance = Random(species.ID, sex);

        if (baseAppearance == null || charEditorRandomizeConfig == null)
            return appearance;

        var cfg = charEditorRandomizeConfig.Value;

        if ((cfg & HumanoidCharacterProfile.RandomizeCfg.Eyes) == 0)
            appearance = appearance.WithEyeColor(baseAppearance.EyeColor);

        if ((cfg & HumanoidCharacterProfile.RandomizeCfg.Skin) == 0)
            appearance = appearance.WithSkinColor(baseAppearance.SkinColor);

        if ((cfg & HumanoidCharacterProfile.RandomizeCfg.Markings) == 0)
            appearance = appearance.WithMarkings(baseAppearance.Markings);

        return EnsureValid(appearance, species.ID, sex);
    }
    // GraveShift end

    public static Color ClampColor(Color color)
    {
        return new(color.RByte, color.GByte, color.BByte);
    }

    // GraveShift - not official's: that one adds default markings to the saved looks and drops the earliest above a limit.
    public static HumanoidCharacterAppearance EnsureValid(HumanoidCharacterAppearance appearance, string species, Sex sex)
    {
        return IoCManager.Resolve<MarkingManager>().Looks.EnsureValid(appearance, species, sex, new());
    }

    public bool MemberwiseEquals(ICharacterAppearance maybeOther)
    {
        return maybeOther is HumanoidCharacterAppearance other && Equals(other); // GraveShift
    }

    public bool Equals(HumanoidCharacterAppearance? other)
    {
        if (ReferenceEquals(null, other)) return false;
        if (ReferenceEquals(this, other)) return true;
        return EyeColor.Equals(other.EyeColor) &&
               SkinColor.Equals(other.SkinColor) &&
               MarkingManager.MarkingsAreEqual(Markings, other.Markings);
    }

    public override bool Equals(object? obj)
    {
        return ReferenceEquals(this, obj) || obj is HumanoidCharacterAppearance other && Equals(other);
    }

    public override int GetHashCode()
    {
        return HashCode.Combine(EyeColor, SkinColor); // GraveShift - equal markings aren't the same object
    }

    public HumanoidCharacterAppearance Clone()
    {
        return new(this);
    }
}
