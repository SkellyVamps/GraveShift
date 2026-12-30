using Content.Shared._GraveShift.Body.Components; // GraveShift
using Content.Shared.Body; // GraveShift
using Content.Goobstation.Shared.Changeling.Actions;
using Content.Goobstation.Shared.Changeling.Components;
using Content.Shared.Actions;
using Content.Shared.Body.Components;
using Content.Shared.Body.Systems;
using Content.Shared.Popups;
using Robust.Shared.Audio.Systems;
using Robust.Shared.Prototypes;
using System.Linq;

namespace Content.Goobstation.Shared.Changeling.Systems;

public abstract partial class SharedChangelingRegenerateSystem : EntitySystem
{
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private SharedActionsSystem _actions = default!;
    [Dependency] private SharedAudioSystem _audio = default!;
    [Dependency] private BloodstreamSystem _blood = default!;
    [Dependency] private SharedBodySystem _body = default!;
    [Dependency] private SharedPopupSystem _popup = default!;

    private EntityQuery<BodyComponent> _bodyQuery;
    private EntityQuery<BloodstreamComponent> _bloodQuery;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<ChangelingRegenerateComponent, MapInitEvent>(OnMapInit);
        SubscribeLocalEvent<ChangelingRegenerateComponent, ComponentShutdown>(OnShutdown);

        SubscribeLocalEvent<ChangelingRegenerateComponent, ChangelingRegenerateEvent>(OnRegenerateAction);

        _bloodQuery = GetEntityQuery<BloodstreamComponent>();
        _bodyQuery = GetEntityQuery<BodyComponent>();
    }

    private void OnMapInit(Entity<ChangelingRegenerateComponent> ent, ref MapInitEvent args)
    {
        ent.Comp.ActionEnt = _actions.AddAction(ent, ent.Comp.ActionId);
    }

    private void OnShutdown(Entity<ChangelingRegenerateComponent> ent, ref ComponentShutdown args)
    {
        _actions.RemoveAction(ent.Owner, ent.Comp.ActionEnt);
    }

    private void OnRegenerateAction(Entity<ChangelingRegenerateComponent> ent, ref ChangelingRegenerateEvent args)
    {
        var missingLimbs = false;

        if (_bodyQuery.TryComp(ent, out var bodyComp))
        {
            var partsCount = _body.GetBodyChildren(ent, bodyComp).Count();
            var bodyProto = _proto.Index(CompOrNull<SurgicalBodyComponent>(ent)?.Layout); // GraveShift

            if (bodyProto != null)
                missingLimbs = bodyProto.LimbCount > partsCount; // GraveShift

            RegenerateChangelingBody(ent, bodyComp);
        }

        if (_bloodQuery.TryComp(ent, out var bloodComp))
        {
            _blood.TryModifyBleedAmount((ent, bloodComp), -bloodComp.BleedAmount);
            _blood.TryModifyBloodLevel((ent, bloodComp), bloodComp.BloodReferenceSolution.Volume);
        }

        if (missingLimbs)
            _audio.PlayPredicted(ent.Comp.RegenSound, ent, ent);

        _popup.PopupEntity(Loc.GetString(missingLimbs ? ent.Comp.LimbRegenPopup : ent.Comp.RegenPopup), ent, ent);

        args.Handled = true;
    }

    protected virtual void RegenerateChangelingBody(Entity<ChangelingRegenerateComponent> ent, BodyComponent bodyComp)
    {
        // go to ChangelingRegenerateSystem for logic
    }
}
