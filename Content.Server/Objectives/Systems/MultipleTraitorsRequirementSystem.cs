// SPDX-License-Identifier: MIT

using Content.Server.Objectives.Components;
using Content.Shared.Antag;
using Content.Shared.GameTicking.Rules.Components;
using Content.Shared.Objectives.Components;

namespace Content.Server.Objectives.Systems;

// Goobstation - kept: official replaced this with MultipleAntagsRequirement (#46817), which needs
// official's antag-selection rewrite (AntagSpecifierPrototype) that this fork does not use.
public sealed partial class MultipleTraitorsRequirementSystem : EntitySystem
{
    [Dependency] private AntagSelectionSystem _antag = default!;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<MultipleTraitorsRequirementComponent, RequirementCheckEvent>(OnCheck);
    }

    private void OnCheck(EntityUid uid, MultipleTraitorsRequirementComponent comp, ref RequirementCheckEvent args)
    {
        if (args.Cancelled)
            return;

        if (CountOtherTraitorMinds(args.MindId) < comp.Traitors)
            args.Cancelled = true;
    }

    /// <summary>
    /// Counts the minds of every traitor rule other than our own.
    /// Was TraitorRuleSystem.GetOtherTraitorMindsAliveAndConnected, which official removed.
    /// </summary>
    private int CountOtherTraitorMinds(EntityUid ourMind)
    {
        var others = new HashSet<EntityUid>();

        var query = EntityQueryEnumerator<TraitorRuleComponent>();
        while (query.MoveNext(out var rule, out _))
        {
            foreach (var mind in _antag.GetAntagMinds(rule))
            {
                if (mind.Owner != ourMind)
                    others.Add(mind.Owner);
            }
        }

        return others.Count;
    }
}
