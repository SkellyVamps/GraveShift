using Content.Shared.Body; // GraveShift
using Content.Shared.Medical.HealthAnalyzer;
using Content.Shared.MedicalScanner;
using Content.Shared.Temperature.Components;

// Shitmed Change
using System.Linq;
using Content.Server.Chat.Systems;
using Content.Shared._Shitmed.Medical.HealthAnalyzer;
using Content.Shared._Shitmed.Medical.Surgery.Pain.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Components;
using Content.Shared._Shitmed.Medical.Surgery.Traumas.Systems;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Components;
using Content.Shared._Shitmed.Medical.Surgery.Wounds.Systems;
using Content.Shared._Shitmed.Targeting;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Chat;
using Content.Shared.Chemistry.Components;
using Content.Shared.Chemistry.Components.SolutionManager;
using Content.Shared.Chemistry.EntitySystems;
using Content.Shared.Damage.Components;
using Content.Shared.FixedPoint;
using Content.Shared.Mobs.Systems;
using Content.Shared.Traits.Assorted;
using Robust.Shared.Timing;

namespace Content.Server.Medical.HealthAnalyzer;

/// <inheritdoc/>
/// <remarks>
/// Shitmed / Goobstation: official's predicted analyzer (#42773) owns scanning, do-afters and the component, while this
/// server system keeps feeding Goob's Shitmed analyzer window with the body / organs / chemicals messages it expects.
/// Ported from the old Content.Server/Medical/HealthAnalyzerSystem.cs.
/// </remarks>
public sealed partial class ServerHealthAnalyzerSystem : HealthAnalyzerSystem
{
    [Dependency] private EntityQuery<TemperatureComponent> _temperatureQuery;

    // Shitmed Change Start
    [Dependency] private IGameTiming _gameTiming = default!;
    [Dependency] private SharedUserInterfaceSystem _uiSystem = default!;
    [Dependency] private SharedBodySystem _bodySystem = default!;
    [Dependency] private SharedSolutionContainerSystem _solutionContainerSystem = default!;
    [Dependency] private BloodstreamSystem _bloodstreamSystem = default!;
    [Dependency] private WoundSystem _woundSystem = default!;
    [Dependency] private TraumaSystem _trauma = default!;
    [Dependency] private MobThresholdSystem _threshold = default!; // Goobstation
    [Dependency] private ChatSystem _chat = default!; // Goobstation

    public override void Initialize()
    {
        base.Initialize();

        Subs.BuiEvents<HealthAnalyzerComponent>(HealthAnalyzerUiKey.Key, subs =>
        {
            subs.Event<HealthAnalyzerPartMessage>(OnHealthAnalyzerPartSelected);
            subs.Event<HealthAnalyzerModeSelectedMessage>(OnHealthAnalyzerModeSelected);
        });
    }
    // Shitmed Change End

    public override HealthAnalyzerUiState GetHealthAnalyzerUiState(EntityUid? target, bool scanMode)
    {
        var state = base.GetHealthAnalyzerUiState(target, scanMode);

        if (_temperatureQuery.TryComp(target, out var temp))
            state.Temperature = temp.Temperature;

        return state;
    }

    // Shitmed Change Start
    /// <summary>
    /// Goob's analyzer window is not driven by <see cref="HealthAnalyzerUiState"/>, send it the Shitmed messages instead.
    /// </summary>
    protected override void UpdateUi(Entity<HealthAnalyzerComponent> analyzer, EntityUid? lastTarget = null)
    {
        // Keep the BUI state official code and tests look at up to date as well.
        base.UpdateUi(analyzer, lastTarget);

        if ((analyzer.Comp.ScannedEntity ?? lastTarget) is not { } target || Deleted(target))
            return;

        var scanMode = analyzer.Comp.ScannedEntity != null && analyzer.Comp.IsAnalyzerActive;
        UpdateScannedUser(analyzer, target, scanMode, analyzer.Comp.CurrentMode, analyzer.Comp.CurrentBodyPart);
    }

    /// <summary>
    /// Shitmed Change: Handle the selection of a body part on the health analyzer
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that's receiving the updates</param>
    /// <param name="args">The message containing the selected part</param>
    private void OnHealthAnalyzerPartSelected(Entity<HealthAnalyzerComponent> healthAnalyzer, ref HealthAnalyzerPartMessage args)
    {
        if (!TryGetEntity(args.Owner, out var owner))
            return;

        healthAnalyzer.Comp.CurrentMode = HealthAnalyzerMode.Body; // If you press a part ye get redirected bozo.
        if (args.BodyPart == null)
        {
            BeginAnalyzingEntity(healthAnalyzer, owner.Value, null);
        }
        else
        {
            var (targetType, targetSymmetry) = _bodySystem.ConvertTargetBodyPart(args.BodyPart.Value);
            if (_bodySystem.GetBodyChildrenOfType(owner.Value, targetType, symmetry: targetSymmetry) is { } part)
                BeginAnalyzingEntity(healthAnalyzer, owner.Value, part.FirstOrDefault().Id);
        }
    }

