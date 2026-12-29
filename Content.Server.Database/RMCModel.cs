// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

[Table("rmc_discord_accounts")]
public sealed class RMCDiscordAccount
{
    [Key]
    public ulong Id { get; set; }

    // GraveShift start - several game accounts for each person, and data removal
    public List<RMCLinkedAccount> LinkedAccounts { get; set; } = default!;

    /// <summary>
    /// Somebody asked to have the data of this Discord account removed, but a ban was in the way. Always UTC.
    /// </summary>
    public DateTime? EraseRequestedAt { get; set; }
    // GraveShift end
    public List<RMCLinkedAccountLogs> LinkedAccountLogs { get; set; } = default!;
}

[Table("rmc_linked_accounts")]
public sealed class RMCLinkedAccount
{
    [Key]
    public Guid PlayerId { get; set; }

    public Player Player { get; set; } = default!;

    public ulong DiscordId { get; set; }

    public RMCDiscordAccount Discord { get; set; } = default!;

    // GraveShift start - who linked it and what it counts for. Dates are always UTC.
    /// <summary>
    /// The account that counts for the person. There can be only one for each Discord account.
    /// </summary>
    public bool IsMain { get; set; }

    /// <summary>
    /// Null for old links whose date is not known.
    /// </summary>
    public DateTime? LinkedAt { get; set; }

    /// <summary>
    /// The staff member who made the link, or null if the player did. A plain column without a foreign key.
    /// </summary>
    public Guid? LinkedBy { get; set; }

    public string? Reason { get; set; }

    /// <summary>
    /// When the owner of the game account agreed in the game that this Discord account may use their staff rights.
    /// </summary>
    public DateTime? RightsConfirmedAt { get; set; }

    /// <summary>
    /// Whether the owner of the game account has read in the game who they are linked to. Old links count as read.
    /// </summary>
    public bool OwnerTold { get; set; }
    // GraveShift end
}

[Table("rmc_patron_tiers")]
[Index(nameof(LobbyMessage))]
[Index(nameof(RoundEndShoutout))]
public sealed class RMCPatronTier
{
    [Key]
    [DatabaseGenerated(DatabaseGeneratedOption.None)] // Goob - tiers are defined by prototypes
    public int Id { get; set; }

    public bool ShowOnCredits { get; set; }

    public bool GhostColor { get; set; }

    // Goob - ghost cosmetics
    public bool GhostCosmetics { get; set; }

    // Goob - ghost cosmetics
    public bool GhostParticles { get; set; }

    public bool LobbyMessage { get; set; }

    public bool RoundEndShoutout { get; set; }

    public string Name { get; set; } = default!;

    public string? Icon { get; set; }

    public ulong DiscordRole { get; set; }

    public int Priority { get; set; }

    public List<RMCPatron> Patrons { get; set; } = default!;
}

[Table("rmc_patrons")]
[Index(nameof(TierId))]
public sealed class RMCPatron
{
    [Key]
    public Guid PlayerId { get; set; }

    public Player Player { get; set; } = default!;

    public int TierId { get; set; }

    public RMCPatronTier Tier { get; set; } = default!;
    public int? GhostColor { get; set; } = default!;
    // Goob start - ghost cosmetics: selected cosmetic prototype ids
    public string? GhostParticles { get; set; }
    public string? GhostHat { get; set; }
    public string? GhostMask { get; set; }
    public string? OocIcon { get; set; }
    // Goob end
    // GraveShift start - perks that the Discord bot gave because of a role. Dates are always UTC.
    /// <summary>
    /// Whether the bot gave the level. False: somebody gave it by hand, and the bot never touches it.
    /// </summary>
    public bool FromDiscord { get; set; }

    /// <summary>
    /// Since when the person has no role for this level any more, or only one for a lower level. Null while all is right.
    /// </summary>
    public DateTime? RoleLostAt { get; set; }

    /// <summary>
    /// When the bot ended the perks. The row stays with everything they chose, but counts nowhere in the game. Null while they last.
    /// </summary>
    public DateTime? EndedAt { get; set; }
    // GraveShift end
    public RMCPatronLobbyMessage? LobbyMessage { get; set; } = default!;
    public RMCPatronRoundEndNTShoutout? RoundEndNTShoutout { get; set; } = default!;
}

[Table("rmc_linking_codes")]
[Index(nameof(Code))]
public sealed class RMCLinkingCodes
{
    [Key]
    public Guid PlayerId { get; set; }

    public Player Player { get; set; } = default!;

    public Guid Code { get; set; }

    public DateTime CreationTime { get; set; }
}

[Table("rmc_linked_accounts_logs")]
[Index(nameof(PlayerId))]
[Index(nameof(DiscordId))]
[Index(nameof(At))]
public sealed class RMCLinkedAccountLogs
{
    [Key]
    public int Id { get; set; }

    public Guid PlayerId { get; set; }

    public Player Player { get; set; } = default!;

    public ulong DiscordId { get; set; }

    public RMCDiscordAccount Discord { get; set; } = default!;

    public DateTime At { get; set; }

    // GraveShift start - how the link was made and how it ended. Account columns have no foreign keys.
    /// <summary>
    /// The staff member who made the link, or null if the player did.
    /// </summary>
    public Guid? AddedBy { get; set; }

    /// <summary>
    /// Why staff made it.
    /// </summary>
    public string? Reason { get; set; }

    /// <summary>
    /// Null while the link lasts. Always UTC.
    /// </summary>
    public DateTime? UnlinkedAt { get; set; }

    /// <summary>
    /// The account of whoever ended it in the game, or null if the player did it from Discord. <see cref="Guid.Empty"/> if the link
    /// ended before all this was written down: then nobody knows who it was, and <see cref="UnlinkedAt"/> is only a stand-in.
    /// </summary>
    public Guid? UnlinkedBy { get; set; }

    /// <summary>
    /// Why staff ended it.
    /// </summary>
    public string? UnlinkReason { get; set; }

    /// <summary>
    /// Whether it is the main account, or was at the end.
    /// </summary>
    public bool WasMain { get; set; }
    // GraveShift end
}

[Table(("rmc_patron_lobby_messages"))]
public sealed class RMCPatronLobbyMessage
{
    [Key, ForeignKey("Patron")]
    public Guid PatronId { get; set; }

    public RMCPatron Patron { get; set; } = default!;

    [StringLength(500)]
    public string Message { get; set; } = default!;
}

[Table(("rmc_patron_round_end_nt_shoutouts"))]
public sealed class RMCPatronRoundEndNTShoutout
{
    [Key, ForeignKey("Patron")]
    public Guid PatronId { get; set; }

    public RMCPatron Patron { get; set; } = default!;

    [StringLength(100), Required]
    public string Name { get; set; } = default!;
}
