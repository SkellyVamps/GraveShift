// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Server.Cargo.Systems;
using Content.Shared.Atmos.Piping.Unary.Components;
using Content.Shared.Stacks;
using Content.Shared.Whitelist;

namespace Content.Goobstation.Server._GraveShift.StationGoals.Conditions;

/// <summary>
/// Handles <see cref="StationGoalItemsSoldConditionComponent"/> and
/// <see cref="StationGoalGasSoldConditionComponent"/>: counts goods the goal's station sells through cargo.
/// Only reads the sold entities; the sale itself is not changed.
/// </summary>
public sealed partial class StationGoalSalesConditionSystem : EntitySystem
{
    [Dependency] private StationGoalSystem _goals = default!;
    [Dependency] private EntityWhitelistSystem _whitelist = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<EntitySoldEvent>(OnSold);

        SubscribeLocalEvent<StationGoalItemsSoldConditionComponent, StationGoalAssignedEvent>(OnItemsAssigned);
        SubscribeLocalEvent<StationGoalItemsSoldConditionComponent, StationGoalGetProgressEvent>(OnItemsGetProgress);

        SubscribeLocalEvent<StationGoalGasSoldConditionComponent, StationGoalAssignedEvent>(OnGasAssigned);
        SubscribeLocalEvent<StationGoalGasSoldConditionComponent, StationGoalGetProgressEvent>(OnGasGetProgress);
    }

    private void OnSold(ref EntitySoldEvent args)
    {
        var itemGoals = new List<StationGoalItemsSoldConditionComponent>();
        var itemQuery = EntityQueryEnumerator<StationGoalItemsSoldConditionComponent, StationGoalComponent>();
        while (itemQuery.MoveNext(out _, out var items, out var goal))
        {
            if (goal.Station == args.Station && !goal.Completed)
                itemGoals.Add(items);
        }

        var gasGoals = new List<StationGoalGasSoldConditionComponent>();
        var gasQuery = EntityQueryEnumerator<StationGoalGasSoldConditionComponent, StationGoalComponent>();
        while (gasQuery.MoveNext(out _, out var gas, out var goal))
        {
            if (goal.Station == args.Station && !goal.Completed)
                gasGoals.Add(gas);
        }

        if (itemGoals.Count == 0 && gasGoals.Count == 0)
            return;

        // Sold only holds the top-level entities found on the pallets;
        // goods inside a crate are reached through the transform children.
        var pending = new Stack<EntityUid>(args.Sold);
        var visited = new HashSet<EntityUid>();
        while (pending.TryPop(out var uid))
        {
            if (!visited.Add(uid) || !TryComp(uid, out TransformComponent? xform))
                continue;

            foreach (var items in itemGoals)
            {
                items.Sold += CountItem(uid, items);
            }

            foreach (var gas in gasGoals)
            {
                gas.Sold += CountGas(uid, gas);
            }

            var children = xform.ChildEnumerator;
            while (children.MoveNext(out var child))
            {
                pending.Push(child);
            }
        }
    }

    /// <summary>
    /// How much a sold entity adds to an items condition: a matching stack counts as its amount,
    /// any other matching entity as one.
    /// </summary>
    private int CountItem(EntityUid uid, StationGoalItemsSoldConditionComponent condition)
    {
        if (condition.Excluded.Count > 0
            && MetaData(uid).EntityPrototype is { } proto
            && condition.Excluded.Contains(proto.ID))
        {
            return 0;
        }

        TryComp<StackComponent>(uid, out var stack);

        if (condition.StackTypes.Count > 0)
        {
            if (stack == null || !condition.StackTypes.Contains(stack.StackTypeId))
                return 0;

            return Math.Max(stack.Count, 0);
        }

        // An empty filter would count everything that is sold.
        if (condition.Whitelist == null)
            return 0;

        if (!_whitelist.CheckBoth(uid, condition.Blacklist, condition.Whitelist))
            return 0;

        return stack != null ? Math.Max(stack.Count, 0) : 1;
    }

    /// <summary>
    /// Moles of the condition's gases held by a sold gas canister.
    /// </summary>
    private double CountGas(EntityUid uid, StationGoalGasSoldConditionComponent condition)
    {
        if (!TryComp<GasCanisterComponent>(uid, out var canister))
            return 0;

        var moles = 0d;
        foreach (var gas in condition.Gases)
        {
            moles += canister.Air.GetMoles(gas);
        }

        return Math.Max(moles, 0);
    }

    private void OnItemsAssigned(Entity<StationGoalItemsSoldConditionComponent> ent, ref StationGoalAssignedEvent args)
    {
        ent.Comp.Required = _goals.ResolveTarget(ent.Comp.Target, args.Crew.Players);
        ent.Comp.Sold = 0;
    }

    private void OnItemsGetProgress(Entity<StationGoalItemsSoldConditionComponent> ent, ref StationGoalGetProgressEvent args)
    {
        var required = (int) Math.Round(ent.Comp.Required, MidpointRounding.AwayFromZero);
        args.Entries.Add(new StationGoalProgressEntry(
            Loc.GetString(ent.Comp.Task, ("required", required)),
            Loc.GetString(ent.Comp.Status, ("current", ent.Comp.Sold), ("required", required)),
            Fraction(ent.Comp.Sold, ent.Comp.Required)));
    }

    private void OnGasAssigned(Entity<StationGoalGasSoldConditionComponent> ent, ref StationGoalAssignedEvent args)
    {
        ent.Comp.Required = _goals.ResolveTarget(ent.Comp.Target, args.Crew.Players);
        ent.Comp.Sold = 0;
    }

    private void OnGasGetProgress(Entity<StationGoalGasSoldConditionComponent> ent, ref StationGoalGetProgressEvent args)
    {
        var required = (int) Math.Round(ent.Comp.Required, MidpointRounding.AwayFromZero);
        args.Entries.Add(new StationGoalProgressEntry(
            Loc.GetString(ent.Comp.Task, ("required", required)),
            Loc.GetString(ent.Comp.Status, ("current", (int) Math.Floor(ent.Comp.Sold)), ("required", required)),
            Fraction(ent.Comp.Sold, ent.Comp.Required)));
    }

    private static float Fraction(double current, double required)
    {
        if (required <= 0)
            return 1f;

        return (float) Math.Clamp(current / required, 0d, 1d);
    }
}
