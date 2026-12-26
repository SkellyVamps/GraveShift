// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Globalization;
using Content.Shared.Decals;
using Robust.Shared.GameStates;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Shared.Parallax.Biomes;

/// <summary>
/// GraveShift: serializer for <see cref="BiomeComponent.LoadedDecals"/>.
/// Official changed decal ids from a grid-wide uint to the <see cref="DecalIndex"/> struct (decal chunk + chunk-local id)
/// without giving it a serializer, so a saved map with loaded biome decals (e.g. Goob's ghostbar) could neither be
/// loaded nor saved. This reads both shapes:
/// <list type="bullet">
/// <item>legacy: <c>biomeChunk: { decalId: tile }</c> where decalId is the old grid-wide uint id</item>
/// <item>current: <c>biomeChunk: { "chunkX,chunkY:decalId": tile }</c> (same text as <see cref="DecalIndex.ToString"/>)</item>
/// </list>
/// Legacy ids are converted the same way the legacy DecalGrid chunk collection is
/// (see <see cref="DecalGridChunkCollectionTypeSerializer"/>): the id is kept and the decal chunk is derived from
/// the decal's position, which for biome decals is the tile it was spawned on.
/// </summary>
public sealed partial class BiomeLoadedDecalsSerializer :
    ITypeSerializer<Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>>, MappingDataNode>,
    ITypeCopier<Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>>>
{
    private const char IndexSeparator = ':';

    public ValidationNode Validate(
        ISerializationManager serializationManager,
        MappingDataNode node,
        IDependencyCollection dependencies,
        ISerializationContext? context = null)
    {
        try
        {
            ReadInternal(serializationManager, node, SerializationHookContext.DontSkipHooks, context, null);
        }
        catch (Exception e)
        {
            return new ErrorNode(node, $"Failed to read biome loaded decals: {e.Message}");
        }

        return new ValidatedValueNode(node);
    }

    public Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>> Read(
        ISerializationManager serializationManager,
        MappingDataNode node,
        IDependencyCollection dependencies,
        SerializationHookContext hookCtx,
        ISerializationContext? context = null,
        ISerializationManager.InstantiationDelegate<Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>>>? instanceProvider = default)
    {
        return ReadInternal(serializationManager, node, hookCtx, context, instanceProvider);
    }

    private static Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>> ReadInternal(
        ISerializationManager serializationManager,
        MappingDataNode node,
        SerializationHookContext hookCtx,
        ISerializationContext? context,
        ISerializationManager.InstantiationDelegate<Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>>>? instanceProvider)
    {
        var dictionary = instanceProvider != null
            ? instanceProvider()
            : new Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>>();

        foreach (var (biomeChunkKey, decalsNode) in node)
        {
            var biomeChunk = serializationManager.Read<Vector2i>(new ValueDataNode(biomeChunkKey), hookCtx, context);
            var decals = new Dictionary<DecalIndex, Vector2i>();
            dictionary[biomeChunk] = decals;

            // An empty chunk may be written as an empty mapping or as an empty value.
            if (decalsNode is not MappingDataNode decalsMapping)
                continue;

            foreach (var (indexKey, tileNode) in decalsMapping)
            {
                var tile = serializationManager.Read<Vector2i>(tileNode, hookCtx, context);
                var separator = indexKey.IndexOf(IndexSeparator);

                if (separator >= 0)
                {
                    var decalChunk = serializationManager.Read<Vector2i>(new ValueDataNode(indexKey[..separator]), hookCtx, context);
                    var id = ushort.Parse(indexKey[(separator + 1)..], CultureInfo.InvariantCulture);
                    decals[new DecalIndex(decalChunk, id)] = tile;
                    continue;
                }

                // Legacy grid-wide id. Ids outside the server range get renumbered by the legacy DecalGrid reader and
                // can no longer be matched to a decal, so stop tracking those (the decal itself stays on the grid).
                var legacyId = uint.Parse(indexKey, CultureInfo.InvariantCulture);

                if (legacyId > DecalChunkComponent.MaxServerDecalId)
                    continue;

                decals[new DecalIndex(ChunkEntitySystem.GetChunkIndices(tile), (ushort) legacyId)] = tile;
            }
        }

        return dictionary;
    }

    public DataNode Write(
        ISerializationManager serializationManager,
        Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>> value,
        IDependencyCollection dependencies,
        bool alwaysWrite = false,
        ISerializationContext? context = null)
    {
        var mapping = new MappingDataNode();

        foreach (var (biomeChunk, decals) in value)
        {
            var decalsMapping = new MappingDataNode();

            foreach (var (index, tile) in decals)
            {
                decalsMapping.Add(
                    index.Chunk.X.ToString(CultureInfo.InvariantCulture) + "," + index.Chunk.Y.ToString(CultureInfo.InvariantCulture) + IndexSeparator + index.Id.ToString(CultureInfo.InvariantCulture),
                    serializationManager.WriteValue(tile, alwaysWrite, context));
            }

            mapping.Add(
                biomeChunk.X.ToString(CultureInfo.InvariantCulture) + "," + biomeChunk.Y.ToString(CultureInfo.InvariantCulture),
                decalsMapping);
        }

        return mapping;
    }

    public void CopyTo(
        ISerializationManager serializationManager,
        Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>> source,
        ref Dictionary<Vector2i, Dictionary<DecalIndex, Vector2i>> target,
        IDependencyCollection dependencies,
        SerializationHookContext hookCtx,
        ISerializationContext? context = null)
    {
        target.Clear();

        foreach (var (biomeChunk, decals) in source)
        {
            target.Add(biomeChunk, new Dictionary<DecalIndex, Vector2i>(decals));
        }
    }
}
