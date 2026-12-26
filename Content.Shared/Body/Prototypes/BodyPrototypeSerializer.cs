// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared._GraveShift.Body.Prototypes; // GraveShift
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Shared.Body.Prototypes;

/// <summary>
/// Checks a whole body prototype. The prototype manager reads it, with <see cref="BodyPrototypeSlotsSerializer"/> for the slots.
/// </summary>
[TypeSerializer]
public sealed class BodyPrototypeSerializer : ITypeValidator<BodyPrototype, MappingDataNode> // GraveShift - was ITypeReader
{
    public ValidationNode Validate(ISerializationManager serializationManager, MappingDataNode node,
        IDependencyCollection dependencies, ISerializationContext? context = null)
    {
        var nodes = new List<ValidationNode>();

        if (!node.TryGet("root", out ValueDataNode? root))
            nodes.Add(new ErrorNode(node, $"No root value data node found"));

        if (!node.TryGet("slots", out MappingDataNode? slots))
        {
            nodes.Add(new ErrorNode(node, $"No slots mapping data node found"));
        }
        else if (root != null)
        {
            if (!slots.TryGet(root.Value, out MappingDataNode? _))
            {
                nodes.Add(new ErrorNode(slots, $"No slot found with id {root.Value}"));
                return new ValidatedSequenceNode(nodes);
            }

            nodes.Add(BodyPrototypeSlotsSerializer.ValidateSlots(slots, dependencies));
        }

        return new ValidatedSequenceNode(nodes);
    }
}
