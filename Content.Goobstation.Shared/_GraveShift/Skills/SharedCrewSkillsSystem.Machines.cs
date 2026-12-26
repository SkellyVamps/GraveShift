// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Goobstation.Common._GraveShift.Skills;
using Content.Shared.Chemistry.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Random.Helpers;
using Robust.Shared.Prototypes;
using Robust.Shared.Timing;

namespace Content.Goobstation.Shared._GraveShift.Skills;

// Work without a timed action: machines that run by themselves once started, harvests, and the points of artifacts.
// What a machine does counts for whoever pressed its button. A machine that starts by itself plays as the normal game.
public abstract partial class SharedCrewSkillsSystem
{
    [Dependency] private IGameTiming _timing = default!;

    private static readonly ProtoId<CrewSkillPrototype> CompoundingSkill = "Compounding";
    private static readonly ProtoId<CrewSkillEffectPrototype> PillWaste = "PillWaste";
    private static readonly ProtoId<CrewSkillEffectPrototype> GrinderTime = "GrinderTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> HarvestExtra = "HarvestExtra";
    private static readonly ProtoId<CrewSkillEffectPrototype> ArtifactPoints = "ArtifactPoints";

    private void InitializeMachines()
    {
        SubscribeLocalEvent<CrewSkillsComponent, GetMachineTimeEvent>(OnGetMachineTime);
        SubscribeLocalEvent<CrewSkillsComponent, GetHarvestAmountEvent>(OnGetHarvestAmount);
    }

    private void OnGetMachineTime(Entity<CrewSkillsComponent> ent, ref GetMachineTimeEvent args)
    {
        args.Multiplier *= args.Work switch
        {
            CrewMachineWork.Cooking => GetFactor(ent, KitchenTime),
            CrewMachineWork.Grinding => GetFactor(ent, GrinderTime),
            _ => 1f,
        };
    }

    private void OnGetHarvestAmount(Entity<CrewSkillsComponent> ent, ref GetHarvestAmountEvent args)
    {
        // A harvest that gives nothing stays empty.
        if (args.Amount <= 0)
            return;

        // The user is part of the seed, which keeps this apart from the roll that picks the produce.
        var chance = GetFactor(ent, HarvestExtra);
        if (chance > 0f && SharedRandomExtensions.PredictedProb(_timing, chance, GetNetEntity(args.Plant), GetNetEntity(ent)))
            args.Amount++;
    }

    /// <summary>
    /// Destroys what someone wastes when they make pills or fill a bottle. Call it once the right amount was taken out
    /// of the source: it takes the waste from what is left there, or all of that if it is less.
    /// </summary>
    /// <param name="user">Who works the machine.</param>
    /// <param name="source">What the chemicals were taken from. The caller tells the game that it changed.</param>
    /// <param name="used">How much went into the pills or the bottle.</param>
    /// <returns>How much was wasted.</returns>
    public FixedPoint2 WasteChemicals(EntityUid? user, Solution source, FixedPoint2 used)
    {
        if (user is not { } worker)
            return FixedPoint2.Zero;

        var waste = FixedPoint2.Min(used * GetFactor(worker, PillWaste), source.Volume);
        if (waste <= FixedPoint2.Zero)
            return FixedPoint2.Zero;

        source.SplitSolution(waste);
        OnPenaltyFelt(worker, CompoundingSkill);
        return waste;
    }

    /// <summary>
    /// The research points that are credited when someone extracts an artifact worth this much. The artifact itself only
    /// loses what it is worth.
    /// </summary>
    public int GetArtifactPoints(EntityUid? user, int worth)
    {
        return worth > 0 ? (int) MathF.Round(worth * GetFactor(user, ArtifactPoints)) : worth;
    }
}
