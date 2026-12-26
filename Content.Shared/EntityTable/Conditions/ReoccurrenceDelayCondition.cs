using System.ComponentModel.DataAnnotations;
using System.Linq;
using Content.Shared._GraveShift.EntityTable;
using Content.Shared.EntityTable.EntitySelectors;
using Content.Shared.GameTicking;
using Robust.Shared.Prototypes;

namespace Content.Shared.EntityTable.Conditions;

public sealed partial class ReoccurrenceDelayCondition : EntityTableCondition
{
    /// <summary>
    /// The maximum amount of times this rule can have already be run.
    /// </summary>
    [DataField]
    public TimeSpan Delay = TimeSpan.Zero;

    /// <summary>
    /// The rule that is being checked for occurrences.
    /// If null, it will use the value on the attached selector.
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
            return gameTicker.GetLastRuleTime(ruleOverride) + Delay <= gameTicker.RoundDuration();

        // GraveShift - also works on a list, which counts as one rule: the delay runs from the latest of its entries.
        var rules = root.GetPossibleSpawns(entMan, proto, ctx);
        return rules.Count > 0
            && rules.All(rule => gameTicker.GetLastRuleTime(rule) + Delay <= gameTicker.RoundDuration());
    }
}
