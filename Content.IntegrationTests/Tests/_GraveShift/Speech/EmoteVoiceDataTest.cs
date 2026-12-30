// SPDX-License-Identifier: AGPL-3.0-or-later

#nullable enable
using System.Linq;
using Content.IntegrationTests.Fixtures;
using Content.IntegrationTests.Fixtures.Attributes;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Speech.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Localization;

namespace Content.IntegrationTests.Tests._GraveShift.Speech;

/// <summary>
/// The voices that each species has for its emotes. A species without its own would scream like a human.
/// </summary>
[TestOf(typeof(SpeciesPrototype))]
public sealed class EmoteVoiceDataTest : GameTest
{
    [SidedDependency(Side.Server)] private ILocalizationManager _loc = default!;

    [Test]
    public async Task EverySpeciesHasAVoiceForEachSex()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
                {
                    Assert.That(species.DefaultSoundsBySex, Has.Length.EqualTo(Enum.GetValues<Sex>().Length), species.ID);
                    Assert.That(species.Voices, Is.Not.Empty, species.ID);

                    foreach (var voice in species.DefaultSoundsBySex.Concat(species.Voices))
                    {
                        Assert.That(SProtoMan.HasIndex(voice), Is.True, $"{species.ID}: there is no {voice}.");
                    }

                    // The usual voices of the sexes that a player can choose have to be in the picker.
                    foreach (var sex in species.Sexes)
                    {
                        Assert.That(species.Voices, Does.Contain(species.DefaultSoundsBySex[(int) sex]), $"{species.ID}, {sex}");
                    }
                }
            });
        });
    }

    [Test]
    public async Task ThePickerHasANameForEveryVoice()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>().Where(species => species.RoundStart))
                {
                    var names = species.Voices.Select(voice => SProtoMan.Index(voice).VoiceSelectorName).ToList();
                    Assert.That(names, Is.Unique, species.ID);
                    foreach (var name in names)
                    {
                        Assert.That(name.Id, Is.Not.EqualTo("humanoid-profile-editor-voice-none"), species.ID);
                        Assert.That(_loc.HasString(name), Is.True, $"{species.ID}: {name}");
                    }
                }
            });
        });
    }

    [Test]
    public async Task TheUsualVoicesAreThoseOfTheBody()
    {
        await Server.WaitAssertion(() =>
        {
            Assert.Multiple(() =>
            {
                foreach (var species in SProtoMan.EnumeratePrototypes<SpeciesPrototype>())
                {
                    // A cyborg is a species too, but has no such body.
                    var body = SProtoMan.Index(species.Prototype);
                    if (!body.HasComp<HumanoidAppearanceComponent>(SEntMan.ComponentFactory))
                        continue;

                    if (!body.TryComp<VocalComponent>(out var vocal, SEntMan.ComponentFactory) || vocal.Sounds == null)
                    {
                        Assert.Fail($"{species.ID}: {body.ID} has no sounds.");
                        continue;
                    }

                    foreach (var sex in Enum.GetValues<Sex>())
                    {
                        Assert.That(vocal.Sounds.TryGetValue(sex, out var sounds), Is.True, $"{species.ID}, {sex}");
                        Assert.That(species.DefaultSoundsBySex[(int) sex], Is.EqualTo(sounds), $"{species.ID}, {sex}");
                    }
                }
            });
        });
    }
}
