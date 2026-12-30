// SPDX-License-Identifier: AGPL-3.0-or-later

using System.Linq;
using Content.Goobstation.Server._GraveShift.Discord.Core;
using Content.Goobstation.Server._GraveShift.Discord.StaffMenu;
using Content.Server._GraveShift.Discord;
using Content.Shared.GameTicking.Prototypes;
using Robust.Shared.Prototypes;

namespace Content.Goobstation.Server._GraveShift.Discord.Commands;

/// <summary>
/// The drop-down lists of the staff menu, in this order.
/// </summary>
public enum ClerkModeKind : byte
{
    /// <summary>
    /// Several threats, often chosen by the game. Also every mode that nobody has sorted yet.
    /// </summary>
    Mixed,

    /// <summary>
    /// One main threat or a fixed pair.
    /// </summary>
    Threat,

    /// <summary>
    /// No antagonists at the start, or something special.
    /// </summary>
    Calm,
}

/// <summary>
/// Sorts the game modes into the drop-down lists of one message.
/// </summary>
public static class ClerkGameModes
{
    /// <summary>
    /// Discord allows five rows in a message. A list takes a whole one, and the buttons below need the last.
    /// </summary>
    public const int MaxLists = 4;

    // The one place where a mode gets its kind. What is in neither list is mixed.
    private static readonly ProtoId<GamePresetPrototype>[] Threat =
    [
        "Blob",
        "Changeling",
        "CosmicCult",
        "Honkops",
        "NukeLing",
        "Nukeops",
        "NukeTraitor",
        "OopsAllThieves",
        "Revolutionary",
        "RevLing",
        "RevTraitor",
        "Shadowling",
        "Traitor",
        "Traitorling",
        "Wizard",
        "Xenoborgs",
        "Xenomorphs",
        "Zombie",
        "Zombieteors",
    ];

    private static readonly ProtoId<GamePresetPrototype>[] Calm =
    [
        "Deathmatch",
        "Extended",
        "Greenshift",
        "KesslerSyndrome",
        "Sandbox",
        "Survival",
    ];

    public static ClerkModeKind KindOf(ProtoId<GamePresetPrototype> mode)
    {
        if (Threat.Contains(mode))
            return ClerkModeKind.Threat;

        return Calm.Contains(mode) ? ClerkModeKind.Calm : ClerkModeKind.Mixed;
    }

    /// <summary>
    /// Makes the lists: one for each kind, and another one for each 25 modes more. If that takes too many rows, the kinds share their lists.
    /// </summary>
    /// <param name="route">For the ids of the lists. A number stands behind it, because ids in a message must differ.</param>
    /// <param name="modes">The value of each option is the id of the mode. They keep their order.</param>
    /// <returns>All modes, as long as there are not more than 100.</returns>
    public static IReadOnlyList<ClerkMenu> MakeLists(string route, IReadOnlyList<ClerkMenuOption> modes)
    {
        var kinds = modes.GroupBy(mode => KindOf(mode.Value)).OrderBy(kind => kind.Key).ToList();
        var lists = kinds.SelectMany(kind => Split(kind.Key.ToString(), kind)).ToList();
        if (lists.Count > MaxLists)
            lists = Split("All", kinds.SelectMany(kind => kind)).Take(MaxLists).ToList();

        return lists.Select((list, i) => new ClerkMenu(ClerkId.Make(route, i.ToString()), list.Title, list.Options)).ToList();
    }

    private static IEnumerable<(string Title, ClerkMenuOption[] Options)> Split(string kind, IEnumerable<ClerkMenuOption> modes)
    {
        var parts = modes.Chunk(ClerkStaffMenu.MaxChoices).ToList();
        return parts.Select((part, i) => (
            Loc.GetString("clerk-staff-modes-list", ("kind", kind), ("list", i + 1), ("lists", parts.Count)),
            part));
    }
}
