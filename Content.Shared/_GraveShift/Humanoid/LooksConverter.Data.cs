// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.Shared._GraveShift.Humanoid;

// How looks are written down: the old texts of the database, official's column and the files with characters.
public sealed partial class LooksConverter
{
    /// <summary>
    /// The looks out of a file with a character.
    /// </summary>
    /// <param name="Version">The number in the file. Our own files and official's first kind both say 1.</param>
    public sealed record CharacterFile(int Version, string Species, Sex Sex, OrganLooks Looks);

    /// <summary>
    /// A marking as the old column has it: "name@colour,colour".
    /// </summary>
    public static string ToText(Marking marking)
    {
        return marking.ToString();
    }

    /// <summary>
    /// Reads a marking from the old column. Unlike Marking.ParseFromDbString it doesn't fail on a colour that can't be read.
    /// </summary>
    public static Marking? ReadText(string? text, List<LooksFault> faults)
    {
        var parts = text?.Split('@');
        if (parts is not [{ Length: > 0 } id, var colors])
        {
            faults.Add(new LooksFault(LooksFaultKind.BrokenMarking, text ?? "null"));
            return null;
        }

        if (colors != string.Empty)
            return new Marking(id, colors.Split(',').Select(color => ReadHex(color, Color.White, faults)).ToList());

        faults.Add(new LooksFault(LooksFaultKind.BrokenColor, text!));
        return new Marking(id, []);
    }

    /// <summary>
    /// Reads a colour from an old column. Names of colours are taken too but reported: today a character with one can't be loaded.
    /// </summary>
    public static Color ReadHex(string? text, Color otherwise, List<LooksFault> faults)
    {
        if (!Color.TryFromHex(text, out var color))
            faults.Add(new LooksFault(LooksFaultKind.BrokenColor, text ?? "null"));
        else
            return color;

        return ReadColor(text, otherwise, []);
    }

    /// <summary>
    /// Reads a colour from a file or from official's column, where it can also be a name.
    /// </summary>
    public static Color ReadColor(string? text, Color otherwise, List<LooksFault> faults)
    {
        if (text != null && Color.TryParse(text, out var color))
            return color;

        faults.Add(new LooksFault(LooksFaultKind.BrokenColor, text ?? "null"));
        return otherwise;
    }

    /// <summary>
    /// The markings as official writes them into the column "organ_markings" and into its files of version 2.
    /// </summary>
    public static MappingDataNode WriteMarkings(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> all)
    {
        // By hand, because today's Marking has a field more than official's.
        var result = new MappingDataNode();
        foreach (var (organ, layers) in all)
        {
            var layerNodes = new MappingDataNode();
            foreach (var (layer, list) in layers)
            {
                layerNodes.Add(layer.ToString(), new SequenceDataNode(list.Select(WriteMarking).ToList()));
            }

            result.Add(organ.Id, layerNodes);
        }

        return result;

        DataNode WriteMarking(Marking marking)
        {
            return new MappingDataNode
            {
                { "markingId", new ValueDataNode(marking.MarkingId) },
                { "markingColor", new SequenceDataNode(marking.MarkingColors.Select(color => color.ToHex()).ToList()) },
            };
        }
    }

    /// <summary>
    /// Reads what <see cref="WriteMarkings"/> or official wrote.
    /// </summary>
    /// <remarks>
    /// Every marking goes where it belongs today. So it doesn't matter if official or an older version of the game had it in another
    /// organ or layer, or if it names a layer that we don't have.
    /// </remarks>
    public Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> ReadMarkings(
        MappingDataNode node,
        string species,
        List<LooksFault> faults)
    {
        var all = new List<Marking>();
        // In a fixed order, because a database may give the names in any.
        foreach (var (_, layers) in node.OrderBy(organ => organ.Key, StringComparer.Ordinal))
        {
            if (layers is not MappingDataNode layerNodes)
            {
                faults.Add(new LooksFault(LooksFaultKind.BrokenList, layers.ToString()));
                continue;
            }

            foreach (var (_, list) in layerNodes.OrderBy(layer => layer.Key, StringComparer.Ordinal))
            {
                all.AddRange(ReadList(list, faults));
            }
        }

        return ConvertMarkings(all, species, faults);
    }

    private static List<Marking> ReadList(DataNode? node, List<LooksFault> faults)
    {
        var result = new List<Marking>();
        if (node == null || node.IsNull)
            return result;

        if (node is not SequenceDataNode list)
        {
            faults.Add(new LooksFault(LooksFaultKind.BrokenList, node.ToString()));
            return result;
        }

        foreach (var item in list)
        {
            if (item is not MappingDataNode marking || !marking.TryGet<ValueDataNode>("markingId", out var id) || id.IsNull || id.Value == string.Empty)
            {
                faults.Add(new LooksFault(LooksFaultKind.BrokenMarking, item.ToString()));
                continue;
            }

            var colors = marking.TryGet<SequenceDataNode>("markingColor", out var nodes)
                ? nodes.Select(color => ReadColor((color as ValueDataNode)?.Value, Color.White, faults)).ToList()
                : [];
            result.Add(new Marking(id.Value, colors));
        }

        return result;
    }

    /// <summary>
    /// Reads the looks from a file with a character: our own files up to now, and official's of version 1 and 2.
    /// </summary>
    /// <remarks>
    /// The form of the markings tells which kind it is, not the number: that is 1 for ours and for official's first kind.
    /// Everything else in the file is not for this class. Null if it's no file with a character.
    /// </remarks>
    public CharacterFile? ReadFile(MappingDataNode file, List<LooksFault> faults)
    {
        if (!file.TryGet<MappingDataNode>("profile", out var profile) || !profile.TryGet<MappingDataNode>("appearance", out var looks))
            return null;

        var version = file.TryGet<ValueDataNode>("version", out var number) && int.TryParse(number.Value, out var parsed) ? parsed : 1;
        var species = Text(profile, "species") ?? SharedHumanoidAppearanceSystem.DefaultSpecies;
        var sex = Enum.TryParse<Sex>(Text(profile, "sex"), true, out var sexValue) ? sexValue : Sex.Male;
        var eyes = GetColor("eyeColor");
        var skin = GetColor("skinColor");
        looks.TryGet("markings", out var list);
        if (list is MappingDataNode organs)
        {
            return new CharacterFile(version,
                species,
                sex,
                new OrganLooks(HumanoidCharacterAppearance.ClampColor(eyes), HumanoidCharacterAppearance.ClampColor(skin), ReadMarkings(organs, species, faults)));
        }

        var old = new OldLooks(Text(looks, "hair") ?? HairStyles.DefaultHairStyle,
            GetColor("hairColor"),
            Text(looks, "facialHair") ?? HairStyles.DefaultFacialHairStyle,
            GetColor("facialHairColor"),
            eyes,
            skin,
            ReadList(list, faults));
        return new CharacterFile(version, species, sex, Convert(old, species, faults));

        // A file may leave out what is as usual.
        Color GetColor(string name) => looks.Has(name) ? ReadColor(Text(looks, name), Color.Black, faults) : name == "skinColor" ? new HumanoidCharacterAppearance().SkinColor : Color.Black;

        string? Text(MappingDataNode node, string name) => node.TryGet<ValueDataNode>(name, out var value) && !value.IsNull ? value.Value : null;
    }
}
