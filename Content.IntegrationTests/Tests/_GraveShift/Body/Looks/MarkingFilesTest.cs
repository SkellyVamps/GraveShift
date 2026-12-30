// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.ContentPack;
using Robust.Shared.Serialization.Manager;
using Robust.Shared.Serialization.Markdown;
using Robust.Shared.Serialization.Markdown.Mapping;
using Robust.Shared.Serialization.Markdown.Sequence;
using Robust.Shared.Serialization.Markdown.Validation;
using Robust.Shared.Serialization.Markdown.Value;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// Checks in the marking files what the YAML linter can't see.
/// </summary>
[TestOf(typeof(MarkingLayerData))]
public sealed class MarkingFilesTest : GameTest
{
    [SidedDependency(Side.Server)] private IResourceManager _resources = default!;
    [SidedDependency(Side.Server)] private ISerializationManager _serialization = default!;

    /// <summary>
    /// A merge can bring markings in the old format. The game and the linter say nothing about their fields,
    /// and without its list of species a marking is open to nearly everyone.
    /// </summary>
    [Test]
    public async Task OnlyKnownFields()
    {
        await Server.WaitAssertion(() =>
        {
            var faults = new List<string>();
            var count = 0;
            foreach (var path in _resources.ContentFindFiles("/Prototypes/").Where(path => path.Extension == "yml"))
            {
                var text = _resources.ContentFileReadAllText(path);
                if (!text.Contains("type: marking"))
                    continue;

                foreach (var document in DataNodeParser.ParseYamlStream(new StringReader(text)))
                {
                    if (document.Root is not SequenceDataNode entries)
                        continue;

                    foreach (var entry in entries.OfType<MappingDataNode>())
                    {
                        if (!entry.TryGet<ValueDataNode>("type", out var kind) || kind.Value != "marking")
                            continue;

                        count++;
                        entry.Remove("type");
                        faults.AddRange(_serialization.ValidateNode<MarkingPrototype>(entry)
                            .GetErrors()
                            .OfType<FieldNotFoundErrorNode>()
                            .Select(error => $"{path}: {entry.Get<ValueDataNode>("id").Value}: {error.ErrorReason}"));
                    }
                }
            }

            Assert.That(count, Is.EqualTo(SProtoMan.Count<MarkingPrototype>()), "markings read from the files");
            Assert.That(faults, Is.Empty, "Run Tools/_GraveShift/convert_markings.py for markings in the old format.");
        });
    }

    [Test]
    public async Task PicturesFitTogether()
    {
        await Server.WaitAssertion(() =>
        {
            var faults = new List<string>();
            foreach (var marking in SProtoMan.EnumeratePrototypes<MarkingPrototype>())
            {
                var states = marking.Sprites.Select(layer => layer.GetLayerStateId()).ToList();
                if (states.Count == 0)
                    faults.Add($"{marking.ID} has no picture.");
                if (states.Distinct().Count() != states.Count)
                    faults.Add($"{marking.ID} has two pictures with the same state.");

                foreach (var layer in marking.Sprites)
                {
                    var name = $"{marking.ID}, {layer.GetLayerStateId()}";
                    if (layer.ColorLink != null
                        && !marking.Sprites.Any(other => other != layer && other.GetLayerStateId() == layer.ColorLink && other.ColorLink == null))
                        faults.Add($"{name}: colorLink must name another picture of the marking that has a colour of its own.");
                    // Official's field for a single picture. Our character editor only knows it for the whole marking.
                    if (layer.ForcedColoring)
                        faults.Add($"{name}: forcedColoring has no effect on a single picture yet.");
                }
            }

            Assert.That(faults, Is.Empty);
        });
    }

    /// <summary>
    /// Old characters get the default markings by the old limits, windows and official's code go by the group.
    /// </summary>
    [Test]
    public async Task GroupsAgreeWithOldLimits()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
                {
                    var group = SProtoMan.Index(species.MarkingsGroup);
                    if (group.OldLimits is not { } id)
                        continue;

                    var old = SProtoMan.Index(id);
                    Assert.That(old.Defaults.Values.SelectMany(defaults => defaults),
                        Is.EquivalentTo(group.Limits.Values.SelectMany(limit => limit.Default)),
                        $"{species.ID}: the default markings of the group and of the old limits");
                    Assert.That(old.Defaults.Where(defaults => old.Limits.GetValueOrDefault(defaults.Key) < defaults.Value.Count),
                        Is.Empty,
                        $"{species.ID}: more default markings than fit");
                }
            });
        });
    }
}
