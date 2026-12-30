// SPDX-License-Identifier: AGPL-3.0-or-later
#nullable enable
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using Content.Server.Atmos.EntitySystems;
using Content.Server.Body.Components;
using Content.Shared._Afterlight.Silicons.Synths.Body;
using Content.Shared._GraveShift.Body.Components;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Atmos;
using Content.Shared.Body.Components;
using Content.Shared.Body.Organ;
using Content.Shared.Body.Systems;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Chemistry.Reagent;
using Content.Shared.Damage;
using Content.Shared.Damage.Components;
using Content.Shared.Damage.Systems;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Components;
using Content.Shared.Movement.Components;
using Content.Shared.Nutrition.Components;
using Content.Shared.Nutrition.EntitySystems;
using Content.Shared.StatusEffectNew;
using Content.Shared.Temperature.Components;
using Robust.Shared.GameObjects;
using Robust.Shared.Map;
using Robust.Shared.Map.Components;
using Robust.Shared.Prototypes;

namespace Content.IntegrationTests.Tests._GraveShift.Body;

/// <summary>
/// Bodies on a map of their own with good air, and all that a player could notice about them as numbers.
/// Together with <see cref="MetabolizerReader"/> this is the only place where the medicine tests touch organs.
/// </summary>
public sealed class MedicinePatients(IEntityManager entMan, EntityUid map)
{
    /// <summary>
    /// So far that nobody reaches another one with an explosion, gas or puddle.
    /// </summary>
    private const float Distance = 60f;
    private const int Row = 40;
    private const float Appetite = 100f;

    private readonly SharedBodySystem _body = entMan.System<SharedBodySystem>();
    private readonly BloodstreamSystem _bloodstream = entMan.System<BloodstreamSystem>();
    private readonly DamageableSystem _damageable = entMan.System<DamageableSystem>();
    private readonly SatiationSystem _satiation = entMan.System<SatiationSystem>();
    private readonly SharedSolutionContainerSystem _solutions = entMan.System<SharedSolutionContainerSystem>();
    private readonly SharedStaminaSystem _stamina = entMan.System<SharedStaminaSystem>();
    private readonly StomachSystem _stomach = entMan.System<StomachSystem>();
    private readonly StatusEffectsSystem _status = entMan.System<StatusEffectsSystem>();

    private readonly List<EntityUid> _spawned = [];

    public static MedicinePatients CreateMap(IEntityManager entMan)
    {
        var map = entMan.System<SharedMapSystem>().CreateMap();
        var air = new GasMixture(Atmospherics.CellVolume) { Temperature = Atmospherics.T20C };
        air.AdjustMoles(Gas.Oxygen, Atmospherics.OxygenMolesStandard);
        air.AdjustMoles(Gas.Nitrogen, Atmospherics.NitrogenMolesStandard);
        entMan.System<AtmosphereSystem>().SetMapAtmosphere(map, false, air);
        return new MedicinePatients(entMan, map);
    }

    /// <summary>
    /// A new body, hurt on all of its parts by the same amount of every type of damage it can take.
    /// </summary>
    public EntityUid Spawn(EntProtoId prototype, float damage)
    {
        var uid = entMan.SpawnAtPosition(prototype, new EntityCoordinates(map, _spawned.Count % Row * Distance, _spawned.Count / Row * Distance));
        _spawned.Add(uid);
        // Its own healing would hide a part of what is measured.
        entMan.RemoveComponent<PassiveDamageComponent>(uid);
        entMan.RemoveComponent<SynthBloodstreamComponent>(uid);
        // Everybody starts with another appetite.
        if (entMan.TryGetComponent(uid, out SatiationComponent? satiation))
        {
            _satiation.SetValue((uid, satiation), SatiationSystem.Hunger, Appetite);
            _satiation.SetValue((uid, satiation), SatiationSystem.Thirst, Appetite);
        }

        if (damage <= 0f)
            return uid;

        var hurt = new DamageSpecifier();
        foreach (var type in entMan.GetComponent<DamageableComponent>(uid).Damage.DamageDict.Keys)
        {
            hurt.DamageDict[type] = damage;
        }

        _damageable.TryChangeDamage(uid, hurt, true, targetPart: TargetBodyPart.All, canMiss: false);
        return uid;
    }

