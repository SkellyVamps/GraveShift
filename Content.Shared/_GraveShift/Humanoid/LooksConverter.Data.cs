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

// How looks are written down: the old texts of the database and official's column. For files see SharedHumanoidAppearanceSystem.Files.cs.
public sealed partial class LooksConverter
{
    /// <summary>
    /// A marking as the old column has it: "name@colour,colour".
    /// </summary>
    public static string ToText(Marking marking)
    {
        return marking.ToLegacyDbString();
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
    /// Reads a colour from an old column. Names of colours are taken too but reported: a character with one could not be loaded before.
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
    /// Reads a colour from official's column, where it can also be a name.
    /// </summary>
    public static Color ReadColor(string? text, Color otherwise, List<LooksFault> faults)
    {
        if (text != null && Color.TryParse(text, out var color))
            return color;

        faults.Add(new LooksFault(LooksFaultKind.BrokenColor, text ?? "null"));
        return otherwise;
    }

    /// <summary>
    /// The markings as official writes them into the column "organ_markings".
    /// </summary>
    public static MappingDataNode WriteMarkings(
        Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> all)
    {
        // By hand, because it must not depend on how the game reads its own data.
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
    /// Every marking goes where it belongs now. So it doesn't matter if official or an older version of the game had it in another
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
}
