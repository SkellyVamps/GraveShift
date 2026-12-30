// SPDX-License-Identifier: AGPL-3.0-or-later

using Content.Shared.Cargo.Prototypes;
using Content.Shared.Examine;
using Content.Shared.Fax.Components;
using Content.Shared.Paper;
using Robust.Shared.Player;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.StationGoals;

// Paper text, fax delivery, announcements and the status strip shown on examine.
public sealed partial class StationGoalSystem
{
    /// <summary>
    /// The paper a fax machine prints for a station goal.
    /// </summary>
    private static readonly EntProtoId PaperStationGoal = "PaperStationGoal";

    private void InitializeDelivery()
    {
        SubscribeLocalEvent<StationGoalPaperComponent, ExaminedEvent>(OnPaperExamined);
    }

    /// <summary>
    /// Queues the goal's directive at the station's fax machines and returns how many received it.
    /// <see cref="StationGoalDelivery.Command"/> targets marked fax machines and those that receive nuke codes,
    /// falling back to one random station fax; <see cref="StationGoalDelivery.All"/> targets every station fax.
    /// An unpowered fax machine keeps the printout queued until power returns.
    /// </summary>
    /// <param name="goal">The goal to print.</param>
    /// <param name="mode">Which fax machines to target.</param>
    /// <param name="faxNames">Filled with the names of the fax machines that received the directive.</param>
    public int Deliver(Entity<StationGoalComponent> goal, StationGoalDelivery mode, List<string> faxNames)
    {
        LastDeliveryCount = 0;

        if (goal.Comp.Station is not { } station)
            return 0;

        var stationFaxes = new List<Entity<FaxMachineComponent>>();
        var commandFaxes = new List<Entity<FaxMachineComponent>>();
        var query = EntityQueryEnumerator<FaxMachineComponent>();
        while (query.MoveNext(out var uid, out var fax))
        {
            if (_station.GetOwningStation(uid) != station)
                continue;

            stationFaxes.Add((uid, fax));
            if (fax.ReceiveNukeCodes || HasComp<StationGoalFaxComponent>(uid))
                commandFaxes.Add((uid, fax));
        }

        List<Entity<FaxMachineComponent>> targets;
        if (mode == StationGoalDelivery.All)
            targets = stationFaxes;
        else if (commandFaxes.Count > 0)
            targets = commandFaxes;
        else if (stationFaxes.Count > 0)
            targets = new List<Entity<FaxMachineComponent>> { _random.Pick(stationFaxes) };
        else
            targets = stationFaxes;

        if (targets.Count == 0)
            return 0;

        var content = BuildDirective(goal);
        foreach (var target in targets)
        {
            var printout = new FaxPrintout(
                content,
                Loc.GetString("station-goal-paper-name"),
                null,
                PaperStationGoal,
                "paper_stamp-centcom",
                new List<StampDisplayInfo>
                {
                    new()
                    {
                        StampedName = Loc.GetString("stamp-component-stamped-name-centcom"),
                        StampedColor = Color.FromHex("#006600"),
                        StampLargeIcon = "large_stamp-centcom",
                    },
                },
                locked: true,
                senderFaxName: Loc.GetString("station-goal-fax-sender"));

            _fax.Receive(target.Owner, printout, null, target.Comp);
            faxNames.Add(target.Comp.FaxName);
        }

        LastDeliveryCount = targets.Count;
        return targets.Count;
    }

