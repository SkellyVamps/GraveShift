// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common._GraveShift.Skills;
using Content.Shared._ES.Construction.Components;
using Content.Shared._Shitmed.DoAfter;
using Content.Shared._Shitmed.Medical.Surgery;
using Content.Shared._Shitmed.Tourniquet;
using Content.Shared.Anomaly;
using Content.Shared.Atmos.Components;
using Content.Shared.Atmos.Piping.Unary;
using Content.Shared.Bed.Components;
using Content.Shared.Botany;
using Content.Shared.Buckle.Components;
using Content.Shared.Chemistry.Events;
using Content.Shared.Chemistry.Reaction;
using Content.Shared.Construction;
using Content.Shared.Construction.EntitySystems;
using Content.Shared.DoAfter;
using Content.Shared.Kitchen;
using Content.Shared.Kitchen.EntitySystems;
using Content.Shared.Medical;
using Content.Shared.MedicalScanner;
using Content.Shared.Mobs.Components;
using Content.Shared.Mobs.Systems;
using Content.Shared.Nutrition.Components;
using Content.Shared.Repairable;
using Content.Shared.Standing;
using Content.Shared.Swab;
using Content.Shared.Tools.Systems;
using Content.Shared.Wires;
using Content.Shared.Xenoarchaeology.Artifact.XAT.Components;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Shared._GraveShift.Skills;

// How long timed work takes. The list below is the whole of it: an action that is not on it is never touched.
public abstract partial class SharedCrewSkillsSystem
{
    [Dependency] private MobStateSystem _mobState = default!;
    [Dependency] private StandingStateSystem _standing = default!;

    private static readonly ProtoId<CrewSkillEffectPrototype> BuildTime = "BuildTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> SystemsTime = "SystemsTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> PanelTime = "PanelTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> CareTime = "CareTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> HandMixTime = "HandMixTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> LabTime = "LabTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> KitchenTime = "KitchenTime";
    private static readonly ProtoId<CrewSkillEffectPrototype> PlantTime = "PlantTime";

    /// <summary>
    /// Ways of mixing that are chemistry. Blessing with a bible is not.
    /// </summary>
    private static readonly HashSet<ProtoId<MixingCategoryPrototype>> HandMixing = ["Stir", "Shake", "Centrifuge"];

    /// <summary>
    /// The effect that changes the length of an action, by the type of its event.
    /// </summary>
    private readonly Dictionary<Type, TimedWork> _timedWork = new();

    /// <param name="Effect">The effect with the number.</param>
    /// <param name="Condition">What must be true of the action. Null when nothing must.</param>
    /// <param name="Machines">On an engine or atmospherics machine this is Station Systems work instead. There
    /// an action that misses the condition gets no bonus, but still the penalty.</param>
    private sealed record TimedWork(
        ProtoId<CrewSkillEffectPrototype> Effect,
        Func<DoAfterArgs, DoAfterEvent, bool>? Condition = null,
        bool Machines = false);

