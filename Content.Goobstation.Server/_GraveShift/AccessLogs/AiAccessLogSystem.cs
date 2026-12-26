// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Shared._GraveShift.AccessLogs;
using Content.Shared.Access.Components;
using Content.Shared.Access.Systems;
using Content.Shared.Popups;
using Content.Shared.Power.EntitySystems;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Verbs;
using Robust.Shared.Player;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.AccessLogs;

/// <summary>
/// Lets the station AI read who used a door or console that checks IDs. Not while the device is without power or its AI
/// wire is cut, and not on devices that let everyone through, although those keep a log as well.
/// </summary>
public sealed partial class AiAccessLogSystem : EntitySystem
{
    [Dependency] private AccessReaderSystem _access = default!;
    [Dependency] private SharedPopupSystem _popup = default!;
    [Dependency] private SharedPowerReceiverSystem _power = default!;

    private static readonly SpriteSpecifier Icon =
        new SpriteSpecifier.Texture(new ResPath("/Textures/Interface/VerbIcons/clock.svg.192dpi.png"));

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<AccessReaderComponent, GetVerbsEvent<Verb>>(OnGetVerbs);
    }

    private void OnGetVerbs(Entity<AccessReaderComponent> ent, ref GetVerbsEvent<Verb> args)
    {
        if (!args.CanInteract || !args.CanAccess || !HasComp<StationAiHeldComponent>(args.User) || !ChecksIds(ent))
            return;

        var user = args.User;
        args.Verbs.Add(new Verb
        {
            Text = Loc.GetString("ai-access-log-verb"),
            Message = Loc.GetString("ai-access-log-verb-message"),
            Icon = Icon,
            Act = () => ShowLog(ent, user),
        });
    }

    private void ShowLog(Entity<AccessReaderComponent> ent, EntityUid user)
    {
        if (!TryComp<ActorComponent>(user, out var actor))
            return;

        if (!CanRead(ent))
        {
            _popup.PopupEntity(Loc.GetString("ai-device-not-responding"), user, user, PopupType.MediumCaution);
            return;
        }

        var records = ent.Comp.AccessLog.Reverse().ToList();
        RaiseNetworkEvent(new AiAccessLogEvent(Name(ent), records), actor.PlayerSession);
    }

    /// <summary>
    /// Whether the device answers the AI: it has power and its AI wire is whole.
    /// </summary>
    public bool CanRead(EntityUid device)
    {
        return TryComp<StationAiWhitelistComponent>(device, out var whitelist) &&
               whitelist.Enabled &&
               _power.IsPowered(device);
    }

    private bool ChecksIds(Entity<AccessReaderComponent> ent)
    {
        return _access.GetMainAccessReader(ent, out var main) &&
               main.Value.Comp is { Enabled: true } reader &&
               (reader.AccessLists.Count > 0 || reader.AccessKeys.Count > 0);
    }
}
