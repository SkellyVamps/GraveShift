// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using Content.Goobstation.Common.Speech;
using Content.Goobstation.Shared.CloneProjector;
using Content.Goobstation.Shared.Humanoid;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Server.Cloning;
using Content.Shared._Goobstation.Wizard.MagicMirror;
using Content.Shared._Shitcode.Heretic.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Inventory;
using Content.Shared.Preferences;
using Content.Shared.Speech.Components;
using Content.Shared.Speech.EntitySystems;
using Content.Shared.Station.Systems;
using Robust.Shared.GameObjects;
using Robust.Shared.IoC;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Speech;

/// <summary>
/// The voice from the character editor decides how the emotes of a character sound.
/// </summary>
[TestOf(typeof(VocalSystem))]
public sealed class EmoteVoiceTest : GameTest
{
    private static readonly ProtoId<EmoteSoundsPrototype> Masculine = "MaleHuman";
    private static readonly ProtoId<EmoteSoundsPrototype> Feminine = "FemaleHuman";
    private static readonly EntProtoId DemonHeart = "OrganMagicSlaughterHeart";

    [SidedDependency(Side.Server)] private StationSpawningSystem _spawning = default!;
    [SidedDependency(Side.Server)] private SharedHumanoidAppearanceSystem _humanoids = default!;
    [SidedDependency(Side.Server)] private SharedGoobHumanoidAppearanceSystem _goobHumanoids = default!;
    [SidedDependency(Side.Server)] private CloningSystem _cloning = default!;
    [SidedDependency(Side.Server)] private InventorySystem _inventory = default!;
    [SidedDependency(Side.Server)] private IDependencyCollection _dependencies = default!;

    public override PoolSettings PoolSettings => new() { Connected = true, Dirty = true };

    public override async Task DoSetup()
    {
        await base.DoSetup();
        await Pair.CreateTestMap();
    }

    [Test]
    public async Task ACharacterHasTheChosenVoice()
    {
        await Server.WaitAssertion(() =>
        {
            AssertVoice(Spawn("Human", Sex.Male, Feminine), Feminine);
            AssertVoice(Spawn("Human", Sex.Female, Masculine), Masculine);
            AssertVoice(Spawn("Vulpkanin", Sex.Male, "FemaleVulpkanin"), "FemaleVulpkanin");
        });
    }

    [Test]
    [TestCase("Harpy", Sex.Male, "FemaleHuman", "SoundsHarpyMale")]
    [TestCase("Harpy", Sex.Female, "MaleHuman", "SoundsHarpyFemale")]
    [TestCase("IPC", Sex.Unsexed, "MaleHuman", "UnisexIPC")]
    [TestCase("Moth", Sex.Male, "UnisexMoth", "MaleMoth")]
    [TestCase("Moth", Sex.Female, "UnisexMoth", "FemaleMoth")]
    [TestCase("Human", Sex.Female, "NoSuchVoice", "FemaleHuman")]
    [Description("A saved voice that the species does not have becomes the usual one for the sex.")]
    public async Task AnInvalidVoiceBecomesTheUsualOne(string species, Sex sex, string saved, string expected)
    {
        await Server.WaitAssertion(() =>
        {
            AssertVoice(Spawn(species, sex, saved), expected);

            var profile = Profile(species, sex, saved);
            profile.EnsureValid(ServerSession!, _dependencies);
            Assert.That(profile.Voice.Id, Is.EqualTo(expected));

            var body = Spawn(species, sex, saved);
            _humanoids.SetEmoteVoice(body, null);
            AssertVoice(body, expected);
        });
    }

    [Test]
    public async Task ACharacterFileWithoutAVoiceGetsTheUsualOne()
    {
        await Server.WaitAssertion(() =>
        {
            var text = _humanoids.ToDataNode(Profile("Human", Sex.Female, Masculine)).ToString();
            Assert.That(Read(text).Voice, Is.EqualTo(Masculine));

            var old = new Regex(@"^  voice:.*\n", RegexOptions.Multiline).Replace(text, string.Empty);
            Assert.That(old, Is.Not.EqualTo(text));
            Assert.That(Read(old).Voice, Is.EqualTo(Feminine));
        });

        HumanoidCharacterProfile Read(string text)
        {
            using var stream = new MemoryStream(Encoding.UTF8.GetBytes(text));
            return _humanoids.FromStream(stream, ServerSession!);
        }
    }

