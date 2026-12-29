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
    public DbSet<AhelpPending> AhelpPending { get; set; } = default!;
    public DbSet<AhelpOutbox> AhelpOutbox { get; set; } = default!;
    public DbSet<DiscordSettings> DiscordSettings { get; set; } = default!;
    public DbSet<DiscordRolePost> DiscordRolePost { get; set; } = default!;
    public DbSet<DiscordAction> DiscordAction { get; set; } = default!;
    public DbSet<BanAppeal> BanAppeal { get; set; } = default!;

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

        modelBuilder.Entity<AhelpPending>()
            .HasOne(e => e.Player)
            .WithMany()
            .HasForeignKey(e => e.PlayerUserId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DiscordSettings>()
            .HasOne(e => e.Discord)
            .WithOne()
            .HasForeignKey<DiscordSettings>(e => e.DiscordId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<DiscordRolePost>()
            .HasOne(e => e.Player)
            .WithMany()
            .HasForeignKey(e => e.PlayerId)
            .HasPrincipalKey(p => p.UserId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<BanAppeal>()
            .HasOne(e => e.Ban)
            .WithMany()
            .HasForeignKey(e => e.BanId)
            .OnDelete(DeleteBehavior.Cascade);

        // One open appeal for each ban. Who is only matched by it is counted apart.
        modelBuilder.Entity<BanAppeal>()
            .HasIndex(e => new { e.BanId, e.ByConnection })
            .IsUnique()
            .HasFilter("status = 0");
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

/// <summary>
/// An answer from staff to a player who had left. It is deleted once the player got it. Never one that only staff may see.
/// </summary>
[Table("gs_ahelp_pending")]
public sealed class AhelpPending
{
    [Key]
    public int Id { get; set; }

    public Guid PlayerUserId { get; set; }

    public Player Player { get; set; } = default!;

    /// <summary>
    /// A plain column without a foreign key.
    /// </summary>
    public Guid SenderUserId { get; set; }

    /// <summary>
    /// Name, title and colour as they were when it was written.
    /// </summary>
    [Required, StringLength(128)]
    public string SenderName { get; set; } = default!;

    [StringLength(256)]
    public string? SenderTitle { get; set; }

    [Required, StringLength(64)]
    public string SenderColor { get; set; } = default!;

    /// <summary>
    /// Whether it was written on Discord, and not in the game.
    /// </summary>
    public bool FromDiscord { get; set; }

    [Required]
    public string Message { get; set; } = default!;

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime SentAt { get; set; }

    /// <summary>
    /// A plain column without a foreign key.
    /// </summary>
    public int? RoundId { get; set; }
}

/// <summary>
/// A line of admin help on its way to Discord. It is deleted once Discord has confirmed it or a webhook took it over.
/// </summary>
[Table("gs_ahelp_outbox")]
[Index(nameof(CreatedAt))]
public sealed class AhelpOutbox
{
    [Key]
    public int Id { get; set; }

    /// <summary>
    /// Whose conversation it is. A plain column without a foreign key.
    /// </summary>
    public Guid PlayerUserId { get; set; }

    /// <summary>
    /// The kind of thread it goes to, as in <see cref="DiscordBotMessage.Kind"/>.
    /// </summary>
    [Required, StringLength(32)]
    public string ThreadKind { get; set; } = default!;

    /// <summary>
    /// Finished for Discord.
    /// </summary>
    [Required]
    public string Text { get; set; } = default!;

    /// <summary>
    /// Whether nobody in the game could answer it.
    /// </summary>
    public bool Unanswered { get; set; }

    /// <summary>
    /// A plain column without a foreign key.
    /// </summary>
    public int RoundId { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime CreatedAt { get; set; }
}

/// <summary>
/// Which private messages somebody wants from the bot. Without a row they get none.
/// </summary>
[Table("gs_discord_settings")]
public sealed class DiscordSettings
{
    [Key, DatabaseGenerated(DatabaseGeneratedOption.None)]
    public ulong DiscordId { get; set; }

    public RMCDiscordAccount Discord { get; set; } = default!;

    /// <summary>
    /// After a round, what it did to their standing points.
    /// </summary>
    public bool NotifyStanding { get; set; }

    /// <summary>
    /// When a ban of theirs has ended.
    /// </summary>
    public bool NotifyBanEnd { get; set; }

    /// <summary>
    /// When the bot offered these messages, which it does once. Always UTC.
    /// </summary>
    public DateTime? OfferedAt { get; set; }

    /// <summary>
    /// Bans that ended before this are old news. Always UTC. Null while <see cref="NotifyBanEnd"/> is off.
    /// </summary>
    public DateTime? BanEndCheckedAt { get; set; }
}

/// <summary>
/// A role for standing that is no news any more for this account, so that it is announced only once.
/// </summary>
[Table("gs_discord_role_post")]
[PrimaryKey(nameof(PlayerId), nameof(RoleKey))]
public sealed class DiscordRolePost
{
    public Guid PlayerId { get; set; }

    public Player Player { get; set; } = default!;

    /// <summary>
    /// As in <see cref="DiscordRole.Key"/>, or "first": since the last link, all roles the account had before are noted here.
    /// </summary>
    [StringLength(128)]
    public string RoleKey { get; set; } = default!;

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime PostedAt { get; set; }
}

/// <summary>
/// What a <see cref="DiscordAction"/> did. The numbers are stored, so never change one.
/// </summary>
public enum DiscordActionKind
{
    Ban = 0,
    RoleBan = 1,
    Kick = 2,
    Unban = 3,

    /// <summary>
    /// Ending the round counts like restarting it.
    /// </summary>
    Restart = 4,
}

/// <summary>
/// Something that a staff member did from Discord and may do only a few times an hour. It is deleted after 30 days.
/// </summary>
/// <remarks>
/// It holds only numbers of game accounts and nothing from Discord, so it stays when the data of a Discord account is removed.
/// The accounts are plain columns without foreign keys.
/// </remarks>
[Table("gs_discord_action")]
[Index(nameof(StaffUserId), nameof(At))]
public sealed class DiscordAction
{
    [Key]
    public int Id { get; set; }

    public Guid StaffUserId { get; set; }

    public DiscordActionKind Kind { get; set; }

    /// <summary>
    /// The player it was done to, if there is one.
    /// </summary>
    public Guid? TargetUserId { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime At { get; set; }
}

/// <summary>
/// How it stands with a <see cref="BanAppeal"/>. The numbers are stored, and an index looks for the 0, so never change one.
/// </summary>
public enum BanAppealStatus
{
    Open = 0,

    /// <summary>
    /// Staff decided to lift the ban.
    /// </summary>
    Accepted = 1,

    /// <summary>
    /// Staff decided that the ban ends earlier.
    /// </summary>
    Shortened = 2,

    Denied = 3,

    /// <summary>
    /// Nobody decided: the ban ended by itself or was lifted in the game.
    /// </summary>
    Ended = 4,
}

/// <summary>
/// An appeal against a server ban or a role ban. The waiting time and "one appeal only" belong to the ban, not to the account, so they
/// are read from the newest appeal of the ban.
/// </summary>
[Table("gs_ban_appeal")]
[Index(nameof(DiscordId))]
[Index(nameof(ForumThreadId))]
[Index(nameof(StaffThreadId))]
public sealed class BanAppeal
{
    [Key]
    public int Id { get; set; }

    public int BanId { get; set; }

    public Ban Ban { get; set; } = default!;

    /// <summary>
    /// Whether the ban does not name the account and only matched its connection or computer. Such an appeal never becomes public, and
    /// never stands in the way of somebody whom the ban names.
    /// </summary>
    public bool ByConnection { get; set; }

    /// <summary>
    /// Plain columns without a foreign key: whoever was refused on their first visit has no player row.
    /// </summary>
    public Guid PlayerUserId { get; set; }

    [Required, StringLength(128)]
    public string PlayerName { get; set; } = default!;

    /// <summary>
    /// Who wrote it. Null after their data was removed.
    /// </summary>
    public ulong? DiscordId { get; set; }

    /// <summary>
    /// The Discord server on which the posts are.
    /// </summary>
    public ulong GuildId { get; set; }

    [Required]
    public string WhatHappened { get; set; } = default!;

    [Required]
    public string WhyLift { get; set; } = default!;

    [Required]
    public string WhatChanges { get; set; } = default!;

    /// <summary>
    /// Only for staff.
    /// </summary>
    [Required]
    public string OtherAccounts { get; set; } = default!;

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime CreatedAt { get; set; }

    /// <summary>
    /// The public post waits until this round is over. A plain column without a foreign key.
    /// </summary>
    public int? WaitForRound { get; set; }

    /// <summary>
    /// The public post, which is also the number of its first message.
    /// </summary>
    public ulong? ForumThreadId { get; set; }

    /// <summary>
    /// The message in the staff channel that has the buttons.
    /// </summary>
    public ulong? StaffMessageId { get; set; }

    /// <summary>
    /// The thread that hangs on it.
    /// </summary>
    public ulong? StaffThreadId { get; set; }

    /// <summary>
    /// What the public post says about the reason of the ban. Null as long as staff have not released anything.
    /// </summary>
    public string? PublicReason { get; set; }

    /// <summary>
    /// The person had their data removed: there must be no public post, or no longer.
    /// </summary>
    public bool PostRemoved { get; set; }

    public BanAppealStatus Status { get; set; }

    /// <summary>
    /// Always UTC.
    /// </summary>
    public DateTime? DecidedAt { get; set; }

    /// <summary>
    /// The staff account. A plain column without a foreign key.
    /// </summary>
    public Guid? DecidedBy { get; set; }

    /// <summary>
    /// What the player gets to read.
    /// </summary>
    public string? DecisionReason { get; set; }

    /// <summary>
    /// The end of the ban at the moment of the decision, null for none. Always UTC.
    /// </summary>
    public DateTime? OldExpiration { get; set; }

    /// <summary>
    /// Only for <see cref="BanAppealStatus.Shortened"/>. Always UTC.
    /// </summary>
    public DateTime? NewExpiration { get; set; }

    /// <summary>
    /// When the ban was really lifted or shortened. For other decisions the same as <see cref="DecidedAt"/>. Always UTC.
    /// </summary>
    public DateTime? AppliedAt { get; set; }

    /// <summary>
    /// When the next appeal against this ban is possible. Always UTC.
    /// </summary>
    public DateTime? RetryAt { get; set; }

    /// <summary>
    /// There is no next appeal against this ban.
    /// </summary>
    public bool NeverAgain { get; set; }

    /// <summary>
    /// When staff allowed another appeal all the same. Then <see cref="RetryAt"/> and <see cref="NeverAgain"/> no longer count. Always UTC.
    /// </summary>
    public DateTime? AllowedAt { get; set; }

    /// <summary>
    /// A plain column without a foreign key.
    /// </summary>
    public Guid? AllowedBy { get; set; }

    public string? AllowedReason { get; set; }

    /// <summary>
    /// When nothing was left to do for the bot. Null again if something comes up. Always UTC.
    /// </summary>
    public DateTime? FinishedAt { get; set; }
}