    /// <summary>
    /// Assembles the directive's text: one single-line message per line, joined with newlines.
    /// </summary>
    private string BuildDirective(Entity<StationGoalComponent> goal)
    {
        var stationName = goal.Comp.Station is { } station && Exists(station)
            ? FormattedMessage.EscapeText(Name(station))
            : string.Empty;

        var lines = new List<string>
        {
            Loc.GetString("station-goal-paper-letterhead"),
            Loc.GetString("station-goal-paper-reference",
                ("id", goal.Comp.Reference.ToString("0000")),
                ("station", stationName),
                ("time", FormatTime(goal.Comp.IssuedAt))),
            Loc.GetString("station-goal-paper-rule"),
            Loc.GetString("station-goal-paper-title", ("name", Loc.GetString(goal.Comp.Name))),
            Loc.GetString(goal.Comp.Briefing),
            string.Empty,
            Loc.GetString("station-goal-paper-objectives"),
        };

        foreach (var entry in GetProgress(goal))
        {
            lines.Add(Loc.GetString("station-goal-paper-objective", ("task", entry.Task)));
        }

        lines.Add(string.Empty);

        if (goal.Comp.Credits <= 0)
        {
            lines.Add(Loc.GetString("station-goal-paper-reward-none"));
        }
        else if (goal.Comp.RewardAccount is { } account)
        {
            lines.Add(Loc.GetString("station-goal-paper-reward-account",
                ("credits", goal.Comp.Credits),
                ("account", FormattedMessage.EscapeText(GetAccountName(account)))));
        }
        else
        {
            lines.Add(Loc.GetString("station-goal-paper-reward-split", ("credits", goal.Comp.Credits)));
        }

        lines.Add(Loc.GetString("station-goal-paper-status-note"));
        lines.Add(Loc.GetString("station-goal-paper-signature"));

        return string.Join('\n', lines);
    }

    /// <summary>
    /// The account's localized name if its prototype has one, otherwise its id.
    /// </summary>
    private string GetAccountName(ProtoId<CargoAccountPrototype> account)
    {
        if (ProtoMan.TryIndex(account, out var proto)
            && Loc.TryGetString(proto.Name, out var name))
            return name;

        return account.Id;
    }

    /// <summary>
    /// Announces a new or replacement goal to everyone who has joined the round.
    /// </summary>
    private void AnnounceIssued(Entity<StationGoalComponent> goal, List<string> faxNames, bool details, bool replaced)
    {
        var name = Loc.GetString(goal.Comp.Name);
        var summary = Loc.GetString(goal.Comp.Summary);
        var faxes = string.Join(", ", faxNames);

        string message;
        if (replaced)
            message = Loc.GetString("station-goal-announce-replaced", ("name", name), ("summary", summary));
        else if (faxNames.Count == 0)
            message = Loc.GetString("station-goal-announce-issued-no-fax", ("name", name), ("summary", summary));
        else if (details)
            message = Loc.GetString("station-goal-announce-issued", ("name", name), ("summary", summary), ("faxes", faxes));
        else
            message = Loc.GetString("station-goal-announce-issued-quiet", ("faxes", faxes));

        Announce(message);
    }

    /// <summary>
    /// Central Command announcement to everyone in the round, wherever they are
    /// (a station-scoped announcement would miss miners on Lavaland).
    /// </summary>
    private void Announce(string message)
    {
        _chat.DispatchFilteredAnnouncement(Filter.Empty().AddWhere(_ticker.UserHasJoinedGame), message);
    }

    private void OnPaperExamined(Entity<StationGoalPaperComponent> ent, ref ExaminedEvent args)
    {
        if (!args.IsInDetailsRange)
            return;

        using (args.PushGroup(nameof(StationGoalPaperComponent)))
        {
            if (!TryGetCurrentGoal(out var goal))
            {
                args.PushMarkup(Loc.GetString("station-goal-examine-none"));
                return;
            }

            var entries = GetProgress(goal);
            var name = Loc.GetString(goal.Comp.Name);

            if (goal.Comp.Completed)
            {
                args.PushMarkup(Loc.GetString("station-goal-examine-met",
                    ("name", name),
                    ("time", FormatTime(goal.Comp.CompletedAt ?? TimeSpan.Zero))));
            }
            else
            {
                args.PushMarkup(Loc.GetString("station-goal-examine-open",
                    ("name", name),
                    ("percent", ToPercent(GetOverallProgress(entries)))));
            }

            foreach (var entry in entries)
            {
                args.PushMarkup(FormattedMessage.EscapeText(entry.Status));
            }
        }
    }
}