    public override void Initialize()
    {
        base.Initialize();

        // Workmanship, or Station Systems on a marked machine. Taking apart and unanchoring never get a bonus.
        Add<ConstructionInteractDoAfterEvent>(new(BuildTime, (_, ev) => ev is ConstructionInteractDoAfterEvent { Constructive: true }, true));
        Add<RepairDoAfterEvent>(new(BuildTime, Machines: true));
        Add<AnchorableSystem.TryAnchorCompletedEvent>(new(BuildTime, Machines: true));
        Add<AnchorableSystem.TryUnanchorCompletedEvent>(new(BuildTime, (_, _) => false, true));
        Add<ESToggleAnchorDoAfterEvent>(new(BuildTime, (args, _) => args.Target is { } target && !Transform(target).Anchored, true));

        // Station Systems
        Add<TrySetNextPipeLayerCompletedEvent>(new(SystemsTime));
        Add<TrySettingPipeLayerCompletedEvent>(new(SystemsTime));
        Add<VentScrewedDoAfterEvent>(new(SystemsTime));

        // Wirecraft
        Add<WirePanelDoAfterEvent>(new(PanelTime));

        // Patient Care
        Add<HealingDoAfterEvent>(new(CareTime, (args, _) => IsSomeoneElse(args)));
        Add<TourniquetDoAfterEvent>(new(CareTime, (args, _) => IsSomeoneElse(args)));
        Add<RemoveTourniquetDoAfterEvent>(new(CareTime, (args, _) => IsSomeoneElse(args)));
        Add<HealthAnalyzerDoAfterEvent>(new(CareTime, (args, _) => IsSomeoneElse(args)));
        Add<InjectorDoAfterEvent>(new(CareTime, (args, _) => IsSomeoneElse(args) && IsPatient(args.Target!.Value)));

        // Compounding
        Add<ReactionMixDoAfterEvent>(new(HandMixTime,
            (args, _) => TryComp<ReactionMixerComponent>(args.Used, out var mixer) && mixer.ReactionTypes.Any(HandMixing.Contains)));
        Add<HandheldGrinderDoAfterEvent>(new(HandMixTime));

        // Lab Work
        Add<ScannerDoAfterEvent>(new(LabTime));
        Add<XATInteractWithDoAfterEvent>(new(LabTime));
        Add<XATToolUseDoAfterEvent>(new(LabTime));

        // Galley Craft
        Add<SpikeButcherDoAfterEvent>(new(KitchenTime, (args, _) => args.Target is { } victim && _mobState.IsDead(victim)));
        Add<ToolRefineDoAfterEvent>(new(KitchenTime, (args, _) => HasComp<EdibleComponent>(args.Target)));

        // Green Thumb
        Add<BotanySwabDoAfterEvent>(new(PlantTime));
        Add<PlantAnalyzerDoAfterEvent>(new(PlantTime));

        SubscribeLocalEvent<CrewSkillsComponent, GetDoAfterDelayMultiplierEvent>(OnGetDelayMultiplier);
        SubscribeLocalEvent<CrewSkillsComponent, GetSurgeryUserSpeedEvent>(OnGetSurgerySpeed);
        InitializeGuns();
        InitializeHelm();
        InitializeEngines();
        InitializeMachines();
    }

    private void Add<T>(TimedWork work) where T : DoAfterEvent
    {
        _timedWork.Add(typeof(T), work);
    }

    private void OnGetDelayMultiplier(Entity<CrewSkillsComponent> ent, ref GetDoAfterDelayMultiplierEvent args)
    {
        if (args.DoAfter is not { } doAfter)
            return;

        // Every use of a tool is wrapped in the same event.
        var ev = doAfter.Event is SharedToolSystem.ToolDoAfterEvent tool ? tool.WrappedEvent : doAfter.Event;
        if (!_timedWork.TryGetValue(ev.GetType(), out var work))
            return;

        var effect = work.Effect;
        var bonus = work.Condition?.Invoke(doAfter, ev) ?? true;

        if (work.Machines && HasComp<StationSystemsMachineComponent>(doAfter.Target))
            effect = SystemsTime;
        else if (!bonus)
            return;

        var factor = GetFactor(ent, effect);
        if (!bonus)
            factor = Math.Max(factor, 1f);

        // An action without any length would happen at once.
        args.Multiplier *= Math.Max(factor, CrewSkillMath.MinTime);

        if (factor > 1f && ProtoMan.TryIndex(effect, out var proto))
            OnPenaltyFelt(ent, proto.Skill);
    }

    /// <summary>
    /// A penalty just made something take longer. The server tells the player.
    /// </summary>
    protected virtual void OnPenaltyFelt(EntityUid user, ProtoId<CrewSkillPrototype> skill)
    {
    }

    private bool IsSomeoneElse(DoAfterArgs args)
    {
        return args.Target is { } target && target != args.User && HasComp<MobStateComponent>(target);
    }

    /// <summary>
    /// Whether someone is in a state to be treated: down, critical, or buckled to a bed meant for patients. Nobody
    /// is ever injected faster while they stand.
    /// </summary>
    private bool IsPatient(EntityUid target)
    {
        return _standing.IsDown(target)
               || _mobState.IsIncapacitated(target)
               || TryComp<BuckleComponent>(target, out var buckle)
               && buckle.BuckledTo is { } bed
               && (HasComp<CrewSkillMedicalBedComponent>(bed)
                   || HasComp<StasisBedComponent>(bed)
                   || HasComp<OperatingTableComponent>(bed));
    }
}
