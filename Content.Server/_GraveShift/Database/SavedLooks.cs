// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Text.Json;
using System.Text.Json.Serialization;
using Content.Server.Database;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Serialization.Markdown.Mapping;

namespace Content.Server._GraveShift.Database;

/// <summary>
/// The looks of a character in the database, in the old columns and in official's.
/// </summary>
/// <remarks>
/// The game doesn't call this yet. In stage 8 of the body system, loading a character calls <see cref="Read"/> and saving one
/// calls <see cref="Write"/>.
/// </remarks>
public static class SavedLooks
{
    /// <summary>
    /// The old columns as they stand in the database, also what can't be read. This is what the column "old_looks" keeps.
    /// </summary>
    /// <remarks>
    /// Species and sex are in it because they can change later, and the looks belong to them. "Earlier" is not a column but the copy
    /// from before, see <see cref="Write"/>.
    /// </remarks>
    public sealed record OldColumns(
        [property: JsonPropertyName("species")] string? Species,
        [property: JsonPropertyName("sex")] string? Sex,
        [property: JsonPropertyName("hairName")] string? HairName,
        [property: JsonPropertyName("hairColor")] string? HairColor,
        [property: JsonPropertyName("facialHairName")] string? FacialHairName,
        [property: JsonPropertyName("facialHairColor")] string? FacialHairColor,
        [property: JsonPropertyName("eyeColor")] string? EyeColor,
        [property: JsonPropertyName("skinColor")] string? SkinColor,
        [property: JsonPropertyName("markings")] JsonElement? Markings,
        [property: JsonPropertyName("earlier")] JsonElement? Earlier = null)
    {
        public static OldColumns Of(Profile profile)
        {
            return new OldColumns(profile.Species,
                profile.Sex,
                profile.HairName,
                profile.HairColor,
                profile.FacialHairName,
                profile.FacialHairColor,
                profile.EyeColor,
                profile.SkinColor,
                profile.Markings?.RootElement);
        }
    }

    /// <summary>
    /// The looks in the old columns.
    /// </summary>
    public static OldLooks ReadOld(OldColumns old, List<LooksFault> faults)
    {
        var markings = new List<Marking>();
        // No list at all is the same as an empty one. Hair and beard don't depend on it.
        if (old.Markings is { ValueKind: JsonValueKind.Array } list)
        {
            foreach (var item in list.EnumerateArray())
            {
                if (LooksConverter.ReadText(item.ValueKind == JsonValueKind.String ? item.GetString() : item.GetRawText(), faults) is { } marking)
                    markings.Add(marking);
            }
        }
        else if (old.Markings is { ValueKind: not JsonValueKind.Null } other)
        {
            faults.Add(new LooksFault(LooksFaultKind.BrokenList, other.GetRawText()));
        }

        return new OldLooks(old.HairName ?? HairStyles.DefaultHairStyle,
            LooksConverter.ReadHex(old.HairColor, Color.Black, faults),
            old.FacialHairName ?? HairStyles.DefaultFacialHairStyle,
            LooksConverter.ReadHex(old.FacialHairColor, Color.Black, faults),
            LooksConverter.ReadHex(old.EyeColor, Color.Black, faults),
            LooksConverter.ReadHex(old.SkinColor, Color.White, faults),
            markings);
    }

    /// <summary>
    /// The looks of a character: from official's column if it is filled, otherwise converted. Changes nothing in the profile.
    /// </summary>
    public static OrganLooks Read(Profile profile, LooksConverter converter, List<LooksFault> faults)
    {
        if (profile.OrganMarkings is not { } organs)
            return converter.Convert(ReadOld(OldColumns.Of(profile), faults), profile.Species, faults);

        if (organs.RootElement.ToDataNode() is not MappingDataNode node)
        {
            faults.Add(new LooksFault(LooksFaultKind.BrokenList, organs.RootElement.GetRawText()));
            return converter.Convert(ReadOld(OldColumns.Of(profile), faults), profile.Species, faults);
        }

        return new OrganLooks(
            HumanoidCharacterAppearance.ClampColor(LooksConverter.ReadHex(profile.EyeColor, Color.Black, faults)),
            HumanoidCharacterAppearance.ClampColor(LooksConverter.ReadHex(profile.SkinColor, Color.White, faults)),
            converter.ReadMarkings(node, profile.Species, faults));
    }

    /// <summary>
    /// Puts looks into the columns: official's, and the old ones for the version before. If the old columns were last written the old
    /// way, it first keeps what they hold.
    /// </summary>
    /// <remarks>
    /// Call it before anything else changes the species or sex of the profile, or the copy gets the new ones.
    /// Normally that makes one copy, with the first save. After a way back to the old form and forward again it makes a second one,
    /// with the first inside: the looks that were chosen in between are in the one, the untouched ones in the other.
    /// </remarks>
    public static void Write(Profile profile, OrganLooks looks, LooksConverter converter)
    {
        // A new character has no hair name yet, so there is nothing to keep.
        var before = profile.HairName is null ? null : ReadOld(OldColumns.Of(profile), []);
        if (before != null && profile.OrganMarkings == null)
            profile.OldLooks = JsonSerializer.SerializeToDocument(OldColumns.Of(profile) with { Earlier = profile.OldLooks?.RootElement });

        var old = converter.ConvertBack(looks, before);
        profile.OrganMarkings = JsonSerializer.SerializeToDocument(LooksConverter.WriteMarkings(looks.Markings).ToJsonNode());
        profile.Markings = JsonSerializer.SerializeToDocument(old.Markings.ConvertAll(LooksConverter.ToText));
        profile.HairName = old.Hair;
        profile.HairColor = old.HairColor.ToHex();
        profile.FacialHairName = old.Beard;
        profile.FacialHairColor = old.BeardColor.ToHex();
        profile.EyeColor = looks.EyeColor.ToHex();
        profile.SkinColor = looks.SkinColor.ToHex();
    }

    /// <summary>
    /// The last copy of the old columns, or null if there is none.
    /// </summary>
    public static OldColumns? ReadCopy(Profile profile)
    {
        return profile.OldLooks?.Deserialize<OldColumns>();
    }

    /// <summary>
    /// Converts the old columns of a character there and back, through the text that a database would hold, and compares. Changes
    /// nothing in the profile.
    /// </summary>
    public static (List<LooksFault> Faults, List<LooksDifference> Differences) Check(Profile profile, LooksConverter converter)
    {
        var faults = new List<LooksFault>();
        var old = ReadOld(OldColumns.Of(profile), faults);
        var looks = converter.Convert(old, profile.Species, faults);

        using var stored = JsonSerializer.SerializeToDocument(LooksConverter.WriteMarkings(looks.Markings).ToJsonNode());
        var read = looks with { Markings = converter.ReadMarkings((MappingDataNode) stored.RootElement.ToDataNode(), profile.Species, faults) };
        var differences = converter.CompareBack(old, converter.ConvertBack(read, old));

        var (species, sex) = converter.GetPlayed(profile.Species, ReadSex(profile.Sex));
        differences.AddRange(converter.CompareWorn(old, read, species, sex));
        return (faults, differences);
    }

    private static Sex ReadSex(string? sex)
    {
        return Enum.TryParse<Sex>(sex, true, out var value) ? value : Sex.Male;
    }
}
