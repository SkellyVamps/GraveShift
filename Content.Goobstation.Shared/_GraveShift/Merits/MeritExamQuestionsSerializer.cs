// SPDX-License-Identifier: AGPL-3.0-or-later

using Robust.Shared.IoC;
using Robust.Shared.Serialization;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;
using Robust.Shared.Serialization.TypeSerializers.Interfaces;

namespace Content.Goobstation.Shared._GraveShift.Merits;

/// <summary>
/// Reads the question list of an exam, and makes the YAML linter report a question that cannot be asked,
/// with its file and line. Reading itself leaves such a question in the list, so that a mistake never stops
/// the prototypes from loading; see <see cref="MeritExamPrototype.Usable"/>.
/// </summary>
public sealed class MeritExamQuestionsSerializer : ITypeSerializer<List<MeritExamEntry>, SequenceDataNode>
{
    public List<MeritExamEntry> Read(
        ISerializationManager serializationManager,
        SequenceDataNode node,
        IDependencyCollection dependencies,
        SerializationHookContext hookCtx,
        ISerializationContext? context = null,
        ISerializationManager.InstantiationDelegate<List<MeritExamEntry>>? instanceProvider = null)
    {
        var list = instanceProvider != null ? instanceProvider() : new List<MeritExamEntry>();

        foreach (var element in node)
        {
            MeritExamEntry entry;
            try
            {
                entry = element is MappingDataNode
                    ? serializationManager.Read<MeritExamEntry>(element, hookCtx, context, notNullableOverride: true)
                    : new MeritExamEntry { Unreadable = true };
            }
            catch (Exception)
            {
                // A line left empty would otherwise lose the whole exam, and with it the gate on its jobs.
                entry = new MeritExamEntry { Unreadable = true, Id = IdOf(element) };
            }

            list.Add(entry);
        }

        return list;
    }

    public ValidationNode Validate(
        ISerializationManager serializationManager,
        SequenceDataNode node,
        IDependencyCollection dependencies,
        ISerializationContext? context = null)
    {
        var results = new List<ValidationNode>();
        var ids = new HashSet<string>();

        foreach (var element in node)
        {
            if (element is not MappingDataNode)
            {
                results.Add(new ErrorNode(element, "An exam question must have id, question, right and wrong."));
                continue;
            }

            var shape = serializationManager.ValidateNode<MeritExamEntry>(element, context);
            results.Add(shape);
            if (!shape.Valid)
                continue;

            MeritExamEntry entry;
            try
            {
                entry = serializationManager.Read<MeritExamEntry>(element, context, notNullableOverride: true);
            }
            catch (Exception)
            {
                results.Add(new ErrorNode(element, $"Exam question '{IdOf(element)}': {MeritExamEntry.UnreadableProblem}."));
                continue;
            }

            if (entry.Problem() is { } problem)
                results.Add(new ErrorNode(element, $"Exam question '{entry.Id}': {problem}."));
            else if (!ids.Add(entry.Id))
                results.Add(new ErrorNode(element, $"Exam question '{entry.Id}': another question has the same id."));
        }

        return new ValidatedSequenceNode(results);
    }

    private static string IdOf(DataNode element)
    {
        return element is MappingDataNode mapping && mapping.TryGet("id", out ValueDataNode? id)
            ? id.Value
            : string.Empty;
    }

    public DataNode Write(
        ISerializationManager serializationManager,
        List<MeritExamEntry> value,
        IDependencyCollection dependencies,
        bool alwaysWrite = false,
        ISerializationContext? context = null)
    {
        var sequence = new SequenceDataNode();

        foreach (var entry in value)
        {
            sequence.Add(serializationManager.WriteValue(entry, alwaysWrite, context, notNullableOverride: true));
        }

        return sequence;
    }
}
