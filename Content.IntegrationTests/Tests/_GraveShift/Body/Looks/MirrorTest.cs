// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Content.Client._Shitcode.Wizard.MagicMirror;
using Content.Client.Humanoid;
using Content.Client.MagicMirror;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.IntegrationTests.Tests.Interaction;
using Content.Server.Administration.Managers;
using Content.Shared._Goobstation.Wizard.MagicMirror;
using Content.Shared._Shitmed.DoAfter;
using Content.Shared.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.MagicMirror;
using Content.Shared.Preferences;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body.Looks;

/// <summary>
/// The windows that change looks in a round, with a connected client: the magic mirror, the mirror of the wizard and the window
/// for admins. For the mirrors also what the server makes of a client that sends what it may not.
/// </summary>
[TestOf(typeof(MagicMirrorSystem))]
public sealed class MirrorTest : InteractionTest
{
    private const string Human = "MobHuman";
    private const string Scissors = "BarberScissors";
    private const string WizardMirror = "WizardMirror";

    private const string OldHair = "HumanHairBob";
    private const string NewHair = "HumanHairAfro";
    private const string Beard = "HumanFacialHairAbe";
    private const string ReptilianHorns = "LizardHornsCurled";

    private static readonly ProtoId<MarkingsGroupPrototype> HumanGroup = "Human";
    private static readonly ProtoId<OrganCategoryPrototype> Head = "Head";
    private static readonly ProtoId<OrganCategoryPrototype> Torso = "Torso";

    [SidedDependency(Side.Server)] private readonly SharedHumanoidAppearanceSystem _humanoids = default!;
    [SidedDependency(Side.Server)] private readonly MarkingManager _markings = default!;
    [SidedDependency(Side.Server)] private readonly IAdminManager _admins = default!;

    protected override string PlayerPrototype => Human;

    private EntityUid Body => STarget!.Value;

    /// <summary>
    /// Somebody with brown hair, a scar and a tattoo, and scissors in the hand of the player.
    /// </summary>
    private async Task<NetEntity> StartWithScissors()
    {
        await SpawnTarget(Human);
        await Server.WaitPost(() =>
        {
            Dress(Body);
            Dress(SPlayer);
        });
        return await PlaceInHands(Scissors);
    }

    private void Dress(EntityUid body)
    {
        _humanoids.LoadProfile(body, HumanoidCharacterProfile.DefaultWithSpecies().WithSex(Sex.Male).WithCharacterAppearance(
            new HumanoidCharacterAppearance(Color.Blue, Color.FromHex("#C8A078"), All((Head, HumanoidVisualLayers.Hair, [Make(OldHair, Color.Brown)])))));
    }

    private static Marking Make(string id, params Color[] colors)
    {
        return new Marking(id, colors.ToList());
    }

    private static Dictionary<ProtoId<OrganCategoryPrototype>, Dictionary<HumanoidVisualLayers, List<Marking>>> All(
        params (ProtoId<OrganCategoryPrototype> Organ, HumanoidVisualLayers Layer, List<Marking> Markings)[] layers)
    {
        return layers.GroupBy(layer => layer.Organ).ToDictionary(organ => organ.Key, organ => organ.ToDictionary(layer => layer.Layer, layer => layer.Markings));
    }

    private List<Marking> Worn(EntityUid body, HumanoidVisualLayers layer)
    {
        return _humanoids.TryGetMarkings(body, layer, out var markings) ? markings.ToList() : [];
    }

    private string[] Names(EntityUid body, HumanoidVisualLayers layer)
    {
        return Worn(body, layer).Select(marking => marking.MarkingId.Id).ToArray();
    }

