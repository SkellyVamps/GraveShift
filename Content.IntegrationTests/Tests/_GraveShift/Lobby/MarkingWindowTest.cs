// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._GraveShift.Humanoid;
using Content.Client.Humanoid;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Localization;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._GraveShift.Lobby;

/// <summary>
/// Official's marking window with our changes.
/// </summary>
[TestOf(typeof(MarkingPicker))]
public sealed class MarkingWindowTest : GameTest
{
    private const string Human = "Human";

    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Client)] private readonly ILocalizationManager _loc = default!;

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    private MarkingsViewModel MakeModel(string species, Sex sex)
    {
        var data = _markings.GetMarkingData(species);
        return new MarkingsViewModel
        {
            OrganProfileData = data.ToDictionary(organ => organ.Key, _ => new OrganProfileData { Sex = sex, SkinColor = Color.Red, EyeColor = Color.Blue }),
            OrganData = data,
        };
    }

    [Test]
    [Description("Every species has a tab for each layer on which something is offered, and all tabs have a name.")]
    public async Task EveryOfferedLayerHasATab()
    {
        var faults = new List<string>();
        await Client.WaitPost(() =>
        {
            foreach (var species in CProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                var sex = species.Sexes[0];
                var picker = new MarkingPicker();
                picker.SetModel(MakeModel(species.ID, sex));
                var tabs = Descendants(picker).OfType<LayerMarkingPicker>().Count();
                var layers = Enum.GetValues<HumanoidVisualLayers>().Where(layer => _markings.GetOffered(species, layer, sex).Count > 0).ToList();
                if (tabs != layers.Count)
                    faults.Add($"{species.ID}: {tabs} tabs, but {layers.Count} layers with something to choose");
                faults.AddRange(layers.Where(layer => !_loc.HasString($"markings-layer-{layer}")).Select(layer => $"{layer} has no name"));
                faults.AddRange(_markings.GetMarkingData(species).Keys.Where(organ => !_loc.HasString($"markings-organ-{organ}")).Select(organ => $"{organ} has no name"));
            }
        });
        Assert.That(faults, Is.Empty, string.Join('\n', faults.Distinct()));
    }

    [Test]
    [Description("The markings of a tab come when it is seen. Choosing works up to the limit, and what was chosen can be taken off again, also the last one.")]
    public async Task MarkingsAreChosenAndTakenOff()
    {
        MarkingPicker picker = null!;
        MarkingsViewModel model = null!;
        await Client.WaitPost(() =>
        {
            picker = new MarkingPicker();
            model = MakeModel(Human, Sex.Male);
            picker.SetModel(model);
            _ui.StateRoot.AddChild(picker);
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            var layers = Descendants(picker).OfType<LayerMarkingPicker>().ToList();
            var filled = layers.Count(layer => Descendants(layer).OfType<LayerMarkingItem>().Any());
            Assert.That(filled, Is.EqualTo(1), "Only the open tab holds its markings.");
            foreach (var layer in layers)
            {
                layer.Fill();
            }

            var (organ, data) = _markings.GetMarkingData(Human).First(organ => organ.Value.Layers.Contains(HumanoidVisualLayers.Chest));
            var limit = CProtoMan.Index(data.Group).Limits[HumanoidVisualLayers.Chest].Limit;
            var offered = _markings.GetOffered(Human, HumanoidVisualLayers.Chest, Sex.Male).Keys.Order(StringComparer.Ordinal).ToList();
            Assert.That(offered, Has.Count.GreaterThan(limit));
            foreach (var id in offered.Take(limit))
            {
                Assert.That(model.TrySelectMarking(organ, HumanoidVisualLayers.Chest, id), id);
            }

            Assert.That(model.TrySelectMarking(organ, HumanoidVisualLayers.Chest, offered[limit]), Is.False);
            model.ValidateMarkings();
            Assert.That(LooksConverter.Flatten(model.Markings).Select(marking => marking.MarkingId.Id), Is.EqualTo(offered.Take(limit)), "No default markings, and the order stays.");
            foreach (var id in offered.Take(limit))
            {
                Assert.That(model.TryDeselectMarking(organ, HumanoidVisualLayers.Chest, id), id);
            }

            Assert.That(LooksConverter.Flatten(model.Markings), Is.Empty);
            picker.Orphan();
        });
    }

    [Test]
    [Description("A window that gets its character before it is shown counts and lists what is worn. Above the limit nothing is left, and without limits none is named.")]
    public async Task AWindowIsFilledBeforeItIsShown()
    {
        const HumanoidVisualLayers layer = HumanoidVisualLayers.Chest;
        LayerMarkingPicker picker = null!;
        await Client.WaitPost(() =>
        {
            var model = MakeModel(Human, Sex.Male);
            var (organ, data) = model.OrganData.First(organ => organ.Value.Layers.Contains(layer));
            var limit = CProtoMan.Index(data.Group).Limits[layer].Limit;
            var offered = _markings.GetOffered(Human, layer, Sex.Male);
            var ids = offered.Keys.Order(StringComparer.Ordinal).ToList();
            picker = new LayerMarkingPicker(model, organ, layer, offered);
            Wear(1);
            _ui.StateRoot.AddChild(picker);
            Assert.That(Ordered(), Is.EqualTo(ids.Take(1)));
            Assert.That(Status(), Is.EqualTo(Text(limit, limit - 1)));

            // Also while it is taken out for a while.
            picker.Fill();
            picker.Orphan();
            Wear(2);
            _ui.StateRoot.AddChild(picker);
            Assert.That(Ordered(), Is.EqualTo(ids.Take(2)));
            Assert.That(Descendants(picker).OfType<LayerMarkingItem>().Count(item => Descendants(item).OfType<Button>().Any(button => button.Name == "SelectButton" && button.Pressed)), Is.EqualTo(2));

            Wear(limit + 2);
            Assert.That(Status(), Is.EqualTo(Text(limit, 0)));
            model.EnforceLimits = false;
            Wear(limit + 3);
            Assert.That(Status(), Is.EqualTo(Text(-1, 0)));
            picker.Orphan();
            return;

            void Wear(int count)
            {
                model.Markings = new() { [organ] = new() { [layer] = ids.Take(count).Select(id => _markings.Markings[id].AsMarking()).ToList() } };
            }
        });

        IEnumerable<string> Ordered() => Descendants(Descendants(picker).OfType<LayerMarkingOrderer>().Single()).OfType<LayerMarkingItem>().Select(item => item.MarkingId.Id);
        string? Status() => Descendants(picker).OfType<Label>().Single(label => label.Name == "MarkingsStatus").Text;
        string Text(int count, int left) => _loc.GetString("markings-limits", ("required", false), ("count", count), ("selectable", left));
    }

    [Test]
    [Description("Every marking that a window offers has a name, and the text above its colour is no name of a file.")]
    public async Task EveryOfferedMarkingHasAName()
    {
        var faults = new HashSet<string>();
        await Client.WaitPost(() =>
        {
            foreach (var species in CProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                foreach (var marking in Enum.GetValues<HumanoidVisualLayers>()
                             .SelectMany(layer => species.Sexes.SelectMany(sex => _markings.GetOffered(species, layer, sex).Values)))
                {
                    if (!_loc.HasString($"marking-{marking.ID}"))
                        faults.Add($"{marking.ID} has no name");
                    if (marking.Sprites.Count == 1 && MarkingTexts.GetLayerName(marking, 0) != MarkingTexts.GetName(marking))
                        faults.Add($"{marking.ID} has another name above its colour");
                }
            }
        });
        Assert.That(faults, Is.Empty, string.Join('\n', faults));
    }

    [Test]
    [Description("Hair is one marking that replaces the other.")]
    public async Task HairIsReplaced()
    {
        await Client.WaitAssertion(() =>
        {
            var model = MakeModel(Human, Sex.Male);
            var hair = _markings.GetOfferedStyles(Human, HumanoidVisualLayers.Hair, Sex.Male).Where(id => id != HairStyles.DefaultHairStyle.Id).Take(2).ToList();
            var head = _markings.Looks.GetOwners(Human)[HumanoidVisualLayers.Hair];
            Assert.That(model.TrySelectMarking(head, HumanoidVisualLayers.Hair, hair[0]));
            model.TrySetMarkingColor(head, HumanoidVisualLayers.Hair, hair[0], 0, Color.Lime);
            Assert.That(model.TrySelectMarking(head, HumanoidVisualLayers.Hair, hair[1]));
            Assert.That(model.SelectedMarkings(head, HumanoidVisualLayers.Hair)!.Single().MarkingId.Id, Is.EqualTo(hair[1]));
        });
    }
}
