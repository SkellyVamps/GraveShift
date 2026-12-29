// SPDX-License-Identifier: AGPL-3.0-or-later

using System;
using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.EntityFrameworkCore;

namespace Content.Server.Database;

// GraveShift: what the Discord bot stores. The links themselves are in RMCModel.cs.
public abstract partial class ServerDbContext
{
    public DbSet<LinkReward> LinkReward { get; set; } = default!;
    public DbSet<DiscordRole> DiscordRole { get; set; } = default!;
    public DbSet<DiscordBotMessage> DiscordBotMessage { get; set; } = default!;

    private static void GraveShiftDiscordOnModelCreating(ModelBuilder modelBuilder)
    {
        // Two indexes on one column: a plain one to search with, and one that refuses a second main account.
        modelBuilder.Entity<RMCLinkedAccount>()
            .HasIndex(l => l.DiscordId);

        modelBuilder.Entity<RMCLinkedAccount>()
            .HasIndex(l => l.DiscordId, "IX_rmc_linked_accounts_one_main")
            .IsUnique()
            .HasFilter("is_main");

        modelBuilder.Entity<LinkReward>()
            .HasOne(e => e.Player)
            .WithMany()
            .HasForeignKey(e => e.PlayerId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

/// <summary>
/// The account got the reward for linking. The row stays when the link ends, so that the reward comes only once.
/// </summary>
[Table("gs_link_reward")]
[Index(nameof(DiscordId), IsUnique = true)]
public sealed class LinkReward
{
    [Key]
    public Guid PlayerId { get; set; }

    public Player Player { get; set; } = default!;

    /// <summary>
    /// The Discord account it was linked to, which gets no second reward either. Null after its data was removed.
    /// </summary>
    public ulong? DiscordId { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime GivenAt { get; set; }
}

/// <summary>
/// A role that the bot has made on a Discord server.
/// </summary>
[Table("gs_discord_role")]
[PrimaryKey(nameof(GuildId), nameof(Key))]
public sealed class DiscordRole
{
    public ulong GuildId { get; set; }

    /// <summary>
    /// What the role is for, such as "linked".
    /// </summary>
    [StringLength(128)]
    public string Key { get; set; } = default!;

    public ulong RoleId { get; set; }
}

/// <summary>
/// A message or thread on Discord that the bot has to find again after a restart.
/// </summary>
[Table("gs_discord_message")]
[Index(nameof(GuildId), nameof(Kind), nameof(Key), IsUnique = true)]
[Index(nameof(ThreadId))]
public sealed class DiscordBotMessage
{
    [Key]
    public int Id { get; set; }

    public ulong GuildId { get; set; }

    /// <summary>
    /// "panel", "round" or "ahelp".
    /// </summary>
    [Required, StringLength(32)]
    public string Kind { get; set; } = default!;

    [Required, StringLength(128)]
    public string Key { get; set; } = default!;

    public ulong ChannelId { get; set; }

    public ulong? MessageId { get; set; }

    public ulong? ThreadId { get; set; }

    /// <summary>
    /// A plain column without a foreign key.
    /// </summary>
    public int? RoundId { get; set; }

    /// <summary>
    /// A DiscordMessageState value.
    /// </summary>
    public int State { get; set; }

    /// <summary>
    /// Whether staff were pinged for it.
    /// </summary>
    public bool Pinged { get; set; }

    /// <summary>
    /// The last message in the thread that the bot has dealt with.
    /// </summary>
    public ulong? LastHandledId { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime UpdatedAt { get; set; }
}