    [Test]
    public async Task ANewSexHasItsUsualVoice()
    {
        await Server.WaitAssertion(() =>
        {
            // Chosen against their sex, so the change brings the same sounds once and others the next time.
            var body = Spawn("Human", Sex.Male, Feminine);
            _goobHumanoids.SwapSex(body);
            AssertVoice(body, Feminine);
            _goobHumanoids.SwapSex(body);
            AssertVoice(body, Masculine);

            // Nothing changed.
            _humanoids.SetEmoteVoice(body, Feminine);
            _humanoids.SetSex(body, Sex.Male);
            AssertVoice(body, Feminine);

            var moth = Spawn("Moth", Sex.Male, "FemaleMoth");
            _humanoids.SetSex(moth, Sex.Unsexed);
            AssertVoice(moth, "UnisexMoth");
        });
    }

    [Test]
    public async Task TheWizardsMirrorChangesTheVoiceWithTheSex()
    {
        await Server.WaitAssertion(() =>
        {
            var body = Spawn("Human", Sex.Male, Feminine);
            Look(body, "Human", Sex.Male);
            AssertVoice(body, Feminine);
            Look(body, "Human", Sex.Female);
            Look(body, "Human", Sex.Male);
            AssertVoice(body, Masculine);

            // A new species keeps a voice that it has.
            _humanoids.SetEmoteVoice(body, Feminine);
            Look(body, "Oni", Sex.Male);
            AssertVoice(Find("Oni"), Feminine);
        });

        // A body can only change its species again in a later tick.
        await RunTicksSync(5);
        await Server.WaitAssertion(() =>
        {
            Look(Find("Oni"), "Harpy", Sex.Male);
            AssertVoice(Find("Harpy"), "SoundsHarpyMale");
        });

        void Look(EntityUid body, ProtoId<SpeciesPrototype> species, Sex sex)
        {
            var mirror = SSpawnAtPosition(null, TestMap!.GridCoords);
            var component = SEntMan.AddComponent<WizardMirrorComponent>(mirror);
            component.Target = body;
            component.AllowedSpecies = new HashSet<ProtoId<SpeciesPrototype>> { species };
            SEntMan.EventBus.RaiseLocalEvent(mirror, new WizardMirrorMessage(HumanoidCharacterProfile.DefaultWithSpecies(species).WithSex(sex))
            {
                UiKey = WizardMirrorUiKey.Key,
                Actor = body,
                Entity = SEntMan.GetNetEntity(mirror),
            });
        }

        EntityUid Find(ProtoId<SpeciesPrototype> species)
        {
            var found = new List<EntityUid>();
            var query = SEntMan.EntityQueryEnumerator<HumanoidAppearanceComponent>();
            while (query.MoveNext(out var uid, out var humanoid))
            {
                if (humanoid.Species == species)
                    found.Add(uid);
            }

            return found.Single();
        }
    }

    [Test]
    public async Task CopiesHaveTheVoice()
    {
        await Server.WaitAssertion(() =>
        {
            var original = Spawn("Human", Sex.Male, Feminine);
            Assert.That(_cloning.TryCloning(original, SEntMan.System<SharedTransformSystem>().GetMapCoordinates(original), "CloningPod", out var clone), Is.True);
            AssertVoice(clone!.Value, Feminine);

            // Somebody of another species who takes on their looks.
            var disguised = Spawn("Reptilian", Sex.Male, "MaleReptilian");
            _humanoids.CloneAppearance(original, disguised);
            AssertVoice(disguised, Feminine);

            // Only the looks that the species can have.
            var oni = Spawn("Oni", Sex.Female, Masculine);
            _humanoids.CloneSpeciesAppearance(original, oni);
            AssertVoice(oni, Feminine);
            var harpy = Spawn("Harpy", Sex.Female, "SoundsHarpyFemale");
            _humanoids.CloneSpeciesAppearance(original, harpy);
            AssertVoice(harpy, "SoundsHarpyMale");
        });
    }

