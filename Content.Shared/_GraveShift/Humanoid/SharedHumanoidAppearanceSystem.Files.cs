// SPDX-License-Identifier: AGPL-3.0-or-later

using System.IO;
using System.Linq;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Shared;
using Robust.Shared.Player;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Utility;
using YamlDotNet.RepresentationModel;

namespace Content.Shared.Humanoid;

// Characters in files, for the export and import of the character editor.
public abstract partial class SharedHumanoidAppearanceSystem
{
    /// <summary>
    /// A file has some hundred nodes. One that names itself inside itself has any number of them.
    /// </summary>
    private const int MaxFileNodes = 50000;

    public DataNode ToDataNode(HumanoidCharacterProfile profile)
    {
        var export = new HumanoidProfileExportV2
        {
            ForkId = _cfgManager.GetCVar(CVars.BuildForkId),
            Profile = profile,
        };

        return _serManager.WriteValue(export, alwaysWrite: true, notNullableOverride: true);
    }

    /// <summary>
    /// Reads a character from a file of ours or of an official server, of version 1 (hair and beard on their own) or 2.
    /// </summary>
    /// <exception cref="Exception">Of any kind, if the file is broken or has no character. Then nothing has happened yet.</exception>
    public HumanoidCharacterProfile FromStream(Stream stream, ICommonSession session)
    {
        using var reader = new StreamReader(stream, EncodingHelpers.UTF8);
        var yamlStream = new YamlStream();
        yamlStream.Load(reader);

        var root = yamlStream.Documents[0].RootNode;
        // Such a file would make the client hang or crash in the next step.
        if (root.AllNodes.Skip(MaxFileNodes).Any())
            throw new InvalidOperationException("The file is too large for a character.");

        if (root.ToDataNode() is not MappingDataNode file || !file.TryGet<MappingDataNode>("profile", out var node))
            throw new InvalidOperationException("The file has no character.");

        var version = file.TryGet<ValueDataNode>("version", out var number) ? number.Value : "1";
        var profile = version switch
        {
            "1" => _serManager.Read<HumanoidProfileExportV1>(file, notNullableOverride: true).ToV2().Profile,
            "2" => _serManager.Read<HumanoidProfileExportV2>(file, notNullableOverride: true).Profile,
            _ => throw new InvalidOperationException($"Unknown version {version}."),
        };

        EnsureImportedVoice(node, profile);
        profile.EnsureValid(session, IoCManager.Instance!);
        return EnsureImportedSize(node, profile);
    }

    /// <summary>
    /// Characters of official servers have no size. They get the usual one of the species, not the smallest.
    /// </summary>
    private HumanoidCharacterProfile EnsureImportedSize(MappingDataNode file, HumanoidCharacterProfile profile)
    {
        var species = _proto.Index<SpeciesPrototype>(profile.Species);
        // What is no number passes every check of the limits.
        if (!file.Has("height") || !float.IsFinite(profile.Height))
            profile = profile.WithHeight(species.DefaultHeight);
        if (!file.Has("width") || !float.IsFinite(profile.Width))
            profile = profile.WithWidth(species.DefaultWidth);
        return profile;
    }
}
