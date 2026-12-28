// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Client._GraveShift.Humanoid;
using Content.Client.Humanoid;
using Content.Goobstation.Common.CCVar;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.Configuration;
using Robust.Shared.Input;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Lobby;

/// <summary>
/// The stars in the marking window.
/// </summary>
[TestOf(typeof(MarkingFavourites))]
public sealed class MarkingFavouritesTest : GameTest
{
    private const string Human = "Human";
    private const string Unknown = "MarkingFromAnotherServer";

    [SidedDependency(Side.Client)] private readonly IConfigurationManager _config = default!;
    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private readonly MarkingManager _markings = default!;

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    private static List<LayerMarkingItem> Items(Control picker)
    {
        return Descendants(picker).OfType<LayerMarkingItem>().Where(item => Descendants(item).OfType<MarkingStar>().Any()).ToList();
    }

    private static MarkingStar Star(LayerMarkingItem item)
    {
        return Descendants(item).OfType<MarkingStar>().Single();
    }

    /// <summary>
    /// A list with everything a human may wear on a layer, already filled.
    /// </summary>
    private (LayerMarkingPicker Picker, MarkingsViewModel Model, ProtoId<OrganCategoryPrototype> Organ) Open(HumanoidVisualLayers layer)
    {
        var data = _markings.GetMarkingData(Human);
        var model = new MarkingsViewModel
        {
            OrganProfileData = data.ToDictionary(organ => organ.Key, _ => new OrganProfileData { Sex = Sex.Male, SkinColor = Color.Red, EyeColor = Color.Blue }),
            OrganData = data,
        };
        var organ = data.First(organ => organ.Value.Layers.Contains(layer)).Key;
        var picker = new LayerMarkingPicker(model, organ, layer, _markings.GetOffered(Human, layer, Sex.Male));
        _ui.StateRoot.AddChild(picker);
        picker.Fill();
        return (picker, model, organ);
    }

    private async Task Press(Control control)
    {
        foreach (var state in new[] { BoundKeyState.Down, BoundKeyState.Up })
        {
            var screen = new ScreenCoordinates(control.GlobalPixelPosition + control.PixelSize / 2, control.Window?.Id ?? default);
            await Client.DoGuiEvent(control, new GUIBoundKeyEventArgs(EngineKeyFunctions.UIClick, state, screen, default, control.Size / 2, control.PixelSize / 2));
            await RunTicksSync(1);
        }
    }

    [Test]
    [Description("A star is saved at once and moves nothing. When the list is filled again, favourites stand right after what is worn. The search finds the same as before.")]
    [TestCase(HumanoidVisualLayers.Chest)]
    [TestCase(HumanoidVisualLayers.FacialHair)]
    public async Task FavouritesComeAfterWhatIsWorn(HumanoidVisualLayers layer)
    {
        await Client.WaitAssertion(() =>
        {
            var old = _config.GetCVar(GoobCVars.MarkingFavourites);
            // Something that this server doesn't have stays in the setting.
            _config.SetCVar(GoobCVars.MarkingFavourites, Unknown);
            LayerMarkingPicker? first = null;
            LayerMarkingPicker? second = null;
            try
            {
                (first, var model, var organ) = Open(layer);
                var before = Items(first).Select(item => item.MarkingId.Id).ToList();
                Assert.That(before, Has.Count.GreaterThan(4));
                Assert.That(Items(first).Any(item => Star(item).Pressed), Is.False);
                var worn = before[^1];
                Assert.That(model.TrySelectMarking(organ, layer, worn));

                foreach (var item in Items(first).TakeLast(3))
                {
                    Star(item).Pressed = true;
                    MarkingFavourites.Set(item.MarkingId, true);
                }

                using (Assert.EnterMultipleScope())
                {
                    Assert.That(_config.GetCVar(GoobCVars.MarkingFavourites), Is.EqualTo(string.Join(',', before.TakeLast(3).Prepend(Unknown))));
                    Assert.That(Items(first).Select(item => item.MarkingId.Id), Is.EqualTo(before), "Nothing moves while the list is open.");
                }

                // Another window shows the stars, too, and those that change while it is open.
                (second, _, _) = Open(layer);
                Assert.That(Items(second).Take(3).Select(item => item.MarkingId.Id), Is.EqualTo(before.TakeLast(3)));
                Assert.That(Items(second).Select(item => Star(item).Pressed), Is.EqualTo(before.Select((_, i) => i < 3)));

                model.PutWornFirst();
                first.Fill();
                List<string> expected = [worn, before[^3], before[^2], .. before.SkipLast(3)];
                Assert.That(Items(first).Select(item => item.MarkingId.Id), Is.EqualTo(expected));

                MarkingFavourites.Set(before[^2], false);
                Assert.That(Star(Items(first)[2]).Pressed, Is.False);
                Assert.That(Star(Items(second)[1]).Pressed, Is.False);

                var name = MarkingTexts.GetName(_markings.Markings[before[0]]);
                Descendants(first).OfType<LineEdit>().Single().SetText(name, true);
                Assert.That(Items(first).Where(item => item.Visible).Select(item => item.MarkingId.Id),
                    Is.EqualTo(expected.Where(id => MarkingTexts.GetName(_markings.Markings[id]).Contains(name, StringComparison.OrdinalIgnoreCase))));
            }
            finally
            {
                first?.Orphan();
                second?.Orphan();
                _config.SetCVar(GoobCVars.MarkingFavourites, old);
            }
        });
    }

    [Test]
    [Description("A click on the star of a marking stars it and doesn't put it on. The setting has its old name, so stars from before the new window are still there.")]
    public async Task ClickingTheStar()
    {
        Assert.That(GoobCVars.MarkingFavourites.Name, Is.EqualTo("humanoid.marking_favourites"));
        Assert.That(GoobCVars.MarkingFavourites.Flags, Is.EqualTo(CVar.CLIENTONLY | CVar.ARCHIVE));

        LayerMarkingPicker picker = null!;
        MarkingsViewModel model = null!;
        var old = string.Empty;
        await Client.WaitPost(() =>
        {
            old = _config.GetCVar(GoobCVars.MarkingFavourites);
            _config.SetCVar(GoobCVars.MarkingFavourites, string.Empty);
            (picker, model, _) = Open(HumanoidVisualLayers.Chest);
        });
        await RunTicksSync(5);

        try
        {
            var item = Items(picker)[0];
            foreach (var expected in new[] { item.MarkingId.Id, string.Empty })
            {
                await Press(Star(item));
                Assert.That(_config.GetCVar(GoobCVars.MarkingFavourites), Is.EqualTo(expected));
                Assert.That(Star(item).Pressed, Is.EqualTo(expected != string.Empty));
            }

            Assert.That(model.Markings.Values.SelectMany(layers => layers.Values).SelectMany(markings => markings), Is.Empty);
        }
        finally
        {
            await Client.WaitPost(() =>
            {
                picker.Orphan();
                _config.SetCVar(GoobCVars.MarkingFavourites, old);
            });
        }
    }
}