    /// <summary>
    /// Removes everybody.
    /// </summary>
    public void Clear()
    {
        // Without this, a body that only its missing pain kept awake falls into a coma while it is deleted, which logs errors.
        foreach (var uid in _spawned.Where(entMan.EntityExists))
        {
            foreach (var effect in _status.EnumerateStatusEffects(uid).ToList())
            {
                entMan.DeleteEntity(effect);
            }
        }

        entMan.DeleteEntity(map);
    }

    private static bool TryGetBlood(IEntityManager entMan, EntityUid uid, out Entity<SolutionComponent> solution)
    {
        solution = default;
        if (!entMan.TryGetComponent(uid, out BloodstreamComponent? blood)
            || !entMan.System<SharedSolutionContainerSystem>().TryGetSolution(uid, blood.BloodSolutionName, out var found))
            return false;

        solution = found.Value;
        return true;
    }

    /// <summary>
    /// How much of a reagent is in the blood of any body.
    /// </summary>
    public static float GetInBlood(IEntityManager entMan, EntityUid uid, ProtoId<ReagentPrototype> reagent)
    {
        return TryGetBlood(entMan, uid, out var blood) ? blood.Comp.Solution.GetTotalPrototypeQuantity(reagent).Float() : 0f;
    }

    private bool TryGetLungs(EntityUid uid, out Entity<SolutionComponent> solution)
    {
        solution = default;
        foreach (var lung in _body.GetBodyOrganEntityComps<LungComponent>(uid))
        {
            if (!_solutions.TryGetSolution(lung.Owner, lung.Comp1.SolutionName, out var found))
                continue;

            solution = found.Value;
            return true;
        }

        return false;
    }

    public bool AddToBlood(EntityUid uid, ProtoId<ReagentPrototype> reagent, float amount)
    {
        return _bloodstream.TryAddToBloodstream(uid, new Solution(reagent, FixedPoint2.New(amount)));
    }

    public bool AddToLungs(EntityUid uid, ProtoId<ReagentPrototype> reagent, float amount)
    {
        return TryGetLungs(uid, out var lungs) && _solutions.TryAddReagent(lungs, reagent, FixedPoint2.New(amount));
    }

    /// <summary>
    /// Puts a reagent into every stomach, as eating does. Returns how much was swallowed.
    /// </summary>
    public float Swallow(EntityUid uid, ProtoId<ReagentPrototype> reagent, float amount)
    {
        return amount * _body.GetBodyOrganEntityComps<StomachComponent>(uid)
            .Count(stomach => _stomach.TryTransferSolution((stomach.Owner, stomach.Comp1), new Solution(reagent, FixedPoint2.New(amount))));
    }

    /// <summary>
    /// Everything that a player could notice, and what is left of all the reagents it got together.
    /// </summary>
    public Dictionary<string, double> Look(EntityUid uid, ProtoId<ReagentPrototype>[] reagents, bool lungs)
    {
        var look = new Dictionary<string, double>();
        if (!entMan.EntityExists(uid) || entMan.GetComponent<TransformComponent>(uid).MapUid != map)
        {
            // Polymorphed or in pieces.
            look["Gone"] = 1;
            return look;
        }

        if (reagents.Length > 0 && (lungs ? TryGetLungs(uid, out var solution) : TryGetBlood(entMan, uid, out solution)))
            look["Left"] = reagents.Sum(reagent => solution.Comp.Solution.GetTotalPrototypeQuantity(reagent).Double());

        foreach (var (type, value) in _damageable.GetDamage((uid, entMan.GetComponent<DamageableComponent>(uid))).DamageDict)
        {
            look[type] = value.Double();
        }

        if (entMan.TryGetComponent(uid, out BloodstreamComponent? blood))
        {
            look["BloodPercent"] = _bloodstream.GetBloodLevel(uid) * 100;
            look["Bleeding"] = blood.BleedAmount;
        }

        if (entMan.TryGetComponent(uid, out SatiationComponent? satiation))
        {
            // Some species never get thirsty.
            if (_satiation.GetValueOrNull((uid, satiation), SatiationSystem.Hunger) is { } hunger)
                look["Hunger"] = hunger;
            if (_satiation.GetValueOrNull((uid, satiation), SatiationSystem.Thirst) is { } thirst)
                look["Thirst"] = thirst;
        }

        if (entMan.TryGetComponent(uid, out TemperatureComponent? temperature))
            look["Degrees"] = temperature.Temperature;

        if (entMan.TryGetComponent(uid, out MovementSpeedModifierComponent? speed))
            look["Speed"] = speed.CurrentSprintSpeed;

        if (entMan.TryGetComponent(uid, out StaminaComponent? stamina))
            look["TiredBy"] = _stamina.GetStaminaDamage(uid, stamina);

        look["State"] = (int) entMan.GetComponent<MobStateComponent>(uid).CurrentState;
        look["Parts"] = _body.GetBodyChildren(uid).Count();
        // The record is from before ears and appendix, which do nothing. InertOrganTest looks after those.
        look["Organs"] = _body.GetBodyOrgans(uid).Count(organ => !entMan.HasComponent<InertOrganComponent>(organ.Id));
        foreach (var effect in _status.EnumerateStatusEffects(uid))
        {
            look[$"Effect:{entMan.GetComponent<MetaDataComponent>(effect).EntityPrototype?.ID}"] = 1;
        }

        return look;
    }
}

