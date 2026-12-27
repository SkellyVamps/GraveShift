// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Prototypes;
using Content.Shared.Prototypes;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Shared._GraveShift.Body.Prototypes;

/// <summary>
/// Reads the slots of a <see cref="BodyPrototype"/>. A connection written on one slot also counts for the other slot.
/// </summary>
/// <remarks>GraveShift - split off from <see cref="BodyPrototypeSerializer"/>, so that it no longer creates the prototype itself.</remarks>
public sealed class BodyPrototypeSlotsSerializer : ITypeReader<Dictionary<string, BodyPrototypeSlot>, MappingDataNode>
{
    private static (ValidationNode Node, List<string> Connections) ValidateSlot(MappingDataNode slot, IDependencyCollection dependencies)
    {
        var nodes = new List<ValidationNode>();
        var prototypes = dependencies.Resolve<IPrototypeManager>();
        var factory = dependencies.Resolve<IComponentFactory>();

        var connections = new List<string>();
        if (slot.TryGet("connections", out SequenceDataNode? connectionsNode))
        {
            foreach (var node in connectionsNode)
            {
                if (node is not ValueDataNode connection)
                {
                    nodes.Add(new ErrorNode(node, $"Connection is not a value data node"));
                    continue;
                }

                connections.Add(connection.Value);
            }
        }

        if (slot.TryGet("organs", out MappingDataNode? organsNode))
        {
            foreach (var (key, value) in organsNode)
            {
                if (value is not ValueDataNode organ)
                {
                    nodes.Add(new ErrorNode(value, $"Value is not a value data node"));
                    continue;
                }

                if (!prototypes.TryIndex(organ.Value, out EntityPrototype? organPrototype))
                {
                    nodes.Add(new ErrorNode(value, $"No organ entity prototype found with id {organ.Value}"));
                    continue;
                }

                if (!organPrototype.HasComp<SurgicalOrganComponent>(factory))
                {
                    nodes.Add(new ErrorNode(value, $"Organ {organ.Value} does not have a body component"));
                }
            }
        }

        var validation = new ValidatedSequenceNode(nodes);
        return (validation, connections);
    }

    internal static ValidationNode ValidateSlots(MappingDataNode slots, IDependencyCollection dependencies)
    {
        var nodes = new List<ValidationNode>();

        foreach (var (key, value) in slots)
        {
            if (value is not MappingDataNode slot)
            {
                nodes.Add(new ErrorNode(value, $"Slot is not a mapping data node"));
                continue;
            }

            var result = ValidateSlot(slot, dependencies);
            nodes.Add(result.Node);

            foreach (var connection in result.Connections)
            {
                if (!slots.TryGet(connection, out MappingDataNode? _))
                    nodes.Add(new ErrorNode(slots, $"No slot found with id {connection}"));
            }
        }

        return new ValidatedSequenceNode(nodes);
    }

    public ValidationNode Validate(ISerializationManager serializationManager, MappingDataNode node,
        IDependencyCollection dependencies, ISerializationContext? context = null)
    {
        return ValidateSlots(node, dependencies);
    }

    public Dictionary<string, BodyPrototypeSlot> Read(ISerializationManager serializationManager, MappingDataNode node,
        IDependencyCollection dependencies,
        SerializationHookContext hookCtx, ISerializationContext? context = null,
        ISerializationManager.InstantiationDelegate<Dictionary<string, BodyPrototypeSlot>>? instanceProvider = null)
    {
        var allConnections = new Dictionary<string, (string? Part, HashSet<string>? Connections, Dictionary<string, string>? Organs)>();

        foreach (var (slotId, valueNode) in node)
        {
            var slot = (MappingDataNode) valueNode;

            string? part = null;
            if (slot.TryGet<ValueDataNode>("part", out var value))
            {
                part = value.Value;
            }

            HashSet<string>? connections = null;
            if (slot.TryGet("connections", out SequenceDataNode? slotConnectionsNode))
            {
                connections = new HashSet<string>();

                foreach (var connection in slotConnectionsNode.Cast<ValueDataNode>())
                {
                    connections.Add(connection.Value);
                }
            }

            Dictionary<string, string>? organs = null;
            if (slot.TryGet("organs", out MappingDataNode? slotOrgansNode))
            {
                organs = new Dictionary<string, string>();

                foreach (var (organKey, organValueNode) in slotOrgansNode)
                {
                    organs.Add(organKey, ((ValueDataNode) organValueNode).Value);
                }
            }

            allConnections.Add(slotId, (part, connections, organs));
        }

        foreach (var (slotId, (_, connections, _)) in allConnections)
        {
            if (connections == null)
                continue;

            foreach (var connection in connections)
            {
                var other = allConnections[connection];
                other.Connections ??= new HashSet<string>();
                other.Connections.Add(slotId);
                allConnections[connection] = other;
            }
        }

        var slots = new Dictionary<string, BodyPrototypeSlot>();

        foreach (var (slotId, (part, connections, organs)) in allConnections)
        {
            var slot = new BodyPrototypeSlot(part, connections ?? new HashSet<string>(), organs ?? new Dictionary<string, string>());
            slots.Add(slotId, slot);
        }

        return slots;
    }
}
