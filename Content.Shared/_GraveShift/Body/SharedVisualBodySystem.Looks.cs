// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared._GraveShift.Body;
using Content.Shared.Humanoid;
using Content.Shared.Humanoid.Markings;
using Content.Shared.Humanoid.Prototypes;
using Robust.Shared.Network;
using Robust.Shared.Prototypes;
using Robust.Shared.Serialization.Manager;

namespace Content.Shared.Body;

// What official's system doesn't have: reading the organs of a body, changing a single one, and looks as one record. Used by
// SharedHumanoidAppearanceSystem and MarkingLayoutSystem. Everybody else goes through SharedHumanoidAppearanceSystem.
public abstract partial class SharedVisualBodySystem
{
    [Dependency] private BodySystem _body = default!;
    [Dependency] private INetManager _net = default!;
    [Dependency] private ISerializationManager _serialization = default!;
    [Dependency] private SharedHumanoidAppearanceSystem _humanoid = default!;

    private static readonly ProtoId<OrganCategoryPrototype> TorsoCategory = "Torso";
    private static readonly ProtoId<OrganCategoryPrototype> HeadCategory = "Head";
    private static readonly ProtoId<OrganCategoryPrototype> EyesCategory = "Eyes";

    /// <summary>
    /// The organs of a body that have a component, with their category. Limbs without a category are left out.
    /// </summary>
    public List<(ProtoId<OrganCategoryPrototype> Category, Entity<T> Organ)> GetOrgans<T>(EntityUid body) where T : IComponent
    {
        var found = new List<(ProtoId<OrganCategoryPrototype>, Entity<T>)>();
        foreach (var organ in _body.EnumerateOrgans<T>(body))
        {
            if (organ.Comp1.Category is { } category)
                found.Add((category, (organ, organ.Comp2)));
        }

        return found;
    }

    /// <summary>
    /// Sex and colours of the torso, or of any other limb if there is none. The eyes have their own colour. Null if nothing
    /// of this body can be seen. An organ that was just put in can be left out.
    /// </summary>
    public OrganProfileData? GetMainProfile(EntityUid body, EntityUid? except = null)
    {
        var organs = GetOrgans<VisualOrganComponent>(body);
        organs.RemoveAll(organ => organ.Organ.Owner == except);
        if (organs.Count == 0)
            return null;

        var main = Find(TorsoCategory) ?? Find(HeadCategory) ?? organs[0].Organ.Comp.Profile;
        return main with { EyeColor = (Find(EyesCategory) ?? Find(HeadCategory) ?? main).EyeColor };

        OrganProfileData? Find(ProtoId<OrganCategoryPrototype> category)
        {
            foreach (var (other, organ) in organs)
            {
                if (other == category)
                    return organ.Comp.Profile;
            }

            return null;
        }
    }

    /// <summary>
    /// Gives one organ a sex and colours. Its picture follows. Sends nothing if that changes nothing.
    /// </summary>
    public void SetOrganProfile(Entity<VisualOrganComponent> organ, OrganProfileData profile)
    {
        var color = GetColor(organ, profile);
        var (before, now) = (organ.Comp.Profile, organ.Comp.Data);
        // A new colour alone doesn't change the picture. The client doesn't know the pictures for each sex of copied looks.
        var state = before.Sex == profile.Sex && before != new OrganProfileData() ? now.State : GetState(organ, profile.Sex);
        if (before == profile && now.Color == color && now.State == state)
            return;

        organ.Comp.Profile = profile;
        // A copy, because the last state from the server holds the same object.
        var picture = CopyPicture(now);
        picture.Color = color;
        picture.State = state;
        SetOrganAppearance(organ, picture, organ.Comp.Displacement);
    }

    private Color GetColor(Entity<VisualOrganComponent> organ, OrganProfileData profile)
    {
        if (TryComp(organ, out OwnColorComponent? own))
            return own.Color;

        return organ.Comp.Layer.Equals(HumanoidVisualLayers.Eyes) ? profile.EyeColor : profile.SkinColor.WithAlpha(1f);
    }

    private string? GetState(Entity<VisualOrganComponent> organ, Sex sex)
    {
        if (organ.Comp.SexStateOverrides is not { } states)
            return organ.Comp.Data.State;

        if (states.TryGetValue(sex, out var state))
            return state;

        // Official keeps the picture of the last sex. A sex that isn't named has the usual one.
        return Prototype(organ) is { } prototype && prototype.TryComp<VisualOrganComponent>(out var usual, Factory)
            ? usual.Data.State
            : organ.Comp.Data.State;
    }

