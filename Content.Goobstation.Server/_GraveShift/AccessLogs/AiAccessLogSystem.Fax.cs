// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using System.Text;
using Content.Goobstation.Shared._GraveShift.AccessLogs;
using Content.Server.Fax;
using Content.Shared.Administration.Logs;
using Content.Shared.Database;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking;
using Content.Shared.Popups;
using Content.Shared.Silicons.StationAi;
using Content.Shared.Station.Systems;
using Robust.Shared.Player;
using Robust.Shared.Timing;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.AccessLogs;

/// <summary>
/// The station AI faxes the log it read last to a fax machine on its station.
/// </summary>
public sealed partial class AiAccessLogSystem
{
    [Dependency] private FaxSystem _fax = default!;
    [Dependency] private IGameTiming _timing = default!;
    [Dependency] private ISharedAdminLogManager _adminLog = default!;
    [Dependency] private GameTicker _ticker = default!;
    [Dependency] private StationSystem _station = default!;

    /// <summary>
    /// As long as a fax machine needs between two pages.
    /// </summary>
    public static readonly TimeSpan FaxDelay = TimeSpan.FromSeconds(5);

    private void InitializeFax()
    {
        SubscribeNetworkEvent<AiFaxAccessLogEvent>(OnFaxLog);
    }

    private void SendLog(Entity<AiReadAccessLogComponent> ai, ICommonSession session)
    {
        RaiseNetworkEvent(new AiAccessLogEvent(ai.Comp.Device, ai.Comp.Records, GetFaxes(ai)), session);
    }

    private List<AiFaxDestination> GetFaxes(EntityUid ai)
    {
        var faxes = new List<AiFaxDestination>();
        var query = EntityQueryEnumerator<FaxMachineComponent>();
        while (query.MoveNext(out var uid, out var fax))
        {
            if (CanFaxTo(ai, (uid, fax)))
                faxes.Add(new AiFaxDestination(GetNetEntity(uid), fax.FaxName));
        }

        return faxes.OrderBy(fax => fax.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    /// <summary>
    /// Only the machines that stand on the AI's station, have power and show themselves to other fax machines.
    /// </summary>
    private bool CanFaxTo(EntityUid ai, Entity<FaxMachineComponent> fax)
    {
        var xform = Transform(fax);
        if (!fax.Comp.ResponsePings || !xform.Anchored || !_power.IsPowered(fax.Owner))
            return false;

        return xform.GridUid is { } grid && grid == Transform(ai).GridUid ||
               _station.GetOwningStation(ai) is { } station && station == _station.GetOwningStation(fax);
    }

    private void OnFaxLog(AiFaxAccessLogEvent ev, EntitySessionEventArgs args)
    {
        if (args.SenderSession.AttachedEntity is not { } user ||
            !HasComp<StationAiHeldComponent>(user) ||
            !TryComp<AiReadAccessLogComponent>(user, out var read) ||
            read.Records.Count == 0)
        {
            return;
        }

        if (_timing.CurTime < read.NextFax)
        {
            _popup.PopupEntity(Loc.GetString("ai-access-log-fax-wait"), user, user);
            return;
        }

        if (!TryGetEntity(ev.Machine, out var machine) ||
            !TryComp<FaxMachineComponent>(machine, out var fax) ||
            !CanFaxTo(user, (machine.Value, fax)))
        {
            _popup.PopupEntity(Loc.GetString("ai-access-log-fax-offline"), user, user, PopupType.MediumCaution);
            SendLog((user, read), args.SenderSession);
            return;
        }

        read.NextFax = _timing.CurTime + FaxDelay;
        var content = WriteLog((user, read));
        _fax.Receive(machine.Value,
            new FaxPrintout(content, Loc.GetString("ai-access-log-title"), read.Device, fax.PrintPaperId, senderFaxName: Name(user)),
            component: fax);
        _popup.PopupEntity(Loc.GetString("ai-access-log-fax-sent", ("fax", fax.FaxName)), user, user);
        _adminLog.Add(LogType.Action,
            LogImpact.Low,
            $"{ToPrettyString(user):actor} faxed the access log of {read.Device} to \"{fax.FaxName}\" {ToPrettyString(machine.Value):tool}: {content}");
    }

    private string WriteLog(Entity<AiReadAccessLogComponent> ai)
    {
        var text = new StringBuilder();
        text.AppendLine(Loc.GetString("ai-access-log-paper-header", ("device", FormattedMessage.EscapeText(ai.Comp.Device))));
        text.AppendLine();
        foreach (var record in ai.Comp.Records)
        {
            text.AppendLine(Loc.GetString("ai-access-log-paper-entry",
                ("time", Format(record.AccessTime)),
                ("name", FormattedMessage.EscapeText(record.Accessor))));
        }

        text.AppendLine();
        text.Append(Loc.GetString("ai-access-log-paper-footer",
            ("name", FormattedMessage.EscapeText(Name(ai))),
            ("time", Format(_ticker.RoundDuration()))));
        return text.ToString();
    }

    private static string Format(TimeSpan time)
    {
        return TimeSpan.FromSeconds(Math.Truncate(time.TotalSeconds)).ToString();
    }
}
