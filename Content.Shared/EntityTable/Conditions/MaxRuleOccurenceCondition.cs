using Content.Shared._GraveShift.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.GameTicking;
using Robust.Shared.Prototypes;

namespace Content.Shared.EntityTable.Conditions;

/// <summary>
/// Condition that succeeds only when the specified gamerule has been run under a certain amount of times
/// </summary>
/// <remarks>
/// This is meant to be attached directly to EntSelector. If it is not, then you'll need to specify what rule
/// is being used inside RuleOverride.
/// </remarks>
public sealed partial class MaxRuleOccurenceCondition : EntityTableCondition
{
    /// <summary>
    /// The maximum amount of times this rule can have already be run.
    /// </summary>
    [DataField]
    public int Max = 1;

    /// <summary>
    /// The rule that is being checked for occurrences.
    /// If null, it will use the value on the attached selector.
    /// GraveShift: for a list, the runs of all its entries are added up.
    /// </summary>
    [DataField]
    public EntProtoId? RuleOverride;

    protected override bool EvaluateImplementation(EntityTableSelector root,
        IEntityManager entMan,
        IPrototypeManager proto,
        EntityTableContext ctx)
    {
        var gameTicker = entMan.System<GameTicker>();
        if (RuleOverride is { } ruleOverride)
            return gameTicker.GetOccurrences(ruleOverride) < Max;

        // GraveShift - also works on a list, which counts as one rule: all runs of its entries together.
        var rules = root.GetPossibleSpawns(entMan, proto, ctx);
        if (rules.Count == 0)
            return false;

        var occurrences = 0;
        foreach (var rule in rules)
        {
            occurrences += gameTicker.GetOccurrences(rule);
        }

        return occurrences < Max;
    }
}