    /// <summary>
    /// Limbs and eyes that were just made have no colours yet and take those of the body. What came from somebody else keeps
    /// its own.
    /// </summary>
    private void OnNewOrgan(Entity<VisualBodyComponent> body, ref OrganInsertedIntoEvent args)
    {
        if (_net.IsClient && !IsClientSide(body) || !TryComp(args.Organ, out VisualOrganComponent? organ) || organ.Profile != new OrganProfileData())
            return;

        if (GetMainProfile(body, args.Organ) is not { } profile)
            return;

        // New eyes become those of the species, like new limbs, see SharedBodySystem.OnPartAttachedToBody.
        if (organ.Layer.Equals(HumanoidVisualLayers.Eyes) && !HasComp<OwnColorComponent>(args.Organ)
            && _humanoid.TryGetSpecies(body, out var species))
            AdaptLimb((args.Organ, organ), species);

        SetOrganProfile((args.Organ, organ), profile);
    }

    /// <summary>
    /// The markings on an organ. This is the live list, don't change it.
    /// </summary>
    public IReadOnlyDictionary<HumanoidVisualLayers, List<Marking>> GetOrganMarkings(VisualOrganMarkingsComponent organ)
    {
        return organ.Markings;
    }

    /// <summary>
    /// Whether clothes may hide this layer of a body.
    /// </summary>
    public bool CanClothesHide(EntityUid body, HumanoidVisualLayers layer)
    {
        return GetOrgans<VisualOrganMarkingsComponent>(body).Any(organ => organ.Organ.Comp.HideableLayers.Contains(layer));
    }

    /// <summary>
    /// Gives an organ these markings exactly as they are. Unlike <see cref="ApplyMarkings"/> it replaces all layers, leaves
    /// the order alone and changes no colours, also not of markings that take theirs from the skin.
    /// </summary>
    public void SetFinishedMarkings(Entity<VisualOrganMarkingsComponent?> organ, Dictionary<HumanoidVisualLayers, List<Marking>> markings)
    {
        if (Resolve(organ, ref organ.Comp, false))
            SetOrganMarkings((organ, organ.Comp), CopyMarkings(markings), organ.Comp.MarkingsDisplacement);
    }

    /// <summary>
    /// The lists that are read from an organ are the live ones. Copy them before changing or storing them.
    /// </summary>
    public static Dictionary<HumanoidVisualLayers, List<Marking>> CopyMarkings(Dictionary<HumanoidVisualLayers, List<Marking>> markings)
    {
        return markings.ToDictionary(layer => layer.Key, layer => layer.Value.ToList());
    }

    /// <summary>
    /// Copies the looks of all organs into a record. If the body has several of one kind, the first counts.
    /// </summary>
    public void TakeOrgans(EntityUid body, HumanoidLooks looks)
    {
        foreach (var (category, organ) in GetOrgans<VisualOrganComponent>(body))
        {
            if (!looks.Profiles.TryAdd(category, organ.Comp.Profile))
                continue;

            var picture = looks.Pictures[category] = new OrganPicture
            {
                Data = CopyPicture(organ.Comp.Data),
                SexStates = organ.Comp.SexStateOverrides != null ? new(organ.Comp.SexStateOverrides) : null,
                Displacement = organ.Comp.Displacement,
                OwnColor = CompOrNull<OwnColorComponent>(organ)?.Color,
            };

            if (TryComp(organ, out ExtraVisualLayersComponent? extra))
                picture.ExtraLayers = new(extra.Layers);

            if (!TryComp(organ, out VisualOrganMarkingsComponent? markings))
                continue;

            picture.HideableLayers = new(markings.HideableLayers);
            picture.MarkingsDisplacement = new(markings.MarkingsDisplacement);
            looks.Markings[category] = CopyMarkings(markings.Markings);
        }
    }

    /// <summary>
    /// Gives a body the organ looks of a record. What the other body didn't have, for example a lost arm, gets its main colours
    /// and no markings.
    /// </summary>
    public void LoadOrgans(EntityUid body, HumanoidLooks looks)
    {
        if (looks.Profiles.Count == 0)
            return;

        var organs = GetOrgans<VisualOrganComponent>(body);
        var main = looks.GetMainProfile();
        var hasEyes = organs.Any(organ => organ.Category == EyesCategory);
        foreach (var (category, organ) in organs)
        {
            var profile = looks.Profiles.GetValueOrDefault(category, main);
            if (FindPicture(looks, category) is not { } picture)
            {
                if (category == EyesCategory && !ShowsEyes(looks.Species))
                {
                    organ.Comp.Profile = profile;
                    organ.Comp.SexStateOverrides = null;
                    SetOrganAppearance(organ, new PrototypeLayerData(), null);
                }

                SetOrganProfile(organ, profile);
                if (HasComp<VisualOrganMarkingsComponent>(organ))
                    SetFinishedMarkings(organ.Owner, []);
                continue;
            }

            SetOwnColor(organ, picture.OwnColor);
            SetExtraLayers(organ, FindExtraLayers(looks, category, hasEyes));
            organ.Comp.Profile = profile;
            organ.Comp.SexStateOverrides = picture.SexStates != null ? new(picture.SexStates) : null;
            SetOrganAppearance(organ, CopyPicture(picture.Data), picture.Displacement);

            if (TryComp(organ, out VisualOrganMarkingsComponent? markings))
            {
                SetOrganMarkings((organ, markings),
                    FindMarkings(looks, category, hasEyes),
                    picture.MarkingsDisplacement ?? markings.MarkingsDisplacement,
                    picture.HideableLayers != null ? new(picture.HideableLayers) : markings.HideableLayers);
            }
        }
    }

