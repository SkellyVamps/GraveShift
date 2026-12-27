// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Shared.StatusIcon;
using Robust.Shared.Prototypes;

namespace Content.Shared._GraveShift.StatusIcon;

/// <summary>
/// The job icons a voice mask, voice modulator or voice disguiser offers: every icon that is in a
/// <see cref="JobIconGroupPrototype"/>, except those Goob never let players pick.
/// </summary>
public static class SelectableJobIcons
{
    private static readonly HashSet<ProtoId<JobIconPrototype>> Blocked = new()
    {
        "JobIconAdmin",
        "JobIconSeniorEngineer",
        "JobIconSeniorOfficer",
        "JobIconSeniorPhysician",
        "JobIconSeniorResearcher",
    };

    public static HashSet<ProtoId<JobIconPrototype>> GetAll(IPrototypeManager prototypes)
    {
        return prototypes.EnumeratePrototypes<JobIconGroupPrototype>()
            .SelectMany(group => group.Icons)
            .Where(icon => !Blocked.Contains(icon))
            .ToHashSet();
    }

    public static bool IsSelectable(IPrototypeManager prototypes, ProtoId<JobIconPrototype> icon)
    {
        return !Blocked.Contains(icon)
            && prototypes.EnumeratePrototypes<JobIconGroupPrototype>().Any(group => group.Icons.Contains(icon));
    }
}