    /// <summary>
    /// Shitmed Change: Handle the selection of a different health analyzer mode
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer that's receiving the updates</param>
    /// <param name="args">The message containing the selected mode</param>
    private void OnHealthAnalyzerModeSelected(Entity<HealthAnalyzerComponent> healthAnalyzer, ref HealthAnalyzerModeSelectedMessage args)
    {
        if (!TryGetEntity(args.Owner, out var owner))
            return;

        healthAnalyzer.Comp.CurrentMode = args.Mode; // If you press a part ye get redirected bozo.
        BeginAnalyzingEntity(healthAnalyzer, owner.Value);
    }

    /// <summary>
    /// Send an update for the target to the healthAnalyzer
    /// </summary>
    /// <param name="healthAnalyzer">The health analyzer</param>
    /// <param name="target">The entity being scanned</param>
    /// <param name="scanMode">True makes the UI show ACTIVE, False makes the UI show INACTIVE</param>
    /// <param name="mode">The analyzer mode (body, organs, chemicals)</param>
    /// <param name="part">Shitmed Change: The body part being scanned, if any</param>
    public void UpdateScannedUser(Entity<HealthAnalyzerComponent> healthAnalyzer, EntityUid target, bool scanMode, HealthAnalyzerMode mode, EntityUid? part = null)
    {
        var analyzerComp = healthAnalyzer.Comp;
        if (!_uiSystem.HasUi(healthAnalyzer, HealthAnalyzerUiKey.Key)
            || !TryComp<BodyComponent>(target, out var body))
            return;

        var bodyTemperature = float.NaN;

        if (_temperatureQuery.TryComp(target, out var temp))
            bodyTemperature = temp.Temperature;

        var bloodAmount = float.NaN; // Goobstation
        var unrevivable = false;
        var bloodLow = false; // Goobstation

        if (TryComp<BloodstreamComponent>(target, out var bloodstream)) // Goobstation - Don't resolve twice
        {
            bloodAmount = _bloodstreamSystem.GetBloodLevel((target, bloodstream)); // Goob - Fix (bloodless targets)
            bloodLow = bloodAmount < bloodstream.BloodlossThreshold; // Goobstation
        }

        // Goobstation - health analyzer speaker
        if (analyzerComp.HasSpeaker
            && analyzerComp.SpeakerNextMessage < _gameTiming.CurTime
            && TryComp(target, out DamageableComponent? damageableComp))
        {
            analyzerComp.SpeakerNextMessage = _gameTiming.CurTime + analyzerComp.SpeakerUpdateRate;

            var msg = Loc.GetString(analyzerComp.SpeakerMessage,
                ("damage", damageableComp.TotalDamage.ToString()),
                ("bloodLevel", float.IsNaN(bloodAmount) ? "0" : $"{bloodAmount * 100:F1}") // Goob - Fix (bloodless targets)
            );

            _chat.TrySendInGameICMessage(healthAnalyzer, msg, InGameICChatType.Speak, hideChat: true);
        }

        // Goobstation start
        var bodyStatus = _woundSystem.GetDamageableStatesOnBody(target); // Goob
        Dictionary<TargetBodyPart, bool> bleeding; // Goobstation - removed unnecessary allocation

        var vitalDamage = FixedPoint2.Zero;
        if (TryComp<DamageableComponent>(target, out var damageableComponent))
            vitalDamage = _threshold.CheckVitalDamage(target, damageableComponent);
        // Goobstation end

        switch (mode)
        {
            case HealthAnalyzerMode.Body:
                unrevivable = false;
                FetchBodyData(target, body, out var traumas, out var pain, out bleeding);
                if (TryComp<UnrevivableComponent>(target, out var unrevivableComp) && unrevivableComp.Analyzable)
                    unrevivable = true;

                _uiSystem.ServerSendUiMessage(healthAnalyzer.Owner, HealthAnalyzerUiKey.Key, new HealthAnalyzerBodyMessage(
                    GetNetEntity(target),
                    bodyTemperature,
                    bloodAmount,
                    scanMode,
                    unrevivable,
                    bodyStatus,
                    bleeding,
                    vitalDamage, // Goobstation
                    traumas,
                    pain,
                    bloodLow, // Goobstation
                    part != null ? GetNetEntity(part) : null
                ));
                break;

            case HealthAnalyzerMode.Organs:
                bleeding = FetchBleedData((target, body)); // GraveShift
                var organs = FetchOrganData(target);
                _uiSystem.ServerSendUiMessage(healthAnalyzer.Owner, HealthAnalyzerUiKey.Key, new HealthAnalyzerOrgansMessage(
                    GetNetEntity(target),
                    bodyTemperature,
                    bloodAmount,
                    scanMode,
                    bleeding,
                    vitalDamage, // Goobstation
                    bodyStatus,
                    organs
                ));
                break;

            case HealthAnalyzerMode.Chemicals:
                bleeding = FetchBleedData((target, body)); // GraveShift
                var chemicals = FetchChemicalData(target);
                _uiSystem.ServerSendUiMessage(healthAnalyzer.Owner, HealthAnalyzerUiKey.Key, new HealthAnalyzerChemicalsMessage(
                    GetNetEntity(target),
                    bodyTemperature,
                    bloodAmount,
                    scanMode,
                    bleeding,
                    vitalDamage, // Goobstation
                    bodyStatus,
                    chemicals
                ));
                break;
        }
    }