    private static MarkingsViewModel Model(object owner)
    {
        return (MarkingsViewModel) owner.GetType().GetField("_markingsModel", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(owner)!;
    }

    private static IEnumerable<Control> Descendants(Control control)
    {
        return control.Children.SelectMany(child => Descendants(child).Prepend(child));
    }

    private static int CountTabs(Control control)
    {
        return control.Children.Sum(child => CountTabs(child) + (child is LayerMarkingPicker ? 1 : 0));
    }

    /// <summary>
    /// How long the player needs for something. The hands of a human are a bit faster than the usual time, for everything.
    /// </summary>
    private TimeSpan TimeFor(float seconds)
    {
        var multiplier = new GetDoAfterDelayMultiplierEvent();
        SEntMan.EventBus.RaiseLocalEvent(SPlayer, multiplier);
        return TimeSpan.FromSeconds(seconds * multiplier.Multiplier);
    }

    private async Task Press(Button button)
    {
        await ClickControl(button);
        await RunTicks(5);
    }

    [Test]
    [Description("Choosing changes nothing yet. Everything is put on in one go, 7 seconds after the button was pressed.")]
    public async Task HairOfSomebodyElse()
    {
        var scissors = await StartWithScissors();
        await Interact(awaitDoAfters: false);
        Assert.That(TryGetBui(MagicMirrorUiKey.Key, out var bui, scissors));
        var window = GetWindow<MagicMirrorWindow>();
        Assert.That((window.Apply.Disabled, window.Reset.Disabled), Is.EqualTo((true, true)));

        var model = Model(bui!);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CountTabs(window), Is.EqualTo(2));
            Assert.That(model.OrganData.Keys, Is.EquivalentTo(new[] { Head }));
            Assert.That(model.OrganData[Head].Layers, Is.EquivalentTo(new[] { HumanoidVisualLayers.Hair, HumanoidVisualLayers.FacialHair }));
            Assert.That(model.TrySelectMarking(Head, HumanoidVisualLayers.Hair, NewHair));
            model.TrySetMarkingColor(Head, HumanoidVisualLayers.Hair, NewHair, 0, Color.Lime);
            Assert.That(model.TrySelectMarking(Head, HumanoidVisualLayers.FacialHair, Beard));
        });
        await RunTicks(10);
        Assert.That(ActiveDoAfters, Is.Empty);
        Assert.That(Names(Body, HumanoidVisualLayers.Hair), Is.EqualTo(new[] { OldHair }));

        // Back to what is worn, and again.
        await Press(window.Reset);
        Assert.That((window.Apply.Disabled, model.IsMarkingSelected(Head, HumanoidVisualLayers.Hair, OldHair)), Is.EqualTo((true, true)));
        await Client.WaitPost(() =>
        {
            model.TrySelectMarking(Head, HumanoidVisualLayers.Hair, NewHair);
            model.TrySetMarkingColor(Head, HumanoidVisualLayers.Hair, NewHair, 0, Color.Lime);
            model.TrySelectMarking(Head, HumanoidVisualLayers.FacialHair, Beard);
        });
        // The tab for beards.
        List<LayerMarkingPicker> tabs = [];
        await Client.WaitPost(() =>
        {
            tabs = Descendants(window).OfType<LayerMarkingPicker>().ToList();
            ((TabContainer) tabs[1].Parent!).CurrentTab = 1;
        });
        await Press(window.Apply);
        Assert.That(ActiveDoAfters.Single().Args.Delay, Is.EqualTo(TimeFor(7)).Within(TimeSpan.FromMilliseconds(1)));
        Assert.That(Names(Body, HumanoidVisualLayers.Hair), Is.EqualTo(new[] { OldHair }));

        await AwaitDoAfters();
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Names(Body, HumanoidVisualLayers.Hair), Is.EqualTo(new[] { NewHair }));
            Assert.That(Worn(Body, HumanoidVisualLayers.Hair).SelectMany(marking => marking.MarkingColors), Is.All.EqualTo(Color.Lime));
            Assert.That(Names(Body, HumanoidVisualLayers.FacialHair), Is.EqualTo(new[] { Beard }));
            Assert.That(Names(SPlayer, HumanoidVisualLayers.Hair), Is.EqualTo(new[] { OldHair }));
            Assert.That(window.Apply.Disabled, "Everything that was chosen is worn now.");
            Assert.That(model.IsMarkingSelected(Head, HumanoidVisualLayers.Hair, NewHair));
            Assert.That(Descendants(window).OfType<LayerMarkingPicker>(), Is.EqualTo(tabs), "The tabs aren't built anew,");
            Assert.That(((TabContainer) tabs[1].Parent!).CurrentTab, Is.EqualTo(1), "and the open one stays open.");
        }

        await Client.WaitPost(() => model.TryDeselectMarking(Head, HumanoidVisualLayers.FacialHair, Beard));
        await Press(window.Reset);
        Assert.That(model.IsMarkingSelected(Head, HumanoidVisualLayers.FacialHair, Beard));
        Assert.That(((TabContainer) tabs[1].Parent!).CurrentTab, Is.EqualTo(1));
    }

    [Test]
    [Description("It takes a third of the time on oneself.")]
    public async Task OwnHair()
    {
        var scissors = await StartWithScissors();
        await UseInHand();
        await RunTicks(10);
        await SendBui(MagicMirrorUiKey.Key, new MagicMirrorSelectMessage(All((Head, HumanoidVisualLayers.Hair, [])), Player), scissors);
        Assert.That(ActiveDoAfters.Single().Args.Delay, Is.EqualTo(TimeFor(7f / 3)).Within(TimeSpan.FromMilliseconds(1)));
        await AwaitDoAfters();
        Assert.That(Names(SPlayer, HumanoidVisualLayers.Hair), Is.Empty);
        Assert.That(Names(Body, HumanoidVisualLayers.Hair), Is.EqualTo(new[] { OldHair }));
    }

    [Test]
    [Description("The server takes only what the window offers, and leaves everything else as it is.")]
    public async Task AClientCannotCheat()
    {
        var scissors = await StartWithScissors();
        await Interact(awaitDoAfters: false);
        var notHuman = _markings.MarkingsByLayer(HumanoidVisualLayers.Hair).Values.First(hair => !_markings.CanBeApplied(HumanGroup, Sex.Male, hair)).ID;
        var paint = _markings.GetOffered("Human", HumanoidVisualLayers.Head, Sex.Male).Keys.First();
        var tattoo = _markings.GetOffered("Human", HumanoidVisualLayers.Chest, Sex.Male).Keys.First();
        Dictionary<HumanoidVisualLayers, string[]> before = [];
        await Server.WaitPost(() => before = Enum.GetValues<HumanoidVisualLayers>().ToDictionary(layer => layer, layer => Names(Body, layer)));

        // For the player, but the scissors are at somebody else.
        await SendBui(MagicMirrorUiKey.Key, new MagicMirrorSelectMessage(All((Head, HumanoidVisualLayers.Hair, [])), Player), scissors);
        Assert.That(ActiveDoAfters, Is.Empty);

        // Nothing of this is allowed.
        await SendBui(MagicMirrorUiKey.Key,
            new MagicMirrorSelectMessage(All(
                    (Head, HumanoidVisualLayers.Hair, [Make(notHuman, Color.Red), Make("NoSuchMarking", Color.Red), Make(Beard, Color.Red), Make(OldHair, Color.Brown)]),
                    (Head, HumanoidVisualLayers.Head, [Make(paint, Color.Red)]),
                    (Head, HumanoidVisualLayers.HeadTop, [Make(ReptilianHorns, Color.Red)]),
                    (Torso, HumanoidVisualLayers.Chest, [Make(tattoo, Color.Red)]),
                    (Torso, HumanoidVisualLayers.Hair, [Make(NewHair, Color.Red)])),
                Target!.Value),
            scissors);
        Assert.That(ActiveDoAfters, Is.Empty, "Nothing is left that would change anything.");

        // Too many, twice the same, strange colours, and said not to count.
        await SendBui(MagicMirrorUiKey.Key,
            new MagicMirrorSelectMessage(All((Head, HumanoidVisualLayers.Hair,
                    [
                        Make(NewHair, new Color(5, float.NaN, -1), Color.Red, Color.Red) with { Forced = true },
                        Make(NewHair, Color.Red) with { Forced = true },
                        Make("HumanHairBigafro", Color.Red) with { Forced = true },
                    ])),
                Target!.Value),
            scissors);
        await AwaitDoAfters();
        await Server.WaitAssertion(() =>
        {
            var hair = Worn(Body, HumanoidVisualLayers.Hair).Single();
            using var scope = Assert.EnterMultipleScope();
            Assert.That(hair.MarkingId.Id, Is.EqualTo(NewHair));
            Assert.That(hair.MarkingColors, Is.EqualTo(new[] { new Color(1f, 0f, 0f) }));
            Assert.That(hair.Forced, Is.False);
            foreach (var layer in before.Keys.Where(layer => layer != HumanoidVisualLayers.Hair))
                Assert.That(Names(Body, layer), Is.EqualTo(before[layer]), layer.ToString());
        });
    }

    [Test]
    [Description("What somebody wears may stay and be recoloured, even if nobody could choose it and it is above the limit.")]
    public async Task WhatIsWornMayStay()
    {
        var scissors = await StartWithScissors();
        var notHuman = _markings.MarkingsByLayer(HumanoidVisualLayers.Hair).Values.First(hair => hair.Sprites.Count == 1 && !_markings.CanBeApplied(HumanGroup, Sex.Male, hair)).ID;
        await Server.WaitPost(() => _humanoids.SetLayers(Body, All((Head, HumanoidVisualLayers.Hair, [Make(notHuman, Color.Red), Make(OldHair, Color.Red)]))));
        await Interact(awaitDoAfters: false);
        await SendBui(MagicMirrorUiKey.Key,
            new MagicMirrorSelectMessage(All((Head, HumanoidVisualLayers.Hair, [Make(NewHair, Color.Lime), Make(notHuman, Color.Lime), Make(OldHair, Color.Red)])), Target!.Value),
            scissors);
        await AwaitDoAfters();
        Assert.That(Names(Body, HumanoidVisualLayers.Hair), Is.EqualTo(new[] { notHuman, OldHair }));
        Assert.That(Worn(Body, HumanoidVisualLayers.Hair)[0].MarkingColors, Is.All.EqualTo(Color.Lime));
    }

    [TestCase(false)]
    [TestCase(true)]
    [Description("Nothing changes for somebody who walks away, whether before or after the button was pressed.")]
    public async Task ATargetWalksAway(bool started)
    {
        var scissors = await StartWithScissors();
        await Interact(awaitDoAfters: false);
        var message = new MagicMirrorSelectMessage(All((Head, HumanoidVisualLayers.Hair, [])), Target!.Value);
        if (started)
        {
            await SendBui(MagicMirrorUiKey.Key, message, scissors);
            Assert.That(ActiveDoAfters.Count(), Is.EqualTo(1));
        }

        await Server.WaitPost(() =>
        {
            var coords = SEntMan.GetCoordinates(TargetCoords);
            Transform.SetCoordinates(Body, new EntityCoordinates(coords.EntityId, coords.Position + new System.Numerics.Vector2(5, 0)));
            if (started)
                return;

            // The window is still open in this tick.
            SEntMan.EventBus.RaiseLocalEvent(SEntMan.GetEntity(scissors), new MagicMirrorSelectMessage(message.Markings, message.Target)
            {
                UiKey = MagicMirrorUiKey.Key,
                Actor = SPlayer,
                Entity = scissors,
            });
        });
        await RunTicks(10);
        Assert.That(ActiveDoAfters, Is.Empty);
        await RunSeconds(8);
        Assert.That(Names(Body, HumanoidVisualLayers.Hair), Is.EqualTo(new[] { OldHair }));
    }

    [Test]
    [Description("The window of the wizard's mirror changes species, skin and markings. The skin may have any colour.")]
    public async Task TheMirrorOfTheWizard()
    {
        await Server.WaitPost(() => Dress(SPlayer));
        await SpawnTarget(WizardMirror);
        await Server.WaitPost(() => InteractSys.InteractionActivate(SPlayer, Body));
        await RunTicks(15);
        var window = GetWindow<WizardMirrorWindow>();
        var model = Model(window);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CountTabs(window), Is.GreaterThan(5));
            Assert.That(model.IsMarkingSelected(Head, HumanoidVisualLayers.Hair, OldHair));
            Assert.That(model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, ReptilianHorns), Is.False);

            window.Profile = window.Profile!.WithCharacterAppearance(window.Profile.Appearance.WithSkinColor(Color.HotPink));
            // The picture shows a skin that no human in the character editor can have, after a small change and when it is made anew.
            foreach (var method in new[] { "ReloadProfilePreview", "ReloadPreview" })
            {
                typeof(WizardMirrorWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, []);
                Assert.That(CEntMan.System<SharedHumanoidAppearanceSystem>().TryGetColors(window.PreviewDummy, out var shown, out _));
                Assert.That(shown, Is.EqualTo(Color.HotPink), method);
            }

            SelectSpecies(window, "Reptilian");
            Assert.That(window.Profile!.Species.Id, Is.EqualTo("Reptilian"));
            Assert.That(model.OrganData[Head].Group.Id, Is.EqualTo("Reptilian"));
            Assert.That(model.IsMarkingSelected(Head, HumanoidVisualLayers.Hair, OldHair), Is.False, "Reptilians have no hair.");

            Assert.That(model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, ReptilianHorns));
            window.Profile = window.Profile.WithCharacterAppearance(window.Profile.Appearance.WithSkinColor(Color.HotPink));
        });
        await RunTicks(5);
        await ClickControl<WizardMirrorWindow>("SaveButton");
        await RunTicks(10);
        await Server.WaitAssertion(() =>
        {
            // Another species means another body.
            var player = SEntMan.AllEntities<HumanoidAppearanceComponent>().Single(body => !SEntMan.IsPaused(body)).Owner;
            Assert.That(player, Is.Not.EqualTo(SPlayer));
            Assert.That(_humanoids.TryGetColors(player, out var skin, out _));
            using var scope = Assert.EnterMultipleScope();
            Assert.That(Names(player, HumanoidVisualLayers.HeadTop), Is.EqualTo(new[] { ReptilianHorns }));
            Assert.That(Names(player, HumanoidVisualLayers.Hair), Is.Empty);
            Assert.That(skin, Is.EqualTo(Color.HotPink));
        });
    }

    private static void SelectSpecies(WizardMirrorWindow window, string species)
    {
        typeof(WizardMirrorWindow).GetMethod("SetSpecies", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, [species]);
    }

    [Test]
    [Description("The window for admins changes at once, also what isn't meant for the species, and the pictures of the body. Only for admins.")]
    public async Task TheWindowForAdmins()
    {
        await StartWithScissors();
        await Server.WaitPost(() => SUiSys.OpenUi(Body, HumanoidMarkingModifierKey.Key, SPlayer));
        await RunTicks(15);
        Assert.That(TryGetBui(HumanoidMarkingModifierKey.Key, out var bui));
        var window = GetWindow<HumanoidMarkingModifierWindow>();
        var model = Model(bui!);
        await Client.WaitAssertion(() =>
        {
            Assert.That(CountTabs(window), Is.GreaterThan(5));
            Assert.That(model.IsMarkingSelected(Head, HumanoidVisualLayers.Hair, OldHair));
            Assert.That(model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, ReptilianHorns), Is.False);
        });
        await ClickControl(window.RespectGroupSex);
        await ClickControl(window.RespectLimits);
        await Client.WaitAssertion(() =>
        {
            Assert.That(model.TrySelectMarking(Head, HumanoidVisualLayers.HeadTop, ReptilianHorns));
            Assert.That(model.TrySelectMarking(Head, HumanoidVisualLayers.Hair, NewHair));
            window.OnLayerInfoModified!(HumanoidVisualLayers.Chest, new CustomBaseLayerInfo(null, Color.Lime));
        });
        await RunTicks(10);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Names(Body, HumanoidVisualLayers.HeadTop), Is.EqualTo(new[] { ReptilianHorns }));
            Assert.That(Names(Body, HumanoidVisualLayers.Hair), Is.EquivalentTo(new[] { OldHair, NewHair }));
            Assert.That(_humanoids.CopyCustomBaseLayers(Body)[HumanoidVisualLayers.Chest].Color, Is.EqualTo(Color.Lime));
        }

        // The window never sends a picture that doesn't exist, but a changed client could.
        await Client.WaitPost(() => window.OnLayerInfoModified!(HumanoidVisualLayers.Chest, new CustomBaseLayerInfo(null, Color.Red) with { Id = "NoSuchPicture" }));
        await RunTicks(10);
        Assert.That(_humanoids.CopyCustomBaseLayers(Body)[HumanoidVisualLayers.Chest].Color, Is.EqualTo(Color.Lime));

        await Server.WaitPost(() => _admins.DeAdmin(ServerSession!));
        await Client.WaitPost(() =>
        {
            model.TryDeselectMarking(Head, HumanoidVisualLayers.HeadTop, ReptilianHorns);
            window.OnLayerInfoModified!(HumanoidVisualLayers.Chest, null);
        });
        await RunTicks(10);
        using (Assert.EnterMultipleScope())
        {
            Assert.That(Names(Body, HumanoidVisualLayers.HeadTop), Is.EqualTo(new[] { ReptilianHorns }));
            Assert.That(_humanoids.CopyCustomBaseLayers(Body), Contains.Key(HumanoidVisualLayers.Chest));
        }

        await Server.WaitPost(() => _admins.ReAdmin(ServerSession!));
    }
}
