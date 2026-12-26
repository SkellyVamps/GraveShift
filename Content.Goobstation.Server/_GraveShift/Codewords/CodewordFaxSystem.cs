// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Common._GraveShift.Codewords;
using Content.Server.Fax;
using Content.Server.Shuttles.Components;
using Content.Shared.Codewords;
using Content.Shared.Fax.Components;
using Content.Shared.GameTicking;
using Content.Shared.GameTicking.Events;
using Content.Shared.Paper;
using Robust.Shared.Configuration;
using Robust.Shared.Prototypes;
using Robust.Shared.Random;
using Robust.Shared.Utility;

namespace Content.Goobstation.Server._GraveShift.Codewords;

/// <summary>
/// Faxes the round's real traitor codewords to Central Command, once per round at a random moment.
/// Only Central Command's own kind of fax machine gets it, and only one that stands on Central Command itself:
/// some stations and shuttles have that machine too.
/// </summary>
public sealed partial class CodewordFaxSystem : EntitySystem
{
    [Dependency] private IConfigurationManager _cfg = default!;
    [Dependency] private IRobustRandom _random = default!;
    [Dependency] private CodewordSystem _codewords = default!;
    [Dependency] private FaxSystem _fax = default!;
    [Dependency] private GameTicker _ticker = default!;

    private static readonly EntProtoId CentcommFax = "FaxMachineCentcom";
    private static readonly EntProtoId FaxPaper = "PaperCodewordFax";
    private static readonly ProtoId<CodewordFactionPrototype> Faction = "Traitor";

    private bool _enabled;
    private float _minMinutes;
    private float _maxMinutes;

    // Where in the time window the fax falls, from 0 to 1. Null when there is nothing left to send.
    private float? _roll;

    /// <summary>
    /// The round time at which the fax arrives, or null if none is on its way.
    /// </summary>
    public TimeSpan? DueAt => _enabled && _roll is { } roll
        ? TimeSpan.FromMinutes(_minMinutes + roll * Math.Max(0f, _maxMinutes - _minMinutes))
        : null;

    public override void Initialize()
    {
        base.Initialize();

        SubscribeLocalEvent<RoundStartingEvent>(OnRoundStarting);
        SubscribeLocalEvent<RoundRestartCleanupEvent>(OnRoundRestart);

        Subs.CVar(_cfg, CodewordFaxCVars.Enabled, value => _enabled = value, true);
        Subs.CVar(_cfg, CodewordFaxCVars.MinMinutes, value => _minMinutes = value, true);
        Subs.CVar(_cfg, CodewordFaxCVars.MaxMinutes, value => _maxMinutes = value, true);
    }

    private void OnRoundStarting(RoundStartingEvent args)
    {
        _roll = _random.NextFloat();
    }

    private void OnRoundRestart(RoundRestartCleanupEvent args)
    {
        _roll = null;
    }

    public override void Update(float frameTime)
    {
        base.Update(frameTime);

        if (DueAt is not { } due || _ticker.RunLevel != GameRunLevel.InRound || _ticker.RoundDuration() < due)
            return;

        // One try per round, whether or not there is a machine for it.
        _roll = null;
        Send();
    }

    private void Send()
    {
        var machines = GetMachines();
        if (machines.Count == 0 || !_codewords.CodewordsAvailable())
            return;

        var target = _random.Pick(machines);
        var printout = new FaxPrintout(
            GetText(_codewords.GetCodewords(Faction)),
            Loc.GetString("codeword-fax-paper-name"),
            null,
            FaxPaper,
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
            senderFaxName: Loc.GetString("codeword-fax-sender"));

        // Straight into the machine: nothing goes over the fax network, where others could pick it up.
        _fax.Receive(target.Owner, printout, null, target.Comp);
    }

    private List<Entity<FaxMachineComponent>> GetMachines()
    {
        var grids = new HashSet<EntityUid>();
        var stations = AllEntityQuery<StationCentcommComponent>();
        while (stations.MoveNext(out var centcomm))
        {
            if (centcomm.Entity is { } grid)
                grids.Add(grid);
        }

        var machines = new List<Entity<FaxMachineComponent>>();
        var query = EntityQueryEnumerator<FaxMachineComponent, TransformComponent, MetaDataComponent>();
        while (query.MoveNext(out var uid, out var fax, out var xform, out var meta))
        {
            if (meta.EntityPrototype?.ID == CentcommFax.Id && xform.GridUid is { } grid && grids.Contains(grid))
                machines.Add((uid, fax));
        }

        return machines;
    }

    private string GetText(string[] codewords)
    {
        var lines = new List<string>
        {
            Loc.GetString("codeword-fax-letterhead"),
            Loc.GetString("codeword-fax-title"),
            Loc.GetString("codeword-fax-intro"),
            string.Empty,
        };
        lines.AddRange(codewords.Select(word => Loc.GetString("codeword-fax-word", ("word", FormattedMessage.EscapeText(word)))));
        lines.Add(string.Empty);
        lines.Add(Loc.GetString("codeword-fax-handling"));
        lines.Add(Loc.GetString("codeword-fax-signature"));
        return string.Join('\n', lines);
    }
}
