// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.Bed.Cryostorage;
using Content.Shared.GameTicking;
using Content.Shared.Mind;
using Content.Shared.Roles;
using Content.Shared.Roles.Components;
using Content.Shared.Silicons.Borgs.Components;
using Robust.Shared.Prototypes;

namespace Content.Server.GameTicking;

public sealed partial class ServerGameTicker
{
    /// <summary>
    /// Opens the round end summary with how the shift went: the light held if anybody of the crew is still alive.
    /// </summary>
    public void AddShiftResult(ref RoundEndTextAppendEvent ev)
    {
        // Central Command and response teams visit the station, they aren't its crew. The jobs a player can pick in the
        // lobby, such as the Blueshield, do work on the station.
        var visitors = ProtoMan.EnumeratePrototypes<DepartmentPrototype>()
            .Where(department => department.EditorHidden)
            .SelectMany(department => department.Roles)
            .Where(job => ProtoMan.Index(job) is { SetPreference: false })
            .ToHashSet();

        var alive = 0;
        var total = 0;
        var query = EntityQueryEnumerator<MindComponent>();
        while (query.MoveNext(out var uid, out var mind))
        {
            if (!_role.MindHasRole<JobRoleComponent>(uid, out var role) ||
                role.Value.Comp1.JobPrototype is not { } job ||
                visitors.Contains(job))
                continue;

            // Whoever went into cryosleep left the shift safely and is neither a survivor nor a loss.
            if (HasComp<CryostorageContainedComponent>(GetEntity(mind.OriginalOwnedEntity)))
                continue;

            total++;

            // Cyborgs always count as dead for objectives, but a working one did make it through the shift.
            var dead = HasComp<BorgChassisComponent>(mind.OwnedEntity)
                ? Mind.IsCharacterDeadPhysically(mind)
                : Mind.IsCharacterDeadIc(mind);

            if (!dead)
                alive++;
        }

        if (total == 0)
            return;

        ev.AddLine(Loc.GetString(alive > 0 ? "graveshift-round-end-held" : "graveshift-round-end-out",
            ("alive", alive),
            ("total", total)));
    }
}