    private void FetchBodyData(EntityUid target,
        BodyComponent body,
        out Dictionary<NetEntity, List<WoundableTraumaData>> traumas,
        out Dictionary<NetEntity, FixedPoint2> pain,
        out Dictionary<TargetBodyPart, bool> bleeding)
    {
        traumas = new();
        pain = new();
        bleeding = new();

        if (_bodySystem.GetRootPartOrNull((target, body)) is not { } rootPart) // GraveShift
            return;

        foreach (var (woundable, component) in _woundSystem.GetAllWoundableChildren(rootPart))
        {
            traumas.Add(GetNetEntity(woundable), FetchTraumaData(woundable, component));
            pain.Add(GetNetEntity(woundable), FetchPainData(woundable, component));
            var part = _bodySystem.GetTargetBodyPart(woundable);
            bleeding[part] = bleeding.GetValueOrDefault(part) || component.Bleeds > 0;
        }
    }

    private Dictionary<TargetBodyPart, bool> FetchBleedData(Entity<BodyComponent?> body) // GraveShift
    {
        var bleeding = new Dictionary<TargetBodyPart, bool>();

        if (_bodySystem.GetRootPartOrNull(body) is not { } rootPart) // GraveShift
            return bleeding;

        foreach (var (woundable, component) in _woundSystem.GetAllWoundableChildren(rootPart))
        {
            var part = _bodySystem.GetTargetBodyPart(woundable);
            bleeding[part] = bleeding.GetValueOrDefault(part) || component.Bleeds > 0;
        }

        return bleeding;
    }

    private List<WoundableTraumaData> FetchTraumaData(EntityUid target,
        WoundableComponent woundable)
    {
        var traumasList = new List<WoundableTraumaData>();

        if (_trauma.TryGetWoundableTrauma(target, out var traumasFound))
        {
            foreach (var trauma in traumasFound)
            {
                if (trauma.Comp.TraumaType == TraumaSystem.BoneDamage
                    && trauma.Comp.TraumaTarget is { } boneWoundable
                    && TryComp(boneWoundable, out BoneComponent? boneComp))
                {
                    traumasList.Add(new WoundableTraumaData(ToPrettyString(target),
                        trauma.Comp.TraumaType.ToString(), trauma.Comp.TraumaSeverity, boneComp.BoneSeverity.ToString(), trauma.Comp.TargetType));

                    continue;
                }

                traumasList.Add(new WoundableTraumaData(ToPrettyString(trauma),
                        trauma.Comp.TraumaType.ToString(), trauma.Comp.TraumaSeverity, targetType: trauma.Comp.TargetType));
            }
        }

        return traumasList;
    }

    private FixedPoint2 FetchPainData(EntityUid target,
        WoundableComponent woundable)
    {
        var pain = FixedPoint2.Zero;

        if (!TryComp<NerveComponent>(target, out var nerve))
            return pain;

        return nerve.PainFeels;
    }

    private Dictionary<NetEntity, OrganTraumaData> FetchOrganData(EntityUid target)
    {
        var organs = new Dictionary<NetEntity, OrganTraumaData>();
        if (!TryComp<BodyComponent>(target, out var body))
            return organs;

        foreach (var (organId, organComp) in _bodySystem.GetBodyOrgans(target))
        {
            organs.Add(GetNetEntity(organId), new OrganTraumaData(organComp.OrganIntegrity,
                organComp.IntegrityCap,
                organComp.OrganSeverity,
                organComp.IntegrityModifiers
                    .Select(x => (x.Key.Item1, x.Value))
                    .ToList()));
        }

        return organs;
    }

    private Dictionary<NetEntity, Solution> FetchChemicalData(EntityUid target)
    {
        var solutionsList = new Dictionary<NetEntity, Solution>();

        if (!TryComp(target, out SolutionManagerComponent? container))
            return solutionsList;

        foreach (var (name, solution) in _solutionContainerSystem.EnumerateSolutions((target, container)))
        {
            if (name is null
                || name == BloodstreamComponent.DefaultBloodTemporarySolutionName
                || name == "print" // I hate this so fucking much.
                || !TryGetNetEntity(solution, out var netSolution))
                continue;

            solutionsList.Add(netSolution.Value, solution.Comp.Solution);
        }

        if (TryComp<BodyComponent>(target, out var body)
            && _bodySystem.TryGetBodyOrganEntityComps<StomachComponent>((target, body), out var stomachs))
        {
            foreach (var stomach in stomachs)
            {
                if (stomach.Comp1.Solution is null
                    || !TryGetNetEntity(stomach.Comp1.Solution, out var netSolution))
                    continue;

                solutionsList.Add(netSolution.Value, stomach.Comp1.Solution.Value.Comp.Solution); // This is horrible.
            }
        }

        return solutionsList;
    }
    // Shitmed Change End
}
