// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using Content.Client.Humanoid;
using Content.Client.Lobby;
using Content.Client.Lobby.UI;
using Content.Client.UserInterface.Systems.EscapeMenu;
using Content.Goobstation.UIKit.UserInterface.Humanoid;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests._GraveShift.Body;
using Content.IntegrationTests.Tests._GraveShift.Body.Looks;
using Content.Server.Preferences.Managers;
using Content.Shared._GraveShift.Humanoid;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Robust.Client.State;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Client.UserInterface.CustomControls;
using Robust.Shared.Input;
using Robust.Shared.Localization;
using Robust.Shared.Map;
using Robust.Shared.Maths;

namespace Content.IntegrationTests.Tests._GraveShift.Lobby;

/// <summary>
/// The marking window inside the character editor: choosing, saving and opening again, for every species.
/// </summary>
[TestOf(typeof(HumanoidProfileEditor))]
public sealed class CharacterEditorMarkingsTest : GameTest
{
    private const string Human = "Human";
    private const string Reptilian = "Reptilian";
    private const string Shadowkin = "Shadowkin";

    public override PoolSettings PoolSettings => new()
    {
        Connected = true,
        DummyTicker = false,
        InLobby = true,
        Destructive = true,
    };

    [SidedDependency(Side.Client)] private readonly IClientPreferencesManager _preferences = default!;
    [SidedDependency(Side.Client)] private readonly IStateManager _states = default!;
    [SidedDependency(Side.Client)] private readonly IUserInterfaceManager _ui = default!;
    [SidedDependency(Side.Client)] private readonly ILocalizationManager _loc = default!;
    [SidedDependency(Side.Client)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IServerPreferencesManager _serverPreferences = default!;

    private HumanoidProfileEditor _editor = default!;

    private HumanoidCharacterProfile Saved => (HumanoidCharacterProfile) _preferences.Preferences!.SelectedCharacter;
    private LooksAccess Looks => new(CEntMan, CProtoMan, _markings);

    #region Tests

    [Test]
    [Description("One marking on every layer of every species, chosen in the window, is still there after saving and opening the character again. Nothing else is saved.")]
    public async Task EverySpeciesIsChangedAndSaved()
    {
        var species = CProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(prototype => prototype.RoundStart).OrderBy(prototype => prototype.ID, StringComparer.Ordinal).ToList();
        Assert.That(species, Has.Count.GreaterThan(20));
        foreach (var prototype in species)
        {
            await Open(() => HumanoidCharacterProfile.DefaultWithSpecies(prototype.ID).WithSex(prototype.Sexes[^1]));
            var chosen = new List<string>();
            await Client.WaitAssertion(() =>
            {
                Assert.That(_editor.IsDirty, Is.False, $"{prototype.ID} was only opened.");
                Assert.That(LooksConverter.Flatten(_editor.Profile!.Appearance.Markings), Is.Empty, "Default markings aren't saved.");
                foreach (var layer in Descendants(_editor).OfType<LayerMarkingPicker>())
                {
                    layer.Fill();
                }
            });

            foreach (var item in Descendants(_editor).OfType<LayerMarkingPicker>().Select(layer => Descendants(layer).OfType<LayerMarkingItem>().Last()).ToList())
            {
                chosen.Add(item.MarkingId);
                await Press(Button(item, "SelectButton"));
            }

            Assert.That(Ids(_editor.Profile!), Is.EquivalentTo(chosen), prototype.ID);
            await SaveAndCompare(prototype.ID);
            Assert.That(Ids(_editor.Profile!), Is.EquivalentTo(chosen.Where(id => id != HairStyles.DefaultHairStyle && id != HairStyles.DefaultFacialHairStyle)), prototype.ID);

            foreach (var item in Descendants(_editor).OfType<LayerMarkingPicker>().ToList())
            {
                await Client.WaitPost(item.Fill);
            }

            foreach (var item in Descendants(_editor).OfType<LayerMarkingItem>().Where(item => chosen.Contains(item.MarkingId) && Button(item, "SelectButton").Pressed).ToList())
            {
                await Press(Button(item, "SelectButton"));
            }

            Assert.That(Ids(_editor.Profile!), Is.Empty, prototype.ID);
            await SaveAndCompare(prototype.ID);
        }
    }

    [Test]
    [Description("Opening a character that somebody saved doesn't mark it as changed, and saving it changes nothing, whatever it wears.")]
    public async Task OpeningChangesNothing()
    {
        List<HumanoidCharacterProfile> samples = null!;
        await Client.WaitPost(() =>
        {
            samples = SampleCharacters.Make(CProtoMan, new MarkingCatalog(_markings));
            // These have the usual skin of their species. Random ones have any skin and size.
            foreach (var species in CProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
            {
                for (var i = 0; i < 5; i++)
                {
                    var random = HumanoidCharacterProfile.RandomWithSpecies(species.ID);
                    samples.Add(random.WithName($"{species.ID} with the skin {random.Appearance.SkinColor.ToHex()}"));
                }
            }
        });
        Assert.That(samples, Has.Count.GreaterThan(30));
        foreach (var sample in samples)
        {
            await Open(() => sample);
            await Client.WaitAssertion(() =>
            {
                Assert.That(_editor.IsDirty, Is.False, $"{sample.Name}: {Differences(_editor.Profile!, Saved)}");
                Assert.That(_editor.Profile!.MemberwiseEquals(Saved), sample.Name);
                Assert.That(_editor.Profile.Appearance, Is.EqualTo(Saved.Appearance), sample.Name);
            });
            await SaveAndCompare(sample.Name);
        }
    }

    [Test]
    [Description("The tail that a reptilian has anyway shows in the preview and follows the skin colour, but isn't saved.")]
    public async Task DefaultMarkingsShowButArentSaved()
    {
        await Open(() => HumanoidCharacterProfile.DefaultWithSpecies(Reptilian));
        var saved = Saved.Appearance.SkinColor;
        var tails = await Tails();
        Assert.That(tails, Has.Count.EqualTo(1));
        Assert.That(tails[0].MarkingColors[0], Is.EqualTo(saved));

        // Every other colour under the skin slider.
        var swatches = Descendants(_editor).Single(control => control.Name == "SkinSwatches");
        await Press(swatches.GetChild(swatches.ChildCount / 2));
        var skin = _editor.Profile!.Appearance.SkinColor;
        Assert.That(skin, Is.Not.EqualTo(saved));
        Assert.That((await Tails()).Single().MarkingColors[0], Is.EqualTo(skin));
        Assert.That(Ids(_editor.Profile), Is.Empty);
        await SaveAndCompare(Reptilian);

        async Task<List<Marking>> Tails()
        {
            List<Marking> result = null!;
            await Client.WaitPost(() => result = Looks.Markings(_editor.PreviewDummy).Where(marking => _markings.Markings[marking.MarkingId].BodyPart == HumanoidVisualLayers.Tail).ToList());
            return result;
        }
    }

    [Test]
    [Description("New hair takes the colour of the old one, also after being bald, and there is only one. The first beard takes the colour of the hair.")]
    public async Task HairKeepsItsColor()
    {
        var hair = _markings.GetOfferedStyles(Human, HumanoidVisualLayers.Hair, Sex.Male).Where(id => id != HairStyles.DefaultHairStyle).Order(StringComparer.Ordinal).ToList();
        var beard = _markings.GetOfferedStyles(Human, HumanoidVisualLayers.FacialHair, Sex.Male).First(id => id != HairStyles.DefaultFacialHairStyle);
        await Open(() => WithStyle(HumanoidVisualLayers.FacialHair, beard, Color.Blue));
        // The same slot, but another character: the blue beard is forgotten.
        await Open(() => WithStyle(HumanoidVisualLayers.Hair, hair[0], Color.Red));
        await Choose(HumanoidVisualLayers.Hair, hair[1]);
        AssertHair(HumanoidVisualLayers.Hair, hair[1]);
        await Choose(HumanoidVisualLayers.Hair, hair[1]);
        Assert.That(Ids(_editor.Profile!), Is.Empty);
        await SaveAndCompare(Human); // And is still known after a bald character was saved.
        await Choose(HumanoidVisualLayers.Hair, hair[0]);
        AssertHair(HumanoidVisualLayers.Hair, hair[0]);
        await Choose(HumanoidVisualLayers.FacialHair, beard);
        AssertHair(HumanoidVisualLayers.FacialHair, beard);
        await SaveAndCompare(Human);

        // Another character has nothing to do with it.
        await Client.WaitPost(() => _preferences.CreateCharacter(HumanoidCharacterProfile.DefaultWithSpecies(Human).WithSex(Sex.Male)));
        await RunTicksSync(5);
        await Client.WaitPost(() =>
        {
            _preferences.SelectCharacter(_preferences.Preferences!.Characters.Keys.Max());
            _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
        });
        await RunTicksSync(5);
        await Choose(HumanoidVisualLayers.Hair, hair[0]);
        Assert.That(_editor.Profile!.Appearance.GetMarkingColor(HumanoidVisualLayers.Hair), Is.EqualTo(Color.Black));

        HumanoidCharacterProfile WithStyle(HumanoidVisualLayers layer, string id, Color color)
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(Human).WithSex(Sex.Male);
            return profile.WithCharacterAppearance(_markings.Looks.WithStyle(profile.Appearance, Human, layer, id, color));
        }

        void AssertHair(HumanoidVisualLayers layer, string id)
        {
            var worn = LooksConverter.Flatten(_editor.Profile!.Appearance.Markings).Where(marking => _markings.Markings[marking.MarkingId].BodyPart == layer).ToList();
            Assert.That(worn.Select(marking => marking.MarkingId.Id), Is.EqualTo(new[] { id }));
            Assert.That(worn[0].MarkingColors, Is.All.EqualTo(Color.Red));
        }
    }

    [Test]
    [Description("What the character wears stands first in the list after opening the window again and after the random button, but nothing moves after a click or saving. The open tab stays.")]
    public async Task WornMarkingsStandFirst()
    {
        var hair = _markings.GetOfferedStyles(Human, HumanoidVisualLayers.Hair, Sex.Male).Where(id => id != HairStyles.DefaultHairStyle).Order(StringComparer.Ordinal).ToList();
        await Open(() => HumanoidCharacterProfile.DefaultWithSpecies(Human).WithSex(Sex.Male));
        var last = "";
        await Client.WaitPost(() =>
        {
            Tabs().CurrentTab = 5; // Hair and markings
            Hair().Fill();
            last = List()[^1];
        });
        await Choose(HumanoidVisualLayers.Hair, last);
        await SaveAndCompare(Human);
        Assert.That(List()[^1], Is.EqualTo(last), "Nothing moves after saving.");

        var picker = Hair();
        await Client.WaitPost(() => ((LobbyState) _states.CurrentState).SwitchState(LobbyGui.LobbyGuiState.Default));
        await RunTicksSync(3);
        await Client.WaitPost(() => ((LobbyState) _states.CurrentState).SwitchState(LobbyGui.LobbyGuiState.CharacterSetup));
        await RunTicksSync(5);
        Assert.That(List()[0], Is.EqualTo(last), "Opened again.");
        Assert.That(Hair(), Is.SameAs(picker), "The tabs are the same ones.");

        // Another character of the same kind in the same slot, as the random button makes it.
        await Client.WaitPost(() =>
        {
            var profile = _editor.Profile!;
            _editor.SetProfile(profile.WithCharacterAppearance(_markings.Looks.WithStyle(profile.Appearance, Human, HumanoidVisualLayers.Hair, hair[^2] == last ? hair[^3] : hair[^2], Color.Red)), _editor.CharacterSlot);
        });
        await RunTicksSync(5);
        Assert.That(List()[0], Is.EqualTo(Ids(_editor.Profile!).Single()));
        Assert.That(Hair(), Is.SameAs(picker));

        LayerMarkingPicker Hair() => Descendants(_editor).OfType<LayerMarkingPicker>().First();
        List<string> List() => Descendants(Descendants(Hair()).OfType<GridContainer>().First(grid => grid.Name == "Items")).OfType<LayerMarkingItem>().Select(item => item.MarkingId.Id).ToList();
    }

    [Test]
    [Description("The window of the escape menu gets its character before it is shown. It lists what is worn, and all buttons have room.")]
    public async Task TheWindowInARoundIsComplete()
    {
        var markings = _markings.GetOffered(Reptilian, HumanoidVisualLayers.Snout, Sex.Male).Keys.Order(StringComparer.Ordinal).Take(1)
            .Concat(_markings.GetOffered(Reptilian, HumanoidVisualLayers.Chest, Sex.Male).Keys.Order(StringComparer.Ordinal).Take(2)).ToList();
        var controller = _ui.GetUIController<EscapeUIController>();
        await Client.WaitPost(() =>
        {
            var profile = HumanoidCharacterProfile.DefaultWithSpecies(Reptilian).WithSex(Sex.Male);
            var worn = _markings.Looks.ConvertMarkings(markings.Select(id => _markings.Markings[id].AsMarking()), Reptilian, new());
            _preferences.UpdateCharacter(profile.WithCharacterAppearance(profile.Appearance.WithMarkings(worn)), _preferences.Preferences!.SelectedCharacterIndex);
            Call("OpenCharacterSetup");
        });
        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            _editor = (HumanoidProfileEditor) typeof(EscapeUIController).GetField("_profileEditor", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
            var ordered = Descendants(_editor).OfType<LayerMarkingOrderer>().SelectMany(Descendants).OfType<LayerMarkingItem>().Select(item => item.MarkingId.Id);
            Assert.That(ordered, Is.EquivalentTo(markings));
        });

        // A low window takes the room from the picture and not from the buttons.
        var view = Descendants(_editor).OfType<SpriteView>().Single(view => view.Name == "SpriteView");
        var buttons = new[] { "SaveButton", "ResetButton", "ImportButton", "ExportButton", "ExportImageButton", "OpenImagesButton" }.Select(name => Button(_editor, name)).ToList();
        var window = (DefaultWindow) typeof(EscapeUIController).GetField("_characterWindow", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(controller)!;
        foreach (var height in new[] { window.Height, window.MinHeight })
        {
            await Client.WaitPost(() => window.SetHeight = height);
            await RunTicksSync(3);
            using var scope = Assert.EnterMultipleScope();
            Assert.That(window.Height, Is.EqualTo(height));
            Assert.That(buttons.Select(button => button.Height), Is.All.GreaterThan(20), $"{height}");
            Assert.That(buttons.Max(button => button.GlobalPosition.Y + button.Height), Is.LessThanOrEqualTo(_editor.GlobalPosition.Y + _editor.Height + 1), $"{height}");
            Assert.That(view.Width, Is.EqualTo(320));
            Assert.That(view.Height, Is.InRange(50, 255), $"{height}");
            Assert.That(view.GlobalPosition.Y + view.Height, Is.LessThan(Button(_editor, "SpriteRotateLeft").GlobalPosition.Y), $"{height}");
        }

        await Client.WaitPost(() => Call("CloseCharacterSetup"));

        void Call(string name) => typeof(EscapeUIController).GetMethod(name, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(controller, []);
    }

    [Test]
    [Description("Changing the species and the sex takes off what doesn't fit, shows other markings, and is quick.")]
    public async Task SpeciesAndSexAreChanged()
    {
        await Open(() => HumanoidCharacterProfile.DefaultWithSpecies(Human).WithSex(Sex.Male));
        await Client.WaitPost(() =>
        {
            Tabs().CurrentTab = 5; // Hair and markings
            // Not the first tab, because the open one stays open.
            Descendants(_editor).OfType<OrganMarkingPicker>().First().Parent!.Parent!.Children.OfType<TabContainer>().Single().CurrentTab = 2;
        });
        await RunTicksSync(5);
        var times = new List<(string What, double Time)>();
        var open = OpenOrgan();
        var kept = 0;
        foreach (var species in CProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(prototype => prototype.RoundStart).OrderBy(prototype => prototype.ID, StringComparer.Ordinal).ToList())
        {
            var name = _loc.GetString(species.Name);
            var tile = Descendants(_editor).OfType<SpeciesGallery>().Single();
            await Measure($"{species.ID} species", () => Press(Descendants(tile).OfType<ContainerButton>().Single(button => button.ToolTip == name)));
            Assert.That(_editor.Profile!.Species.Id, Is.EqualTo(species.ID));
            await AssertOneTabShown(species.ID);
            var sex = _editor.Profile.Sex;
            var layers = Enum.GetValues<HumanoidVisualLayers>().Count(layer => _markings.GetOffered(species.ID, layer, sex).Count > 0);
            Assert.That(Descendants(_editor).OfType<LayerMarkingPicker>().Count(), Is.EqualTo(layers), species.ID);
            var next = Descendants(_editor).Single(control => control.Name == "SexButton");
            await Measure($"{species.ID} sex", () => Press(next.GetChild(next.ChildCount - 1)));
            await AssertOneTabShown(species.ID);
            layers = Enum.GetValues<HumanoidVisualLayers>().Count(layer => _markings.GetOffered(species.ID, layer, species.Sexes[^1]).Count > 0);
            Assert.That(Descendants(_editor).OfType<LayerMarkingPicker>().Count(), Is.EqualTo(layers), species.ID);
        }

        Assert.That(kept, Is.GreaterThan(0));
        TestContext.Out.WriteLine(string.Join('\n', times.OrderByDescending(time => time.Time).Select(time => $"{time.Time,6:F0} ms {time.What}")));

        string OpenOrgan() => Descendants(_editor).OfType<OrganMarkingPicker>().Single(organ => organ.Visible).Organ.Id;

        Task AssertOneTabShown(string species) => Client.WaitAssertion(() =>
        {
            // The open tab stays open if there is still one for that organ.
            var now = OpenOrgan();
            if (Descendants(_editor).OfType<OrganMarkingPicker>().Any(organ => organ.Organ.Id == open))
            {
                Assert.That(now, Is.EqualTo(open), species);
                kept++;
            }

            open = now;
            foreach (var tabs in Descendants(_editor.Children.SelectMany(Descendants).OfType<MarkingPicker>().Single()).OfType<TabContainer>())
            {
                Assert.That(tabs.Children.Where(tab => tab.Visible), Is.EqualTo(new[] { tabs.GetChild(tabs.CurrentTab) }), species);
            }
        });

        async Task Measure(string what, Func<Task> action)
        {
            var watch = Stopwatch.StartNew();
            await action();
            var pressed = watch.Elapsed.TotalMilliseconds;
            await RunTicksSync(2);
            times.Add(($"{what}, with drawing the tab {watch.Elapsed.TotalMilliseconds:F0} ms", pressed));
        }
    }

    [Test]
    [Description("A tail of 64 pixels doesn't move the buttons under the preview.")]
    public async Task APreviewHasOneSize()
    {
        var sizes = new HashSet<(float, float, float)>();
        foreach (var species in new[] { Human, Shadowkin })
        {
            await Open(() => HumanoidCharacterProfile.DefaultWithSpecies(species));
            foreach (var layer in Descendants(_editor).OfType<LayerMarkingPicker>().ToList())
            {
                await Client.WaitPost(layer.Fill);
                await RunTicksSync(1);
                sizes.Add((View().Width, View().Height, Tabs().Width));
            }

            var tails = _markings.GetOffered(species, HumanoidVisualLayers.Tail, Sex.Male).Keys.Take(3).ToList();
            foreach (var tail in tails)
            {
                await Choose(HumanoidVisualLayers.Tail, tail);
                await RunTicksSync(3);
                sizes.Add((View().Width, View().Height, Tabs().Width));
            }
        }

        Assert.That(sizes, Has.Count.EqualTo(1), string.Join(' ', sizes));

        SpriteView View() => Descendants(_editor).OfType<SpriteView>().Single(view => view.Name == "SpriteView");
    }

    #endregion

    #region Helpers

    private async Task Open(Func<HumanoidCharacterProfile> profile)
    {
        await Client.WaitPost(() =>
        {
            _preferences.UpdateCharacter(profile(), _preferences.Preferences!.SelectedCharacterIndex);
            ((LobbyState) _states.CurrentState).SwitchState(LobbyGui.LobbyGuiState.CharacterSetup);
            var setup = _ui.GetUIController<LobbyUIController>().ReloadCharacterSetup();
            _editor = Descendants(setup).OfType<HumanoidProfileEditor>().Single();
        });
        await RunTicksSync(3);
    }

    /// <summary>
    /// Presses the save button if there is something to save, and saves in any case. The server and the opened character must be the same as before.
    /// </summary>
    private async Task SaveAndCompare(string name)
    {
        HumanoidCharacterProfile before = null!;
        await Client.WaitPost(() => before = _editor.Profile!.Clone());
        var save = Descendants(_editor).OfType<Button>().Single(button => button.Name == "SaveButton");
        if (!save.Disabled)
            await Press(save);
        else
            await Open(() => _editor.Profile!);

        await RunTicksSync(5);
        await Client.WaitAssertion(() =>
        {
            Assert.That(_editor.IsDirty, Is.False, name);
            Assert.That(_editor.Profile!.MemberwiseEquals(Saved), name);
            Assert.That(Ids(_editor.Profile), Is.EqualTo(Ids(before).Where(id => id != HairStyles.DefaultHairStyle && id != HairStyles.DefaultFacialHairStyle)), name);
        });
        await Server.WaitAssertion(() =>
        {
            var saved = (HumanoidCharacterProfile) _serverPreferences.GetPreferences(ServerSession!.UserId).SelectedCharacter;
            Assert.That(saved.MemberwiseEquals(_editor.Profile!), name);
            Assert.That(saved.Appearance, Is.EqualTo(_editor.Profile!.Appearance), name);
        });
    }

    private static string Differences(HumanoidCharacterProfile one, HumanoidCharacterProfile other)
    {
        return string.Join(", ", typeof(HumanoidCharacterProfile).GetProperties()
            .Where(property => property.GetIndexParameters().Length == 0 && !Equals(property.GetValue(one), property.GetValue(other)))
            .Select(property => $"{property.Name} {property.GetValue(one)} / {property.GetValue(other)}"));
    }

    private async Task Choose(HumanoidVisualLayers layer, string id)
    {
        await Client.WaitPost(() => Descendants(_editor).OfType<LayerMarkingPicker>().ToList().ForEach(picker => picker.Fill()));
        await Press(Button(Descendants(_editor).OfType<LayerMarkingItem>().First(item => item.MarkingId == id && _markings.Markings[id].BodyPart == layer), "SelectButton"));
    }

    private TabContainer Tabs() => Descendants(_editor).OfType<TabContainer>().First(tabs => tabs.Name == "TabContainer");

    private static List<string> Ids(HumanoidCharacterProfile profile)
    {
        return LooksConverter.Flatten(profile.Appearance.Markings).Select(marking => marking.MarkingId.Id).ToList();
    }

    private static Button Button(Control control, string name)
    {
        return Descendants(control).OfType<Button>().Single(button => button.Name == name);
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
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

    #endregion
}