/// <summary>
/// What the organs of a body can process.
/// </summary>
public sealed class MetabolizerReader(IEntityManager entMan, IPrototypeManager prototypes)
{
    private static string Describe(MetabolizerComponent metabolizer)
    {
        var text = new StringBuilder();
        text.Append(CultureInfo.InvariantCulture, $"as {string.Join('+', (metabolizer.MetabolizerTypes ?? []).Select(type => type.Id).Order(StringComparer.Ordinal))}");
        text.Append(CultureInfo.InvariantCulture, $" every {metabolizer.UpdateInterval.TotalSeconds}s, {metabolizer.MaxReagentsProcessable} at once");
        text.Append(metabolizer.SolutionOnBody ? ", from the blood:" : $", from its own {metabolizer.SolutionName}:");
        foreach (var group in (metabolizer.MetabolismGroups ?? []).OrderBy(group => group.Id.Id, StringComparer.Ordinal))
        {
            text.Append(CultureInfo.InvariantCulture, $" {group.Id}x{group.MetabolismRateModifier}");
        }

        return text.ToString();
    }

    private IEnumerable<(string Name, MetabolizerComponent Metabolizer)> GetMetabolizers(EntityUid body)
    {
        // Creatures without organs process what is in them themselves.
        if (entMan.TryGetComponent(body, out MetabolizerComponent? own))
            yield return ("the body itself", own);

        foreach (var organ in entMan.System<SharedBodySystem>().GetBodyOrganEntityComps<MetabolizerComponent>(body))
        {
            yield return (entMan.GetComponent<MetaDataComponent>(organ).EntityPrototype!.ID, organ.Comp1);
        }
    }

    /// <summary>
    /// One line for each organ of a body that processes something.
    /// </summary>
    public IEnumerable<string> DescribeBody(EntityUid body)
    {
        return GetMetabolizers(body).Select(entry => $"{entry.Name} {Describe(entry.Metabolizer)}").Order(StringComparer.Ordinal);
    }

    public HashSet<string> GetGroups(EntityUid body)
    {
        return GetMetabolizers(body).SelectMany(entry => entry.Metabolizer.MetabolismGroups ?? []).Select(group => group.Id.Id).ToHashSet();
    }

    /// <summary>
    /// One line for each loose organ of the game that processes something.
    /// </summary>
    public IEnumerable<string> DescribeOrgans()
    {
        foreach (var prototype in prototypes.EnumeratePrototypes<EntityPrototype>().OrderBy(prototype => prototype.ID, StringComparer.Ordinal))
        {
            if (!prototype.Abstract
                && prototype.HasComp<SurgicalOrganComponent>(entMan.ComponentFactory)
                && prototype.TryComp<MetabolizerComponent>(out var metabolizer, entMan.ComponentFactory))
                yield return $"{prototype.ID} {Describe(metabolizer)}";
        }
    }
}