    // Some species have no eyes to lose, only a picture of eyes on the head. These functions take the eyes from there, or put them
    // there, if one of the two bodies is such a species.

    /// <summary>
    /// Whether a species has eyes at all, real or painted ones. Skeletons have none.
    /// </summary>
    private bool ShowsEyes(ProtoId<SpeciesPrototype> species)
    {
        var organs = _marking.GetOrgans(species);
        return organs.ContainsKey(EyesCategory)
            || !organs.TryGetValue(HeadCategory, out var headId)
            || !ProtoMan.TryIndex(headId, out var head)
            || head.TryComp<ExtraVisualLayersComponent>(out var extra, Factory) && extra.Layers.ContainsKey(HumanoidVisualLayers.Eyes);
    }

    private OrganPicture? FindPicture(HumanoidLooks looks, ProtoId<OrganCategoryPrototype> category)
    {
        if (looks.Pictures.TryGetValue(category, out var picture))
            return picture;

        if (category != EyesCategory
            || !looks.Pictures.TryGetValue(HeadCategory, out var head)
            || head.ExtraLayers?.GetValueOrDefault(HumanoidVisualLayers.Eyes) is not { } eyes)
            return null;

        var data = CopyPicture(eyes.Data);
        data.Color = looks.GetMainProfile().EyeColor;
        return new OrganPicture { Data = data };
    }

    private Dictionary<HumanoidVisualLayers, ExtraLayer>? FindExtraLayers(HumanoidLooks looks, ProtoId<OrganCategoryPrototype> category, bool hasEyes)
    {
        var extra = looks.Pictures.GetValueOrDefault(category)?.ExtraLayers is { } stored ? new Dictionary<HumanoidVisualLayers, ExtraLayer>(stored) : null;
        if (category != HeadCategory)
            return extra;

        if (hasEyes)
        {
            extra?.Remove(HumanoidVisualLayers.Eyes);
        }
        else if (looks.Pictures.TryGetValue(EyesCategory, out var eyes))
        {
            extra ??= new();
            extra[HumanoidVisualLayers.Eyes] = new ExtraLayer { Data = CopyPicture(eyes.Data), UseEyeColor = true };
        }

        return extra;
    }

    private static Dictionary<HumanoidVisualLayers, List<Marking>> FindMarkings(HumanoidLooks looks,
        ProtoId<OrganCategoryPrototype> category,
        bool hasEyes)
    {
        var found = looks.Markings.TryGetValue(category, out var own) ? CopyMarkings(own) : new();
        var other = category == EyesCategory ? HeadCategory : category == HeadCategory && !hasEyes ? EyesCategory : category;
        if (other == category || !looks.Markings.TryGetValue(other, out var there))
            return found;

        foreach (var layer in new[] { HumanoidVisualLayers.Eyes, HumanoidVisualLayers.OverEyes })
        {
            // Real eyes go before what lies on the same layer of the head.
            if ((category == HeadCategory || !found.ContainsKey(layer)) && there.TryGetValue(layer, out var markings))
                found[layer] = markings.ToList();
        }

        return found;
    }

    private void SetOwnColor(EntityUid organ, Color? color)
    {
        if (color is not { } value)
        {
            RemComp<OwnColorComponent>(organ);
            return;
        }

        var own = EnsureComp<OwnColorComponent>(organ);
        own.Color = value;
        Dirty(organ, own);
    }

    private void SetExtraLayers(EntityUid organ, Dictionary<HumanoidVisualLayers, ExtraLayer>? layers)
    {
        if (layers is not { Count: > 0 })
        {
            RemComp<ExtraVisualLayersComponent>(organ);
            return;
        }

        var extra = EnsureComp<ExtraVisualLayersComponent>(organ);
        extra.Layers = layers;
        Dirty(organ, extra);
    }

    private PrototypeLayerData CopyPicture(PrototypeLayerData data)
    {
        return _serialization.CreateCopy(data, notNullableOverride: true);
    }
}
