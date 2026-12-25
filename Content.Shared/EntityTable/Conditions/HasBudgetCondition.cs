using Content.Shared._GraveShift.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.GameTicking.Rules.Components;
using Robust.Shared.Prototypes;

namespace Content.Shared.EntityTable.Conditions;

/// <summary>
/// Condition that only succeeds if a table supplies a sufficient "cost" to a given
/// </summary>
public sealed partial class HasBudgetCondition : EntityTableCondition
{
    public static readonly EntityTableContextKey<float> BudgetContextKey = new("Budget");

    /// <summary>
    /// Used for determining the cost for the budget.
    /// If null, attempts to fetch the cost from the attached selector.
    /// GraveShift: for a list that is the cost of its most expensive entry.
    /// </summary>
    [DataField]
    public int? CostOverride;

    protected override bool EvaluateImplementation(EntityTableSelector root,
        IEntityManager entMan,
        IPrototypeManager proto,
        EntityTableContext ctx)
    {
        if (!ctx.TryGetData<float>(BudgetContextKey, out var budget))
            return false;

        int cost;
        if (CostOverride != null)
        {
            cost = CostOverride.Value;
        }
        else
        {
            // GraveShift - also reads the price of a list: that of its most expensive entry, so whatever it picks can be paid.
            var rules = root.GetPossibleSpawns(entMan, proto, ctx);
            if (rules.Count == 0)
                return false;

            cost = int.MinValue;
            foreach (var rule in rules)
            {
                if (!proto.Index(rule).TryComp(out DynamicRuleCostComponent? costComponent, entMan.ComponentFactory))
                {
                    var log = Logger.GetSawmill("HasBudgetCondition");
                    log.Error($"Rule {rule} does not have a DynamicRuleCostComponent.");
                    return false;
                }

                cost = Math.Max(cost, costComponent.Cost);
            }
        }

        return budget >= cost;
    }
}
