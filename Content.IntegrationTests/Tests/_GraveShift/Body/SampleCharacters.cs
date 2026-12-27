// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Linq;
using Content.Goobstation.Common._GraveShift.VoiceChat;
using Content.Goobstation.Common.Barks;
using Content.Shared.Chat.Prototypes;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Content.Shared.Preferences;
using Content.Shared.Preferences.Loadouts;
using Content.Shared.Roles;
using Content.Shared.Traits;
using Robust.Shared.Enums;
using Robust.Shared.Maths;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Characters that a player could have saved: one of every species and all the odd ones. The name of a character says what it is for.
/// </summary>
public static class SampleCharacters
{
    private static readonly ProtoId<SpeciesPrototype> Human = "Human";
    private static readonly ProtoId<SpeciesPrototype> Harpy = "Harpy";
    private static readonly ProtoId<SpeciesPrototype> Ipc = "IPC";
    private static readonly ProtoId<MarkingPrototype> PlainHair = "HumanHairAfro";
    private static readonly ProtoId<MarkingPrototype> HairOfTwoPictures = "HumanHairLongovereye";
    private static readonly ProtoId<MarkingPrototype> PlainBeard = "HumanFacialHairFullbeard";
    private static readonly ProtoId<MarkingPrototype> BeardOfTwoPictures = "FloralBeard";
    private static readonly ProtoId<BarkPrototype> Bark = "Alto";
    private static readonly ProtoId<EmoteSoundsPrototype> Voice = "FemaleHuman";
    private static readonly ProtoId<JobPrototype> Captain = "Captain";
    private static readonly ProtoId<JobPrototype> Passenger = "Passenger";
    private static readonly ProtoId<AntagPrototype> Traitor = "Traitor";
    private static readonly ProtoId<TraitPrototype> Trait = "ByondYourPrime";
    private static readonly ProtoId<RoleLoadoutPrototype> CaptainLoadout = "JobCaptain";
    private static readonly ProtoId<LoadoutGroupPrototype> CaptainHead = "CaptainHead";
    private static readonly ProtoId<LoadoutPrototype> CaptainHat = "CaptainHead";

    /// <summary>
    /// A colour that no other number below 250 gives. Some are see-through.
    /// </summary>
    public static Color MakeColor(int number)
    {
        return new Color((byte) (number * 7 + 13), (byte) (number * 31 + 101), (byte) (number * 83 + 7), (byte) (number % 5 == 3 ? 128 : 255));
    }

    public static CharacterMarking MakeMarking(MarkingCatalog catalog, string id, ref int color)
    {
        var colors = new Color[catalog.GetColorCount(id) ?? 1];
        for (var i = 0; i < colors.Length; i++)
        {
            colors[i] = MakeColor(color++ % 250);
        }

        return new CharacterMarking(id, colors);
    }

    /// <summary>
    /// As many markings of every kind as the species may have, taken from all over the list.
    /// </summary>
    public static CharacterLook MakeFullLook(MarkingCatalog catalog, SpeciesPrototype species, Sex sex, int extra = 0)
    {
        var color = species.ID.Length * 3;
        var markings = new List<CharacterMarking>();
        foreach (var group in catalog.GetGroups(species, sex))
        {
            // Two of the kinds that have no limit.
            var count = Math.Min(group.Limit == int.MaxValue ? 2 : group.Limit + extra, group.Markings.Count);
            for (var i = 0; i < count; i++)
            {
                markings.Add(MakeMarking(catalog, group.Markings[(i * 2 + 1) * group.Markings.Count / (count * 2)], ref color));
            }
        }

        var hair = catalog.GetHair(species, sex);
        var beards = catalog.GetBeards(species, sex);
        return new CharacterLook(hair.Count > 0 ? hair[hair.Count / 3] : HairStyles.DefaultHairStyle.Id,
            MakeColor(200),
            beards.Count > 0 ? beards[beards.Count / 3] : HairStyles.DefaultFacialHairStyle.Id,
            MakeColor(210),
            MakeColor(220),
            // Every species allows other skin colours. This one is right for all.
            HumanoidCharacterAppearance.DefaultWithSpecies(species.ID).SkinColor,
            markings);
    }

