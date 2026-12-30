using Content.Shared.Body; // GraveShift
using Content.Shared.Body.Components;
using Content.Shared.Body.Part;
using Content.Shared.Body.Systems;
using Content.Shared.Whitelist;

namespace Content.Shared.EntityEffects.Effects.Body;

/// <summary>
/// Drops or deletes organs (or body parts) matching the category and entity filters.
/// </summary>
/// <remarks>
/// Goobstation: official's version enumerates Nubody organs by OrganCategoryPrototype, which this fork does not have.
/// This is the same effect on top of the Shitmed body system: organ "categories" are organ slot ids
/// (heart, lungs, stomach, ...) and limbs are selected with <see cref="RemoveOrgans.PartTypes"/>.
/// </remarks>
/// <inheritdoc cref="EntityEffectSystem{T, TEffect}"/>
public sealed partial class RemoveOrgansEntityEffectSystem : EntityEffectSystem<BodyComponent, RemoveOrgans>
{
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedTransformSystem _transform = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    protected override void Effect(Entity<BodyComponent> entity, ref EntityEffectEvent<RemoveOrgans> args)
    {
        var categories = args.Effect.Categories;
        var excludedCategories = args.Effect.ExcludedCategories;
        var partTypes = args.Effect.PartTypes;
        var maxCount = args.Effect.MaxCount;
        var delete = args.Effect.Delete;

        if (maxCount is <= 0)
            return;

        var selected = new List<EntityUid>();

        if (partTypes != null)
        {
            // Shitmed: hands, arms, legs etc. are body parts, not organs.
            foreach (var (partId, part) in _body.GetBodyChildren(entity.Owner, entity.Comp))
            {
                if (!partTypes.Contains(part.PartType))
                    continue;

                if (!_whitelist.CheckBoth(partId, args.Effect.Blacklist, args.Effect.Whitelist))
                    continue;

                selected.Add(partId);
                if (selected.Count == maxCount)
                    break;
            }
        }
        else
        {
            foreach (var (organId, organ) in _body.GetBodyOrgans(entity.Owner, entity.Comp))
            {
                if (!_whitelist.CheckBoth(organId, args.Effect.Blacklist, args.Effect.Whitelist))
                    continue;

                var category = organ.SlotId;
                if (categories != null && !ContainsCategory(categories, category))
                    continue;

                if (ContainsCategory(excludedCategories, category))
                    continue;

                selected.Add(organId);
                if (selected.Count == maxCount)
                    break;
            }
        }

        foreach (var organ in selected)
        {
            if (delete)
                QueueDel(organ);
            else
                _transform.AttachToGridOrMap(organ);
        }
    }

    private static bool ContainsCategory(HashSet<string> categories, string category)
    {
        foreach (var entry in categories)
        {
            if (string.Equals(entry, category, StringComparison.OrdinalIgnoreCase))
                return true;
        }

        return false;
    }
}

/// <inheritdoc cref="EntityEffect"/>
public sealed partial class RemoveOrgans : EntityEffectBase<RemoveOrgans>
{
    /// <summary>
    /// Organ slot ids to remove (case-insensitive). Null allows any organ.
    /// </summary>
    [DataField]
    public HashSet<string>? Categories;

    /// <summary>
    /// Organ slot ids to keep, even if included in Categories.
    /// </summary>
    [DataField]
    public HashSet<string> ExcludedCategories = [];

    /// <summary>
    /// Goobstation (Shitmed): when set, body parts of these types are removed instead of organs.
    /// </summary>
    [DataField]
    public HashSet<BodyPartType>? PartTypes;

    /// <summary>
    /// Additional filter for the organs, not the body.
    /// </summary>
    [DataField]
    public EntityWhitelist? Whitelist;

    /// <summary>
    /// Organs to keep regardless of the other filters.
    /// </summary>
    [DataField]
    public EntityWhitelist? Blacklist;

    /// <summary>
    /// Delete selected organs instead of dropping them.
    /// </summary>
    [DataField]
    public bool Delete;

    /// <summary>
    /// Maximum number to remove in body enumeration order. Null removes all matches; zero or less removes none.
    /// </summary>
    [DataField]
    public int? MaxCount;
}