    [Test]
    public async Task TheCosmicHelmetReplacesTheVoiceWhileWorn()
    {
        await Server.WaitAssertion(() =>
        {
            var body = Spawn("Human", Sex.Male, Feminine);
            var helmet = SSpawnAtPosition("ClothingHeadHelmetCosmicCult", TestMap!.GridCoords);
            Assert.That(_inventory.TryEquip(body, helmet, "head", silent: true, force: true), Is.True);
            AssertSounds(body, "CosmicEmotesMale");

            // A copy of the wearer has no helmet.
            Assert.That(_cloning.TryCloning(body, SEntMan.System<SharedTransformSystem>().GetMapCoordinates(body), "CloningPod", out var clone), Is.True);
            AssertVoice(clone!.Value, Feminine);

            // The helmet stays on through other changes.
            _humanoids.SetEmoteVoice(body, Masculine);
            AssertSounds(body, "CosmicEmotesMale");
            _humanoids.SetSex(body, Sex.Female);
            AssertSounds(body, "CosmicEmotesFemale");
            _humanoids.SetEmoteVoice(body, Masculine);

            Assert.That(_inventory.TryUnequip(body, "head", silent: true, force: true), Is.True);
            AssertVoice(body, Masculine);
        });
    }

    [Test]
    public async Task TheShadowCloakReplacesTheVoiceWhileWorn()
    {
        await Server.WaitAssertion(() =>
        {
            var body = Spawn("Human", Sex.Male, Feminine);
            Assert.That(Replacement(), Is.Null);
            SEntMan.AddComponent<ShadowCloakedComponent>(body);
            Assert.That(Replacement(), Is.EqualTo("ShadowCloak"));
            SEntMan.RemoveComponent<ShadowCloakedComponent>(body);
            Assert.That(Replacement(), Is.Null);
            AssertVoice(body, Feminine);

            string? Replacement()
            {
                var ev = new GetEmoteSoundsEvent();
                SEntMan.EventBus.RaiseLocalEvent(body, ref ev);
                return ev.EmoteSoundProtoId;
            }
        });
    }

    [Test]
    [Description("Sounds that something gives to a body win over the voice of the character.")]
    public async Task GivenSoundsReplaceTheVoice()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.That(SProtoMan.Index(DemonHeart).TryComp<SurgicalOrganComponent>(out var organ, SEntMan.ComponentFactory), Is.True);
            Check(organ!.OnAdd!, "SlaughterDemon");

            var projector = SProtoMan.EnumeratePrototypes<EntityPrototype>()
                .Where(prototype => !prototype.Abstract)
                .Select(prototype => prototype.TryComp<CloneProjectorComponent>(out var component, SEntMan.ComponentFactory) ? component : null)
                .First(component => component != null);
            Check(projector!.AddedComponents!, "UnisexSilicon");
        });

        void Check(ComponentRegistry given, string expected)
        {
            foreach (var sex in Enum.GetValues<Sex>())
            {
                var body = Spawn("Human", sex, Feminine);
                SEntMan.AddComponents(body, new ComponentRegistry { { "Vocal", given["Vocal"] } });
                AssertSounds(body, expected);
            }
        }
    }

    [Test]
    [TestCase("MobMonkey", "MonkeyMode", "MonkeyMode")]
    [TestCase("MobKobold", "MaleReptilian", "FemaleReptilian")]
    [TestCase("MobScurret", "Scurret", "Scurret")]
    public async Task AnimalsHaveTheirOwnSounds(string prototype, string male, string female)
    {
        await Server.WaitAssertion(() =>
        {
            var animal = SSpawnAtPosition(prototype, TestMap!.GridCoords);
            _humanoids.SetSex(animal, Sex.Male);
            AssertVoice(animal, male);
            _humanoids.SetSex(animal, Sex.Female);
            AssertVoice(animal, female);
        });
    }

    private static HumanoidCharacterProfile Profile(string species, Sex sex, ProtoId<EmoteSoundsPrototype> voice)
    {
        return HumanoidCharacterProfile.DefaultWithSpecies(species).WithSex(sex).WithVoice(voice);
    }

    private EntityUid Spawn(string species, Sex sex, ProtoId<EmoteSoundsPrototype> voice)
    {
        return _spawning.SpawnPlayerMob(TestMap!.GridCoords, null, Profile(species, sex, voice), null);
    }

    private void AssertVoice(EntityUid uid, ProtoId<EmoteSoundsPrototype> voice)
    {
        Assert.That(SComp<HumanoidAppearanceComponent>(uid).EmoteVoice, Is.EqualTo(voice), SToPrettyString(uid));
        AssertSounds(uid, voice);
    }

    private void AssertSounds(EntityUid uid, ProtoId<EmoteSoundsPrototype> sounds)
    {
        Assert.That(SComp<VocalComponent>(uid).EmoteSounds, Is.EqualTo(sounds), SToPrettyString(uid));
    }
}