    public static List<HumanoidCharacterProfile> Make(IPrototypeManager prototypes, MarkingCatalog catalog)
    {
        var result = new List<HumanoidCharacterProfile>();
        var human = prototypes.Index(Human);

        void Add(string name, SpeciesPrototype species, CharacterLook look, Func<HumanoidCharacterProfile, HumanoidCharacterProfile>? change = null)
        {
            var profile = new HumanoidCharacterProfile()
                .WithSpecies(species.ID)
                .WithSex(species.Sexes[0])
                .WithVoice(species.DefaultSoundsBySex[(int) species.Sexes[0]])
                .WithHeight(species.DefaultHeight)
                .WithWidth(species.DefaultWidth)
                .WithName(name);
            profile = look.ApplyTo(profile);
            result.Add(change?.Invoke(profile) ?? profile);
        }

        foreach (var species in prototypes.EnumeratePrototypes<SpeciesPrototype>().OrderBy(species => species.ID, StringComparer.Ordinal))
        {
            Add($"species {species.ID}", species, MakeFullLook(catalog, species, species.Sexes[0]));
        }

        var plain = new CharacterLook(PlainHair, MakeColor(1), PlainBeard, MakeColor(1), MakeColor(3), Color.FromHex("#C09070FF"), []);
        var color = 20;
        List<CharacterMarking> Some(int count) => MakeFullLook(catalog, human, Sex.Male).Markings.TakeLast(count).ToList();

        Add("beard in another colour", human, plain with { BeardColor = MakeColor(2), Markings = Some(3) });
        Add("bald with a beard", human, plain with { Hair = HairStyles.DefaultHairStyle, BeardColor = MakeColor(4), Markings = Some(2) });
        Add("hair without a beard", human, plain with { Beard = HairStyles.DefaultFacialHairStyle, Markings = Some(2) });
        Add("hair and beard of two pictures", human, plain with { Hair = HairOfTwoPictures, Beard = BeardOfTwoPictures, BeardColor = MakeColor(5), Markings = Some(1) });
        Add("hair and beard without markings", human, plain with { BeardColor = MakeColor(6) });

        var harpy = prototypes.Index(Harpy);
        Add("wings and tail", harpy, plain with
        {
            Markings = catalog.GetGroups(harpy, harpy.Sexes[0])
                .Where(group => group.Name is "Wings" or "Tail")
                .Select(group => MakeMarking(catalog, group.Markings[^1], ref color))
                .ToList(),
        });

        Add("at the limits", human, MakeFullLook(catalog, human, Sex.Male));
        Add("above the limits", human, MakeFullLook(catalog, human, Sex.Male, 2));

        var known = Some(2);
        Add("unknown marking", human, plain with { Markings = [known[0], new CharacterMarking("MarkingFromAnotherServer", [MakeColor(7), MakeColor(8)]), known[1]] });
        var several = MakeFullLook(catalog, human, Sex.Male).Markings.First(marking => marking.Colors.Length > 1 && marking.Id != known[0].Id);
        Add("too many and too few colours",
            human,
            plain with { Markings = [known[0] with { Colors = [..known[0].Colors, MakeColor(9)] }, several with { Colors = [several.Colors[0]] }] });

        var ipc = prototypes.Index(Ipc);
        var allowed = catalog.GetGroups(human, Sex.Male).SelectMany(group => group.Markings).ToHashSet();
        var foreign = MakeFullLook(catalog, ipc, ipc.Sexes[0]).Markings.First(marking => !allowed.Contains(marking.Id));
        Add("marking of another species", human, plain with { Markings = [foreign, ..known] });

        Add("smallest", human, plain, profile => profile.WithHeight(human.MinHeight).WithWidth(human.MinWidth));
        Add("largest", human, plain, profile => profile.WithHeight(human.MaxHeight).WithWidth(human.MaxWidth));
        Add("odd size", human, plain, profile => profile.WithHeight(1.0371f).WithWidth(0.9123f));
        Add("every setting",
            human,
            plain with { Markings = Some(4) },
            profile =>
            {
                var loadout = new RoleLoadout(CaptainLoadout) { EntityName = "Cap 'Tain" };
                loadout.SelectedLoadouts[CaptainHead] = [new Loadout { Prototype = CaptainHat }];
                return new HumanoidCharacterProfile(profile.Name,
                        "Says \"hi\", it's Zoë\nand 100% {fine}; [bold]--",
                        human.ID,
                        1.1f,
                        0.95f,
                        42,
                        Sex.Female,
                        Voice,
                        Gender.Epicene,
                        profile.Appearance,
                        SpawnPriorityPreference.Cryosleep,
                        new Dictionary<ProtoId<JobPrototype>, JobPriority> { [Captain] = JobPriority.High, [Passenger] = JobPriority.Low },
                        PreferenceUnavailableMode.StayInLobby,
                        [Traitor],
                        [Trait],
                        new Dictionary<string, RoleLoadout> { [CaptainLoadout.Id] = loadout },
                        Bark)
                    .WithCharacterVoice(new VoiceProfile(-1.5f, 1.25f, -0.3f, 0.2f, 0.1f, 0.6f, 0.4f))
                    .WithSpeciesVoiceEffect(true);
            });
        return result;
    }
}
