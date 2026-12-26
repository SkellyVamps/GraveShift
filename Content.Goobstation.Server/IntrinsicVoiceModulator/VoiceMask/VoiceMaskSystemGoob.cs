using Content.Goobstation.Shared.IntrinsicVoiceModulator.VoiceMask;
using Content.Server.VoiceMask;
using Content.Shared.VoiceMask; // GraveShift - upstream moved VoiceMaskComponent to Shared
using Content.Shared.Chat.RadioIconsEvents;
using Content.Shared.Inventory;
using Content.Shared.Popups;
using Content.Shared.Roles.Jobs;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server.IntrinsicVoiceModulator.VoiceMask;

/// <summary>
/// This handles...
/// </summary>
public sealed partial class VoiceMaskSystemGoob : EntitySystem
{
    [Dependency] private SharedJobSystem _job = default!;
    [Dependency] private SharedPopupSystem _popupSystem = default!;
    [Dependency] private IPrototypeManager _proto = default!;
    [Dependency] private VoiceMaskSystem _voicemask = default!;

    public override void Initialize()
    {
        SubscribeLocalEvent<VoiceMaskComponent, VoiceMaskChangeJobIconMessage>(OnChangeJobIcon); // Gaby Station -> Job icons
        SubscribeLocalEvent<VoiceMaskComponent, InventoryRelayedEvent<TransformSpeakerJobIconEvent>>(OnTransformJobIcon); // GabyStation -> Radio icons
    }

    private void OnTransformJobIcon(Entity<VoiceMaskComponent> ent, ref InventoryRelayedEvent<TransformSpeakerJobIconEvent> args)
    {
        if (ent.Comp.JobIconProtoId is { } jobIcon)
            args.Args.JobIcon = jobIcon;

        if (!string.IsNullOrWhiteSpace(ent.Comp.JobName))
            args.Args.JobName = ent.Comp.JobName;
    }

    private void OnChangeJobIcon(Entity<VoiceMaskComponent> entity, ref VoiceMaskChangeJobIconMessage ev)
    {
        if (!_proto.TryIndex(ev.JobIconProtoId, out var proto)
            || !IsSelectableIcon(proto)) // Goob - AllowSelection was replaced by job icon groups upstream
            return;

        entity.Comp.JobIconProtoId = proto.ID;

        entity.Comp.JobName = _job.TryFindJobFromIcon(proto, out var job) ? job.LocalizedName : null;

        _popupSystem.PopupEntity(Loc.GetString("voice-mask-popup-success"), entity, ev.Actor);
        _voicemask.UpdateUI(entity);
    }

    /// <summary>
    /// Goob - a job icon is selectable if it is part of any <see cref="Content.Shared.StatusIcon.JobIconGroupPrototype"/>
    /// (what the agent ID card offers).
    /// </summary>
    private bool IsSelectableIcon(Content.Shared.StatusIcon.JobIconPrototype icon)
    {
        foreach (var group in _proto.EnumeratePrototypes<Content.Shared.StatusIcon.JobIconGroupPrototype>())
        {
            if (group.Icons.Contains(icon.ID))
                return true;
        }

        return false;
    }
}
